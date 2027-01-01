using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using BepInEx.Configuration;
using HarmonyLib;
using QualityLib;

namespace Quality;

/// <summary>
/// QP Finances: the switch, its file and the hooks. While it is on in a career, sponsors pay by their deal instead of the game's goals, the club
/// books half of its monthly bonus and a part of its prizes, and clubs have fans. Off, every hook steps aside and the game's rules count at once.
/// </summary>
internal static partial class Finances
{
    private const string Id = Plugin.Id + ".finances";
    private const int Format = 1, WrongDay = -1, Damaged = 0;
    private static readonly object Gate = new();
    private static readonly CareerData<Record> Data = new(Id) { SaveChanges = false };
    private static Book? _open;
    private static int _format = Format;
    private static bool _opening, _listens;

    internal static ConfigEntry<bool> Enabled = null!;
    internal static bool HooksAttached { get; private set; }
    /// <summary>Asked by the hooks, on either game thread.</summary>
    internal static bool IsActive { get { lock (Gate) return _open != null && GameEvents.IsCareerOpen; } }

    internal static string Status => !GameEvents.IsCareerOpen || _format == Format ? "" : _format switch
    {
        WrongDay => T("The dates of this save and its sponsor deals differ. QP Finances is resting and its file is unchanged."),
        > Format => T("This career needs a newer Quality. QP Finances is resting and its file is unchanged."),
        _ => T("Quality couldn't read the sponsor deals in this career. QP Finances is resting and its file is unchanged.")
    };

    private static int Today => (int)(GlobalValues.CurrentDate.Ticks / TimeSpan.TicksPerDay);
    private static DateTime Date(int day) => new(day * TimeSpan.TicksPerDay);
    private static int Day(DateTime date) => (int)(date.Ticks / TimeSpan.TicksPerDay);

    internal static void Load(ConfigFile file, MenuPage menu)
    {
        Enabled = file.Bind("Quality Plus", "QPFinances", false, "Sponsors pay every month by a deal you choose, and the club gets half of the monthly bonus.");
        _kept = file.Bind("Quality Plus", "PrizeKept", PrizeKept.Half, "How much of its prize money the club keeps with QP Finances. The players get the rest.");
        QualityPlus.Switch(menu.SubPage(T("QP Finances")), T("QP Finances"), Enabled)
            .Choice(T("Prize money the club keeps"), new[] { T("All"), T("Half"), T("A fifth") }, () => (int)_kept.Value, i => _kept.Value = (PrizeKept)i,
                T("For your main team and academy. The players get the rest. Counts from the next tournament that ends.")).Resets(_kept)
            .Note(T("Quality Plus has to be on too."))
            .Note(T("Every sponsor pays on the 20th of each month, by a deal you choose. The game's sponsor goals no longer count, and the club gets half of the monthly bonus."))
            .Note(T("Clubs have fans, who buy merchandise every month. Sticker money follows viewers and fans, and counts the stage of a Major less."))
            .Note(T("On 2 January the club gets a payment for last year's viewers. If the money runs out, you are offered a rescue plan, at most once in two years."))
            .Note(T("Sponsors you already have stay for 12 months on a Safe deal. Rewards you have earned can still be claimed."));
        GameEvents.CareerOpened += () =>
        {
            lock (Gate)
            {
                (_open, _format, _opening, Data.SaveChanges, _viewers) = (null, Format, true, false, default);
                ForgetSights();
            }
        };
        Enabled.SettingChanged += (_, _) => Refresh();
        DayAdvance.After(Plugin.Id, () =>
        {
            Change(_ => Settle());
            // An open page is drawn as soon as the date changes, which can be before the day was settled.
            SponsorsPage.Renew();
            FansPage.Renew();
        });
        AttachMail();
        AttachHooks();
        SponsorsPage.Attach();
        FansPage.Attach();
    }

    /// <summary>Starts or rests it for the open career. Call it after anything that decides about that.</summary>
    internal static void Refresh()
    {
        lock (Gate)
        {
            if (!GameEvents.IsCareerOpen) { _open = null; return; }
            var (opening, before) = (_opening, _open);
            _opening = false;
            try
            {
                if (!HooksAttached || !QualityPlus.Available || !QualityPlus.IsOnHere || !Enabled.Value)
                {
                    if (before == null && !(opening && Exists)) return;
                    _open = null;
                    // Whatever the game pays meanwhile is not ours to pay again, so the file has to know that it rested.
                    if ((before ?? Sleeping) is not { } sleeping) return;
                    // The game saves a day before mods hear that it is over. It paid nothing on that last day, so we still do.
                    if (before == null && HooksAttached && QualityPlus.Available && !sleeping.Rests && sleeping.Counted == Today - 1)
                    {
                        _open = sleeping;
                        Settle();
                        _open = null;
                    }
                    (sleeping.Rests, Data.SaveChanges) = (true, true);
                    GoalsBack();
                }
                else if (before == null && _format == Format && Open() is { } book)
                {
                    (_open, Data.SaveChanges) = (book, true);
                    Listen();
                    // The game saves a day before mods hear that it is over, so the last day can still be open.
                    if (CalendarController.Instance is not { IsDayInProgress: true }) Settle();
                }
                else return;
            }
            catch (Exception e) { Stop(e); }
        }
        EmailCards.Refresh();
        SponsorsPage.Switched();
        FansPage.Switched();
    }

    private static void Change(Action<Book> change)
    {
        lock (Gate)
        {
            try { if (IsActive) change(_open!); }
            catch (Exception e) { Stop(e); }
        }
    }

    private static void Stop(Exception error)
    {
        Plugin.Logger.LogError($"QP Finances stopped. {error}");
        (_open, _format, Data.SaveChanges) = (null, Damaged, false);
        Messages.Show(Status, 15f, null, null, true);
        SponsorsPage.Switched(); // The game's own page comes back, with its shirt.
        FansPage.Switched();
    }

    // The file

    private sealed class Book
    {
        public int Format { get; set; }
        /// <summary>The game's own number of this career. A new career in the same slot has another one.</summary>
        public int World { get; set; }
        public int Saved { get; set; }
        /// <summary>The last day that was settled. 0 before the first.</summary>
        public int Counted { get; set; }
        /// <summary>It was switched off since. The deals stood still, and the game may have paid.</summary>
        public bool Rests { get; set; }
        /// <summary>How many days of each month it was on, by month as 202603. This year and the last.</summary>
        public Dictionary<int, int> DaysOn { get; set; } = new();
        public string Club { get; set; } = "";
        /// <summary>The day you came from another club, or 0. The books begin there.</summary>
        public int Since { get; set; }
        public Dictionary<string, Contract> Sponsors { get; set; } = new();
        /// <summary>What was paid within the shared limit.</summary>
        public List<Extra> Extras { get; set; } = new();
        /// <summary>Finished tournaments that were counted, or were over before.</summary>
        public HashSet<string> Events { get; set; } = new();
        /// <summary>By club.</summary>
        public Dictionary<string, Crowd> Fans { get; set; } = new();
        /// <summary>The club of each well-known player, or nothing for one without a club.</summary>
        public Dictionary<string, string> Stars { get; set; } = new();
        /// <summary>Finished tournaments that fans know about. They are counted once a month.</summary>
        public HashSet<string> Titles { get; set; } = new();
        /// <summary>Your club's fans at each count of the last twelve months, the newest last. The first one is from before the first count.</summary>
        public List<FanMonth> History { get; set; } = new();
        /// <summary>The last one that was offered.</summary>
        public RescuePlan? Rescue { get; set; }
        [JsonExtensionData] public Dictionary<string, JsonElement> Other { get; set; } = new();

        internal bool Valid() => Rescue?.Valid() != false && History != null && History.All(m => m?.Valid() == true) && DaysOn != null && Fans != null && Fans.Values.All(f => f?.Valid() == true) && Stars != null && Stars.Values.All(s => s != null) && Titles != null && Counted >= 0 && Counted <= Today && Since >= 0 && Since <= Today && Club != null && Events != null && Extras != null && Extras.All(e => e is { Sum: >= 0 })
            && Sponsors != null && Sponsors.All(s => !string.IsNullOrEmpty(s.Key) && s.Value?.Valid() == true);
    }

    private sealed class Extra
    {
        public int Day { get; set; }
        public int Sum { get; set; }
    }

    private sealed class Contract
    {
        public SponsorDeal Deal { get; set; }
        public int Start { get; set; }
        public int End { get; set; }
        /// <summary>The viewers of six months when it was signed, or 0 while nobody knows.</summary>
        public double Expected { get; set; }
        /// <summary>The last month that was paid, as 202603.</summary>
        public int Paid { get; set; }
        public int Events { get; set; }
        public int TopFours { get; set; }
        /// <summary>What the best place since the last payment is worth, from 0 to 1.</summary>
        public double Best { get; set; }
        public List<Goal> Goals { get; set; } = new();
        /// <summary>The email that asks: what for, the day it was sent, the last day to answer and the goals in it, for 12 months.</summary>
        public SponsorQuestion Asks { get; set; }
        public int Letter { get; set; }
        public int Until { get; set; }
        public List<Goal> Offered { get; set; } = new();
        /// <summary>The email a month before the end is out.</summary>
        public bool Told { get; set; }
        public bool Leaves { get; set; }
        public Agreed? Next { get; set; }

        internal bool Valid() => Enum.IsDefined(Deal) && Enum.IsDefined(Asks) && Start > 0 && End > Start && double.IsFinite(Expected) && Expected >= 0
            && Best is >= 0 and <= 1 && AreValid(Goals) && AreValid(Offered) && (Next == null || Enum.IsDefined(Next.Deal) && Next.Months is Short or Long && AreValid(Next.Goals));

        private static bool AreValid(List<Goal>? goals) => goals != null && goals.All(g => g != null && Enum.IsDefined(g.Kind) && g.Who != null);
    }

    private sealed class Agreed
    {
        public SponsorDeal Deal { get; set; }
        public int Months { get; set; }
        public List<Goal> Goals { get; set; } = new();
    }

    private sealed class Goal
    {
        public SponsorGoal Kind { get; set; }
        /// <summary>How many events or places.</summary>
        public int Target { get; set; }
        /// <summary>The player's id or the country.</summary>
        public string Who { get; set; } = "";
        public bool Done { get; set; }
    }

    [JsonConverter(typeof(RecordConverter))]
    private sealed class Record
    {
        internal Book? Book;
        internal bool OtherCareer;
    }

    private sealed class RecordConverter : JsonConverter<Record>
    {
        public override bool HandleNull => true;
        public override Record Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            using var json = JsonDocument.ParseValue(ref reader);
            try
            {
                var root = json.RootElement;
                // The game doesn't always empty a slot before a new career.
                if (root.GetProperty("World").GetInt32() is not 0 and var world && GlobalValues.WorldSeed != 0 && world != GlobalValues.WorldSeed) return new() { OtherCareer = true };
                if (root.GetProperty("Format").GetInt32() is > Format and var newer) return new() { Book = new() { Format = newer } };
                if (root.GetProperty("Saved").GetInt32() > Today) return new() { Book = new() { Format = WrongDay } };
                if (root.Deserialize<Book>() is { Format: Format } book && book.Valid()) return new() { Book = book };
                throw new JsonException("Invalid sponsor deals.");
            }
            catch (Exception e)
            {
                Plugin.Logger.LogError($"QP Finances left a damaged file alone. {e.Message}");
                return new() { Book = new() { Format = Damaged } };
            }
        }

        public override void Write(Utf8JsonWriter writer, Record value, JsonSerializerOptions options)
        {
            lock (Gate)
            {
                (value.Book!.Saved, value.Book.World) = (Today, GlobalValues.WorldSeed);
                JsonSerializer.Serialize(writer, value.Book);
            }
        }
    }

    private static bool Exists => File.Exists(Path.Combine(BackupStorage.GetSlotPath(SlotController.CurrentSlot), "Mods", Id + ".json"));

    private static Book? Sleeping => Data.Value is { OtherCareer: false, Book: { Format: Format } book } ? book : null;

    private static Book? Open()
    {
        var record = Data.Value;
        // CareerData also returns an empty record for unreadable JSON. Keep the original as well as its backup.
        record.Book ??= new() { Format = Exists && !record.OtherCareer ? Damaged : Format };
        _format = record.Book.Format;
        if (_format == Format) return record.Book;
        Messages.Show(Status, 15f, null, null, true);
        return null;
    }

    // The hooks

    private static void AttachHooks()
    {
        try
        {
            var harmony = new Harmony(Id);
            var hooks = new (Type Type, string Method, string? Before, string? After, string? Last)[]
            {
                (typeof(FinancesEventEngine), nameof(FinancesEventEngine.SendMonthlyBonus), nameof(HalfBonus), null, nameof(WholeBonus)),
                (typeof(SponsorsEventEngine), nameof(SponsorsEventEngine.SendPassiveIncome), nameof(GamePays), null, null),
                (typeof(SponsorsEventEngine), nameof(SponsorsEventEngine.ContractSponsor), nameof(Signing), null, null),
                (typeof(SponsorQuest), nameof(SponsorQuest.OnQuestCompleted), nameof(GoalCounts), null, null),
                (typeof(StickerMoney), nameof(StickerMoney.Build), null, nameof(NewStickers), null),
                (typeof(TournamentEngine), nameof(TournamentEngine.PayUserTournamentPrize), nameof(SharePrize), null, nameof(WholePrize)),
            }.Select(h => (Target: AccessTools.Method(h.Type, h.Method), h.Before, h.After, h.Last)).ToList();
            // One of them alone would pay twice or not at all.
            if (hooks.Any(h => OtherMods.HasReplaced(h.Target, "QP Finances"))) return;
            foreach (var (target, before, after, last) in hooks) harmony.Patch(target, Of(before), Of(after), finalizer: Of(last));
            HooksAttached = true;

            static HarmonyMethod? Of(string? name) => name == null ? null : new HarmonyMethod(typeof(Finances), name);
        }
        catch (Exception e) { Plugin.Logger.LogError($"QP Finances is off, because the game's payments can't be watched. {e}"); }
    }

    // Quality's cheat uses the same event, and QualityLib only hooks the game once somebody listens.
    private static void Listen()
    {
        if (_listens) return;
        _listens = true;
        Negotiations.SponsorAlwaysSigns += sponsor => IsActive && sponsor.Status == SponsorStatus.AwaitingResponse && Wants(sponsor);
    }

    /// <summary>The bonus and the letter about it both come from this range.</summary>
    private static void HalfBonus(FinancesEventEngine __instance, out FloatRange? __state)
    {
        __state = null;
        try
        {
            if (!IsActive) return;
            var range = __instance._monthlyBonusRange;
            __state = range;
            __instance._monthlyBonusRange = new FloatRange { Min = range.Min / 2f, Max = range.Max / 2f };
        }
        catch (Exception e) { Plugin.Logger.LogError(e); }
    }

    private static void WholeBonus(FinancesEventEngine __instance, FloatRange? __state)
    {
        try { if (__state is { } range) __instance._monthlyBonusRange = range; }
        catch (Exception e) { Plugin.Logger.LogError(e); }
    }

    private static bool GamePays() => !IsActive;

    [ThreadStatic] private static bool _refuses;

    /// <summary>
    /// The game signs a sponsor for the club's rating alone. One that looks at your reach and isn't convinced refuses in the game's own way. If another
    /// mod turns that no round, the sponsor comes back here and signs.
    /// </summary>
    private static bool Signing(SponsorsEventEngine __instance, DataSponsor sponsor)
    {
        try
        {
            if (_refuses || !IsActive || sponsor is not { Status: SponsorStatus.AwaitingResponse } || Cheats.SponsorsSign || Wants(sponsor)) return true;
            _refuses = true;
            try { __instance.UnavailableSponsor(sponsor, IsReached(sponsor) ? ReasonForRefusal.other : ReasonForRefusal.minPR); }
            finally { _refuses = false; }
            return false;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
            return true;
        }
    }

    /// <summary>The new goals take the place of the game's. The cheat completes a goal before its target is reached, and still can.</summary>
    private static bool GoalCounts(SponsorQuest __instance)
    {
        try { return !IsActive || __instance.Quest is not { IsCompleted: true }; }
        catch (Exception e)
        {
            Plugin.Logger.LogError(e);
            return true;
        }
    }

    /// <summary>Goals that were reached meanwhile count again by the game's rules.</summary>
    private static void GoalsBack()
    {
        foreach (var goal in (GlobalValues.DataTeam?.GetSponsors()).Snapshot().SelectMany(s => (s?.SponsorQuests).Snapshot()))
            if (goal is { IsCompleted: false, Quest: { IsCompleted: true } }) goal.OnQuestCompleted();
    }
}
