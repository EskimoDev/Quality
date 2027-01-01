using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using QualityLib;

namespace Quality;

/// <summary>One file for the career. Only this class matches a set of terms to a contract.</summary>
internal static class PlusContracts
{
    private const int Format = 2; // In memory always this one.
    private const int FormatWithoutPlans = 1; // What the file says while there are no payment plans, so that Quality 0.20 can still read it.
    private const int FormatWithClubPlans = 3; // What it says while another club has a plan with you. Older versions then leave the file alone.
    private static CareerData<Book> Data { get; } = new(QualityPlus.Id) { SaveChanges = false };
    internal static readonly object Gate = new(); // Contracts also start on the game's day thread.
    private static bool _active;
    private static bool Active => _active && GameEvents.IsCareerOpen;
    private static int _format = Format; // Of the open career's file. 0 means its contents make no sense.
    internal static string Status => !GameEvents.IsCareerOpen || _format == Format ? "" : _format > Format
        ? T("This career needs a newer Quality. Quality Plus is resting and its file is unchanged.")
        : T("The extra terms in this career are damaged. Quality Plus is resting and its file is unchanged.");
    /// <summary>How many contracts have terms, also while they rest.</summary>
    internal static int Count { get { lock (Gate) return GameEvents.IsCareerOpen ? Data.Value.Entries.Count(e => e.State != State.Ended) : 0; } }

    internal static bool IsActive { get { lock (Gate) return Active; } }

    /// <summary>A sum of money in a contract, and the share of the asked wage the player gave for it.</summary>
    internal sealed record Sum(int Amount = 0, double Less = 0d);

    /// <summary>A promised place, the one the player expected, and the share of the asked wage it took off. Below 0 they asked more.</summary>
    internal sealed record Promise(PlusPlace Place = PlusPlace.None, PlusPlace Expected = PlusPlace.None, double Less = 0d)
    {
        internal bool Valid => Enum.IsDefined(Place) && Enum.IsDefined(Expected) && Less is > -1d and < 1d;
    }

    /// <summary>An option to buy a player after a loan. Only an agreed one counts.</summary>
    /// <param name="Price">The price in the last bid, or 1 if the other club was asked to name it.</param>
    /// <param name="Asked">The price the other club would take, or 0 while it hasn't said.</param>
    /// <param name="Buys">You have chosen to buy on the last day.</param>
    internal sealed record LoanOption(int Price = 0, int Fee = 0, int Asked = 0, bool Agreed = false, bool Buys = false)
    {
        internal bool Valid => Price >= 0 && Fee >= 0 && Asked >= 0 && (!Agreed || Price > 0);
    }

    /// <summary>A match of the main team, and how many of its maps everyone with a promise played. Whoever wasn't available isn't in it.</summary>
    internal sealed class CountedMatch
    {
        public string Id { get; set; } = "";
        public DateTime Day { get; set; }
        public int Maps { get; set; }
        public Dictionary<string, int> Played { get; set; } = new();
    }

    // New terms go here, with defaults for files that don't have them yet.
    internal sealed class Terms
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int Reference { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, double>? Ordinary { get; set; }
        public Sum Signing { get; set; } = new();
        public Sum Clause { get; set; } = new();
        public DateTime? UsableFrom { get; set; }
        public PlusClauses.Bid? Bid { get; set; }
        /// <summary>For a tier 1 win.</summary>
        public Sum Title { get; set; } = new();
        /// <summary>Offered for the academy, so its titles count and not the main team's. A move between the two changes nothing.</summary>
        public bool Academy { get; set; }
        public Promise Promise { get; set; } = new();
        /// <summary>The day of an open warning about the promise. A copy starts without it, and <see cref="Begin"/> decides whether a renewal keeps it.</summary>
        public DateTime? Warned { get; set; }
        /// <summary>Only for a loan, and kept with the club that borrows.</summary>
        public LoanOption Option { get; set; } = new();

        // A share can be too high here. PlusTerms.Less limits it.
        internal bool Valid => Reference >= 0 && (Ordinary == null || Ordinary.Values.All(n => n >= 0 && n <= PlusNumbers.MostLess))
            && Option is { Valid: true } && Signing is { Amount: >= 0, Less: >= 0d } && Title is { Amount: >= 0, Less: >= 0d }
            && Clause is { Amount: >= 0, Less: > -1d and < 1d } && Promise is { Valid: true } && (Bid == null || Bid.Valid);
        internal bool IsEmpty => Signing.Amount == 0 && Title.Amount == 0 && Promise.Place == PlusPlace.None && Clause is { Amount: 0, Less: 0 } && Option is { Price: 0, Asked: 0 };
        internal Terms Copy() => new() { Signing = Signing, Title = Title, Academy = Academy, Promise = Promise, Clause = Clause, Option = Option };
        internal void Take(Terms from) => (Signing, Title, Academy, Promise, Clause, Option) = (from.Signing, from.Title, from.Academy, from.Promise, from.Clause, from.Option);
    }

    /// <summary>The club is the main team's, also for someone at its academy.</summary>
    private sealed record Key(string Person, string Club, DateTime Start, string? Offer)
    {
        internal bool Valid => !string.IsNullOrEmpty(Person) && !string.IsNullOrEmpty(Club) && Start != default;
        // The game can hold a deal back, so an agreed one has no fixed start day.
        internal bool IsFor(Key other) => Person == other.Person && Club == other.Club && Offer == other.Offer;
        internal bool Matches(Key other) => IsFor(other) && Start.Date == other.Start.Date;
    }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    private enum State { Waiting, Running, Parked, Ended }

    private sealed class Entry
    {
        public Key Key { get; set; } = null!;
        public State State { get; set; }
        /// <summary>The offer of the contract they had when this deal was agreed. A renewal keeps it.</summary>
        public string? Before { get; set; }
        public Key? Loan { get; set; }
        public string? Reason { get; set; }
        /// <summary>The first day an ended contract no longer counted.</summary>
        public DateTime? Until { get; set; }
        public Terms Terms { get; set; } = new();
        public List<string> Payments { get; set; } = new();

        internal bool Valid => Key is { Valid: true } && Terms is { Valid: true } && Payments != null && Enum.IsDefined(State)
            && (State != State.Waiting || !string.IsNullOrEmpty(Key.Offer))
            && (State != State.Parked || Loan is { Valid: true } && Loan.Person == Key.Person);

        internal void Run(Key now) => (Key, State, Loan) = (now, State.Running, null);
        internal void End(string reason, DateTime until) => (State, Reason, Until) = (State.Ended, reason, until);
        internal bool WasInUse(DateTime day) => State != State.Waiting && Key.Start.Date <= day && (Loan == null || Loan.Start.Date > day)
            && (State != State.Ended || Until > day);
    }

    [JsonConverter(typeof(BookConverter))]
    private sealed class Book
    {
        public int Format { get; set; } = PlusContracts.Format;
        public List<Entry> Entries { get; set; } = new();
        // Other clubs' contracts are checked only on a change of contract or when someone asks about that player.
        public Dictionary<string, Entry> Away { get; set; } = new();
        public List<PlusClauses.Use> Uses { get; set; } = new();
        public List<CoreBuyouts.Core> Cores { get; set; } = new();
        /// <summary>The day of each club's last no to a bid for a core, by the club's id. Older versions skip it.</summary>
        public Dictionary<string, DateTime> CoreRefusals { get; set; } = new();
        /// <summary>The terms of offers the player hasn't agreed to yet, by the offer's id.</summary>
        public Dictionary<string, Terms> Offers { get; set; } = new();
        /// <summary>The matches that count for promised places now.</summary>
        public List<CountedMatch> Matches { get; set; } = new();
        /// <summary>The last day that was counted.</summary>
        public DateTime CountedTo { get; set; }
        public List<PaymentPlans.Plan> Plans { get; set; } = new();
        /// <summary>Clubs count payment plans for less until this day, after a payment that was very late.</summary>
        public DateTime? PlanLateUntil { get; set; }
        /// <summary>The plans other clubs have offered you or pay to you.</summary>
        public List<ClubPlans.Plan> ClubPlans { get; set; } = new();
        /// <summary>By club, whether all its payments to you were on time. Older versions keep it.</summary>
        public Dictionary<string, bool> ClubsPaid { get; set; } = new();
        /// <summary>For each day on which contracts that end would break the ranking core, the closest warning that went out: 6 or 1 months.</summary>
        public Dictionary<DateTime, int> CoreWarned { get; set; } = new();
        /// <summary>Parts of the file that this version doesn't know, as they stand there. They are saved again.</summary>
        internal Dictionary<string, JsonElement> Other { get; set; } = new();
        /// <summary>The plans of a damaged or newer file as they stand there, or "". They can't be used, but a bid named in them has one. Never saved, as such a file isn't touched.</summary>
        internal string UnreadPlans { get; init; } = "";
    }

    // Check the version before trying to read even one entry. A newer version can change their shape completely.
    private sealed class BookConverter : JsonConverter<Book>
    {
        public override bool HandleNull => true;
        public override Book Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            // Text that isn't JSON at all fails here, and CareerData then starts an empty book.
            using var json = JsonDocument.ParseValue(ref reader);
            try
            {
                var root = json.RootElement;
                var book = new Book { Format = root.GetProperty("Format").GetInt32() };
                if (book.Format > FormatWithClubPlans) return new Book { Format = book.Format, UnreadPlans = PlansIn(root) };
                book.Entries = root.GetProperty("Entries").Deserialize<List<Entry>>(options) ?? throw new JsonException("No entries.");
                if (root.TryGetProperty("Uses", out var uses)) book.Uses = uses.Deserialize<List<PlusClauses.Use>>(options) ?? new();
                if (book.Uses.Exists(use => use is not { Buyer: not null, Seller: not null, Player: not null })) throw new JsonException("Incomplete bid.");
                if (root.TryGetProperty("Cores", out var cores)) book.Cores = cores.Deserialize<List<CoreBuyouts.Core>>(options) ?? new();
                if (book.Cores.Exists(core => core is not { Valid: true })) throw new JsonException("Incomplete buyout.");
                if (root.TryGetProperty("CoreRefusals", out var refusals)) book.CoreRefusals = refusals.Deserialize<Dictionary<string, DateTime>>(options) ?? new();
                if (root.TryGetProperty("Away", out var away)) book.Away = away.Deserialize<Dictionary<string, Entry>>(options) ?? new();
                if (book.Away.Any(pair => pair.Value is not { Valid: true } || pair.Key != pair.Value.Key.Person)) throw new JsonException("Incomplete clause.");
                if (root.TryGetProperty("Offers", out var offers)) book.Offers = offers.Deserialize<Dictionary<string, Terms>>(options) ?? new();
                if (root.TryGetProperty("Matches", out var matches)) book.Matches = matches.Deserialize<List<CountedMatch>>(options) ?? new();
                if (root.TryGetProperty("CountedTo", out var day)) book.CountedTo = day.GetDateTime();
                if (book.Matches.Exists(match => match is not { Id: not null, Played: not null })) throw new JsonException("Incomplete match.");
                if (root.TryGetProperty("Plans", out var plans)) book.Plans = plans.Deserialize<List<PaymentPlans.Plan>>(options) ?? new();
                if (root.TryGetProperty("PlanLateUntil", out var until)) book.PlanLateUntil = until.Deserialize<DateTime?>(options);
                if (book.Plans.Count > PlanRules.MostPlans || book.Plans.Exists(plan => plan is not { Valid: true })
                    || book.Plans.Select(plan => plan.Offer).Distinct().Count() != book.Plans.Count) throw new JsonException("Incomplete payment plan.");
                if (root.TryGetProperty("ClubPlans", out var theirs)) book.ClubPlans = theirs.Deserialize<List<ClubPlans.Plan>>(options) ?? new();
                if (root.TryGetProperty("ClubsPaid", out var paid)) book.ClubsPaid = paid.Deserialize<Dictionary<string, bool>>(options) ?? new();
                CheckClubPlans(book.ClubPlans);
                if (book.Format is not (Format or FormatWithoutPlans or FormatWithClubPlans) || book.Entries.Exists(entry => entry is not { Valid: true }) || book.Offers.Values.Any(terms => terms is not { Valid: true })) throw new JsonException("Incomplete contract entry.");
                if (root.TryGetProperty("CoreWarned", out var warned)) book.CoreWarned = warned.Deserialize<Dictionary<DateTime, int>>(options) ?? new();
                foreach (var part in root.EnumerateObject())
                    if (part.Name is not ("Format" or "Entries" or "Away" or "Uses" or "Cores" or "CoreRefusals" or "Offers" or "Matches" or "CountedTo" or "Plans" or "PlanLateUntil" or "ClubPlans" or "ClubsPaid" or "CoreWarned"))
                        book.Other[part.Name] = part.Value.Clone(); // The document is closed after this.
                book.Format = Format;
                return book;
            }
            catch (Exception e)
            {
                Plugin.Logger.LogError($"The extra terms in this career are damaged. Quality Plus rests and leaves the file alone. {e.Message}");
                return new Book { Format = 0, UnreadPlans = PlansIn(json.RootElement) };
            }
        }

        private static string PlansIn(JsonElement root) => root.ValueKind == JsonValueKind.Object && root.TryGetProperty("Plans", out var plans) ? plans.GetRawText() : "";

        public override void Write(Utf8JsonWriter writer, Book value, JsonSerializerOptions options)
        {
            // Everything the book holds has to be named here, or it's lost. The last five are left out while empty: the file is then the one Quality 0.20.1 writes.
            lock (Gate)
            {
                writer.WriteStartObject();
                Put("Format", value.ClubPlans.Count > 0 ? FormatWithClubPlans : value.Plans.Count > 0 ? Format : FormatWithoutPlans);
                Put("Entries", value.Entries);
                Put("Away", value.Away);
                Put("Uses", value.Uses);
                Put("Cores", value.Cores);
                Put("CoreRefusals", value.CoreRefusals);
                Put("Offers", value.Offers);
                Put("Matches", value.Matches);
                Put("CountedTo", value.CountedTo);
                if (value.Plans.Count > 0) Put("Plans", value.Plans);
                if (value.PlanLateUntil is { } until) Put("PlanLateUntil", until);
                if (value.ClubPlans.Count > 0) Put("ClubPlans", value.ClubPlans);
                if (value.ClubsPaid.Count > 0) Put("ClubsPaid", value.ClubsPaid);
                if (value.CoreWarned.Count > 0) Put("CoreWarned", value.CoreWarned);
                foreach (var (name, content) in value.Other) Put(name, content);
                writer.WriteEndObject();
            }

            void Put<T>(string name, T content)
            {
                writer.WritePropertyName(name);
                JsonSerializer.Serialize(writer, content, options);
            }
        }
    }

    internal static void ChangeClub()
    {
        lock (Gate)
        {
            // Plans must also end when the switch is off, or turning it back on charges the new club.
            var book = Data.Value;
            if (book.Format != Format || _format != Format) return;
            if (!Data.SaveChanges && book.Entries.Count == 0 && book.Away.Count == 0 && book.Uses.Count == 0
                && book.Cores.Count == 0 && book.CoreRefusals.Count == 0 && book.Offers.Count == 0
                && book.Matches.Count == 0 && book.Plans.Count == 0 && book.PlanLateUntil == null && book.CoreWarned.Count == 0
                && book.ClubPlans.Count == 0 && book.ClubsPaid.Count == 0 && !book.Other.ContainsKey(RivalBids.Key)) return;
            book.Entries.Clear();
            book.Away.Clear();
            book.Uses.Clear();
            book.Cores.Clear();
            book.CoreRefusals.Clear();
            book.Offers.Clear();
            book.Matches.Clear();
            book.CountedTo = Day(GlobalValues.CurrentDate);
            book.Plans.Clear();
            book.PlanLateUntil = null;
            book.CoreWarned.Clear();
            ClubPlans.ChangeClub();
            RivalBids.ChangeClub();
            Data.SaveChanges = true;
        }
    }

    internal static void Attach()
    {
        GameEvents.CareerOpened += () => (_active, Data.SaveChanges, _format) = (false, false, Format);
        GameEvents.ContractStarted += signing => Run(() => Started(signing));
        GameEvents.Left += left => Run(() => Gone(left.Person, left.Reason));
        GameEvents.Retired += player => Run(() => Gone(player, DepartureReason.Retired));
        DayAdvance.After(Plugin.Id, () => Run(() => Tell(Compare())));
    }

    /// <summary>Does something with the book while it is in use. After an error Quality Plus stops.</summary>
    internal static void Run(Action action)
    {
        try { lock (Gate) if (Active) action(); }
        catch (Exception e) { QualityPlus.Stop(e); }
    }

    /// <summary>Nothing changes the book from here on. If it was in use, saves keep writing it as it was at this moment.</summary>
    internal static void Rest() { lock (Gate) _active = false; }

    // "Not here" can return a bid before the book has ever been opened. Keep it inactive even for
    // handlers called by the game as it takes the offers back. Only a returned bid needs a save.
    internal static void RestBids(bool fromFile = false)
    {
        try
        {
            lock (Gate)
            {
                if (!GameEvents.IsCareerOpen || (!_active && !fromFile) || Data.Value.Format != Format) return;
                var bids = Matching(Data.Value.Entries.Where(e => e.Terms.Bid != null));
                PlusClauses.Rest(bids);
                if (bids.Count > 0 && QualityPlus.Available) Data.SaveChanges = true;
            }
        }
        catch (Exception e) { QualityPlus.Stop(e); }
    }

    /// <summary>After an error the book can be half changed, so the file stays as the last save left it.</summary>
    internal static void Drop() { lock (Gate) _active = Data.SaveChanges = false; }

    internal static void Open()
    {
        try
        {
            lock (Gate)
            {
                if (_format != Format) return;
                _format = Data.Value.Format;
                if (_format != Format)
                {
                    Messages.Show(Status, 15f, null, null, true);
                    return;
                }

                var ended = IsDayPassing ? 0 : Compare().Select(e => e.Person).Distinct().Count();
                _active = Data.SaveChanges = true;
                PaymentPlans.Repair();
                PaymentPlans.Recover();
                ClubPlans.Open();
                RivalBids.Open();
                if (ended > 0) Messages.Show(T(ended, "Terms of 1 player ended while Quality was off.", $"Terms of {ended} players ended while Quality was off."), 12f);
            }
        }
        catch (Exception e) { QualityPlus.Stop(e); }
    }

    private static DateTime Day(Il2CppSystem.DateTime date) => new DateTime(date.Ticks).Date;

    // The academy is a team of its own, but a move there and back leaves the contract alone.
    internal static string ClubOf(string? team) =>
        string.IsNullOrEmpty(team) ? "" : DataTeam.ResolveOwningClub(DataTeams.Get(team))?.Id ?? team;

    private static Key? Current(DataUser? person) =>
        person?.Contract is { IsContract: true } contract && !string.IsNullOrEmpty(person.TeamId) && person.TryCast<DataPlayer>() is not { Retired: true }
            ? new(person.Id, ClubOf(person.TeamId), Day(contract.StartDate), contract.CurrentOffer?.Id) : null;

    private static Key Deal(ContractOffer offer) =>
        new(offer.UserId, ClubOf(MemberContract.ResolveDestinationTeamId(offer)), Day(offer.TransferDate), offer.Id);

    internal static Terms? Agree(ContractOffer offer)
    {
        lock (Gate) return Active && !string.IsNullOrEmpty(offer.Id) ? Add(Deal(offer), State.Waiting, Current(DataUsers.Get(offer.UserId))?.Offer) : null;
    }

    /// <summary>Keeps the terms of an offer that was just sent, in place of those of the one before it in the same talks.</summary>
    internal static void Offered(ContractOffer offer, Terms terms, string? before) => Run(() => KeepOffer(offer, terms, before));

    // Also used inside RestBids under the same lock.
    internal static void KeepOffer(ContractOffer offer, Terms terms, string? before)
    {
        if (before != null) Data.Value.Offers.Remove(before);
        if ((terms.Reference > 0 || !terms.IsEmpty) && !string.IsNullOrEmpty(offer.Id))
        {
            var copy = terms.Copy();
            (copy.Reference, copy.Ordinary) = (terms.Reference, terms.Ordinary);
            Data.Value.Offers[offer.Id] = copy;
        }
    }

    /// <summary>The terms of an offer that is still open, or null.</summary>
    internal static Terms? OpenTerms(ContractOffer offer)
    {
        lock (Gate) return Active && !string.IsNullOrEmpty(offer.Id) && Data.Value.Offers.TryGetValue(offer.Id, out var terms) ? PlusCharacter.CurrentOffer(offer, terms) : null;
    }

    /// <summary>The player has agreed, so the terms wait with the deal for its first day.</summary>
    internal static void Agreed(ContractOffer deal) => Run(() => Move(deal));

    private static void Move(ContractOffer deal)
    {
        if (string.IsNullOrEmpty(deal.Id) || !Data.Value.Offers.Remove(deal.Id, out var terms)) return;
        terms = PlusCharacter.Agreed(deal, terms);
        if (!terms.Option.Agreed) terms.Option = new(); // Only talked about.
        if (!terms.IsEmpty)
            Add(Deal(deal), State.Waiting, Current(DataUsers.Get(deal.UserId))?.Offer)?.Take(terms);
    }

    /// <summary>Finds deals that were agreed while nobody was looking, and drops the terms of talks that are over.</summary>
    private static void CheckOffers()
    {
        var offers = Data.Value.Offers;
        if (offers.Count == 0) return;
        foreach (var deal in DataOffers.ContractTransfers.Snapshot()) Move(deal);
        // Bids can carry an option to buy. An agreed one still leads to the contract, so they stay as long as the game keeps the bid.
        var open = DataOffers.ContractOffers.Snapshot().Where(o => o._isActiveNegolations).Concat(DataOffers.TransferOffers.Snapshot())
            .Select(o => o.Id).ToHashSet();
        foreach (var id in offers.Keys.Where(id => !open.Contains(id)).ToList()) offers.Remove(id);
    }

    /// <summary>The signing bonuses in open offers and agreed deals with everyone else.</summary>
    internal static long Promised(string except)
    {
        lock (Gate)
        {
            if (!Active) return 0L;
            return InTalks(except).Sum(t => (long)t.Terms.Signing.Amount)
                + Data.Value.Entries.Where(e => e.State == State.Waiting && e.Key.Person != except).Sum(e => (long)e.Terms.Signing.Amount);
        }
    }

    /// <summary>What everyone else is offered now, in open talks or as the answer to a rival bid.</summary>
    private static List<(string Person, Terms Terms)> InTalks(string except)
    {
        var open = DataOffers.ContractOffers.Snapshot().Where(o => o._isActiveNegolations && o.UserId != except && !string.IsNullOrEmpty(o.Id)).GroupBy(o => o.Id).ToDictionary(o => o.Key, o => o.First().UserId);
        return Data.Value.Offers.Where(o => open.ContainsKey(o.Key)).Select(o => (open[o.Key], o.Value))
            .Concat(Data.Value.Entries.Where(e => e.State == State.Running && e.Key.Person != except && e.Terms.Bid?.Answer != null).Select(e => (e.Key.Person, e.Terms.Bid!.Answer!.Terms))).ToList();
    }

    /// <summary>The fee for the option to buy in an agreed loan that hasn't begun, or 0.</summary>
    internal static int OptionFee(ContractOffer deal)
    {
        lock (Gate) return Active && Data.Value.Entries.Find(e => e.State == State.Waiting && e.Key.IsFor(Deal(deal)))?.Terms.Option is { Agreed: true } option ? option.Fee : 0;
    }

    /// <summary>How many loans have an option to buy, for the question before they rest. Also counts those that rest already.</summary>
    internal static int Options { get { lock (Gate) return GameEvents.IsCareerOpen ? Data.Value.Entries.Count(e => e.State is State.Running or State.Waiting && e.Terms.Option.Agreed) : 0; } }

    /// <summary>Everyone whose contract has terms in use now, or had them on a day before, even if the contract has ended or rests since.</summary>
    internal static List<(DataUser Person, Terms Terms)> InUse(DateTime? before = null)
    {
        lock (Gate) return Active ? Matching(Data.Value.Entries, before) : new();
    }

    private static List<(DataUser Person, Terms Terms)> Matching(IEnumerable<Entry> entries, DateTime? before = null) =>
        entries.Where(e => before is { } day ? e.WasInUse(day) : e.State == State.Running && Running(DataUsers.Get(e.Key.Person)) == e)
            .Select(e => (Person: DataUsers.Get(e.Key.Person), e.Terms)).Where(e => e.Person != null).ToList();

    /// <summary>The terms stored for players at other clubs, in random order. They can be out of date, so compare with <see cref="For"/>. Only use it inside <see cref="Run"/>.</summary>
    internal static IEnumerable<(DataPlayer Player, Terms Terms)> AtOthers() => Data.Value.Away.Values.Where(e => e.State == State.Running)
        .OrderBy(_ => System.Random.Shared.Next()).Select(e => (Player: DataPlayers.Get(e.Key.Person), e.Terms)).Where(e => e.Player != null);

    internal static List<PlusClauses.Use> Uses => Data.Value.Uses;
    internal static bool AnyUse(Func<PlusClauses.Use, bool> test) { lock (Gate) return Active && Uses.Any(test); }
    internal static List<CoreBuyouts.Core> Cores => Data.Value.Cores;
    /// <summary>Only use it inside <see cref="Run"/>.</summary>
    internal static Dictionary<string, DateTime> CoreRefusals => Data.Value.CoreRefusals;
    internal static bool AnyCore(Func<CoreBuyouts.Core, bool> test) { lock (Gate) return Active && Cores.Any(test); }

    /// <summary>The payment plans, and the day until which clubs count them for less. Only use these two inside <see cref="Run"/>.</summary>
    internal static List<PaymentPlans.Plan> Plans => Data.Value.Plans;
    internal static DateTime? PlanLateUntil { get => Data.Value.PlanLateUntil; set => Data.Value.PlanLateUntil = value; }

    /// <summary>The plans of other clubs, and which of them have paid on time. Only use these two inside <see cref="Run"/>.</summary>
    internal static List<ClubPlans.Plan> TheirPlans => Data.Value.ClubPlans;
    internal static void CheckClubPlans(List<ClubPlans.Plan> plans)
    {
        if (plans.Exists(plan => plan is not { Valid: true }) || plans.Select(plan => plan.Offer).Distinct().Count() != plans.Count)
            throw new JsonException("Incomplete payment plan of a club.");
    }
    internal static Dictionary<string, bool> ClubsPaid => Data.Value.ClubsPaid;
    internal static Dictionary<string, JsonElement> Extras => Data.Value.Other;

    /// <summary>
    /// The payment plan of a bid that is out, or null for a cash bid. Also while Quality Plus is off or has stopped, as the game would then take the
    /// whole price. Throws if the bid has a plan that can't be read.
    /// </summary>
    internal static PaymentPlans.Plan? BidPlan(string offer)
    {
        lock (Gate)
        {
            if (!GameEvents.IsCareerOpen || string.IsNullOrEmpty(offer)) return null;
            var book = Data.Value;
            if (book.UnreadPlans.Contains(offer, StringComparison.Ordinal)) throw new InvalidOperationException("The payment plan of this bid can't be read.");
            return book.Plans.Find(plan => plan.State == PaymentPlans.PlanState.Open && plan.Offer == offer);
        }
    }

    /// <summary>What promised places are counted from. Only use these three inside <see cref="Run"/>.</summary>
    internal static List<CountedMatch> Matches => Data.Value.Matches;
    internal static DateTime CountedTo { get => Data.Value.CountedTo; set => Data.Value.CountedTo = value; }

    /// <summary>What the core reminder has sent. Only use it inside <see cref="Run"/>.</summary>
    internal static Dictionary<DateTime, int> CoreWarned => Data.Value.CoreWarned;

    /// <summary>Starts a new count for one person. The matches stay, so that none of them is counted again.</summary>
    internal static void Recount(string person)
    {
        foreach (var match in Matches) match.Played.Remove(person);
    }

    /// <summary>How many others are promised a start, in contracts that run or are agreed and in open offers. Whoever has a booked move away doesn't count.</summary>
    internal static int Starters(string except)
    {
        lock (Gate)
        {
            if (!Active) return 0;
            var leaving = DataOffers.ContractTransfers.Snapshot().Where(d => d._isActiveNegolations && ClubOf(MemberContract.ResolveDestinationTeamId(d)) != GlobalValues.TeamId)
                .Select(d => d.UserId).ToHashSet();
            return Data.Value.Entries.Where(e => e.State is State.Running or State.Waiting && e.Key.Person != except).Select(e => (Person: e.Key.Person, e.Terms)).Concat(InTalks(except))
                .Where(t => t.Terms.Promise.Place == PlusPlace.Starter && !leaving.Contains(t.Person)).Select(t => t.Person).Distinct().Count();
        }
    }

    internal static Terms? Start(DataUser person)
    {
        lock (Gate) return Active && Current(person) is { } key ? Add(key, State.Running) : null;
    }

    private static Terms? Add(Key key, State state, string? before = null)
    {
        if (!key.Valid) return null;
        var entries = Data.Value.Entries;
        var found = entries.Find(e => e.State == state && (state == State.Waiting ? e.Key.IsFor(key) : e.Key.Matches(key)));
        if (found != null) return found.Terms;
        var added = new Entry { Key = key, State = state, Before = before };
        entries.Add(added);
        return added.Terms;
    }

    private static Entry? Running(DataUser? person) => Current(person) is { } key
        ? Data.Value.Entries.Find(e => e.State == State.Running && e.Key.Matches(key)) : null;

    internal static Terms? For(DataUser person)
    {
        lock (Gate)
        {
            if (!Active) return null;
            if (Data.Value.Away.TryGetValue(person.Id, out var away) && away.State == State.Running
                && Current(person) is { } now && away.Key.Matches(now)) return away.Terms;
            return Running(person)?.Terms;
        }
    }

    /// <summary>The terms that rest at the player's own club during a loan, or null.</summary>
    internal static Terms? Resting(DataUser person)
    {
        lock (Gate) return Active && Current(person) is { } now ? Data.Value.Entries.Find(e => e.State == State.Parked && e.Loan?.Matches(now) == true)?.Terms : null;
    }

    /// <summary>
    /// The first day of an agreed deal, before the contract it replaces is ended. A renewal with the same or a lower place goes on with the count and
    /// an open warning. A new or a higher promise starts afresh.
    /// </summary>
    private static void Begin(Entry entry, Key now)
    {
        var old = Data.Value.Entries.Find(e => e.State == State.Running && e.Key.Person == now.Person && e.Key.Club == now.Club);
        var before = old?.Terms;
        if (entry.Terms.Clause.Amount > 0 && DataPlayers.Get(now.Person) is { } player)
        {
            // A renewal keeps the date of the last clause, also from before a contract without one, unless it won against a rival bid. Has can't
            // be asked for that mark, as it sees nothing while Open compares. The game keeps the offer id on a renewal, and a new signing has another.
            var usable = old?.Payments.Contains("kept-" + entry.Key.Offer) == true ? null
                : Data.Value.Entries.LastOrDefault(e => e.Key.IsFor(now) && e.Terms.UsableFrom != null
                    && (e.State == State.Running || e.State == State.Ended && e.Reason == "Renewed"))?.Terms.UsableFrom;
            PlusClauses.Sign(entry.Terms, player, now.Start, usable);
        }
        entry.Run(now);
        var place = entry.Terms.Promise.Place;
        if (before == null || place > before.Promise.Place) Recount(now.Person);
        else if (PlusPlaces.ShareOf(place) > 0) entry.Terms.Warned = before.Warned;
    }

    private static void Started(Signing signing)
    {
        var person = signing.Person;
        if (Current(person) is not { } now || now.Start != Day(signing.Contract.TransferDate) || now.Club != ClubOf(signing.To?.Id)) return;
        // EndContract already removed the borrower from TeamId. ProcessLoanReturn puts it on the new offer.
        var from = ClubOf(signing.IsLoanReturn ? signing.Contract.TeamOutput : signing.From?.Id);
        var before = signing.PreviousStart is { } start && from != "" ? new Key(person.Id, from, start.Date, signing.PreviousOfferId) : null;
        var entries = Data.Value.Entries.Where(e => e.Key.Person == person.Id).OrderBy(e => e.State != State.Waiting).ToList();
        if (Data.Value.Away.TryGetValue(person.Id, out var away)) entries.Add(away);
        foreach (var entry in entries)
        {
            if (entry.State == State.Ended) continue;
            if (entry.State == State.Waiting)
            {
                // CurrentOffer still names the original signing after a renewal, so ask the offer that was signed.
                if (entry.Key.IsFor(now with { Offer = signing.Contract.Id })) Begin(entry, now);
            }
            else if (entry.State == State.Parked && signing.IsLoanReturn && !signing.IsLoan && now.Club == entry.Key.Club
                && before != null && entry.Loan?.Matches(before) == true)
                entry.Run(now);
            else if (entry.State == State.Running && signing.IsLoan && before != null && entry.Key.Matches(before)
                && ClubOf(person.Contract.LoanParentTeamId) == before.Club && before.Club != now.Club)
                (entry.State, entry.Loan, entry.Terms.Warned, entry.Terms.Bid) = (State.Parked, now, null, null);
            else entry.End(from == now.Club ? "Renewed" : signing.IsLoanReturn ? "Returned" : "Transferred", now.Start);
        }
        if (away?.State == State.Ended) Data.Value.Away.Remove(person.Id);
        if (from != now.Club && PlusClauses.NewSigning(signing) is { } terms)
            Data.Value.Away[person.Id] = new Entry { Key = now, State = State.Running, Terms = terms };
    }

    /// <summary>
    /// For a deal that began while nobody was looking. The game doesn't note a renewal in the contract's history, but its finished deal stays in the
    /// list with the day it really began.
    /// </summary>
    private static bool HasStarted(Entry entry, Key now, List<ContractOffer> deals)
    {
        if (entry.Key.IsFor(now)) return true;
        if (now.Offer != entry.Before) return false;
        var done = deals.Where(d => !d._isActiveNegolations && d.UserId == now.Person && Day(d.TransferDate) == now.Start).ToList();
        return done.Count == 1 && entry.Key.IsFor(now with { Offer = done[0].Id });
    }

    /// <summary>Ends what no longer matches the game. Never infers a return from the club alone, or an expiry from EndDate: the game can delay both.</summary>
    private static List<(string Person, string Reason)> Compare(string? personId = null, string? departure = null)
    {
        var ended = new List<(string Person, string Reason)>();
        List<ContractOffer>? deals = null;
        if (personId == null) CheckOffers();
        var entries = Data.Value.Entries;
        // Agreed deals first: one that has begun explains why the terms before it no longer match.
        foreach (var entry in entries.OrderBy(e => e.State != State.Waiting).ToList())
        {
            var key = entry.Key;
            if (entry.State == State.Ended || personId != null && key.Person != personId) continue;
            var person = DataUsers.Get(key.Person);
            var retired = person?.TryCast<DataPlayer>() is { Retired: true };
            var now = Current(person);
            var last = now == null ? person?.Contract?.Departures.Snapshot().LastOrDefault() : null;
            if (last != null && ClubOf(last.TeamOutput) != (entry.Loan ?? key).Club) last = null;
            if (entry.State == State.Waiting)
            {
                deals ??= DataOffers.ContractTransfers.Snapshot();
                if (now != null && HasStarted(entry, now, deals)) Begin(entry, now);
                else if (person == null || retired || !deals.Any(d => d._isActiveNegolations && d.UserId == key.Person && key.IsFor(Deal(d))))
                {
                    entries.Remove(entry);
                    ended.Add((key.Person, last?.Departure.ToString() ?? "Not started")); // A release takes an agreed renewal with it.
                }
                continue;
            }

            if (now != null && (entry.State == State.Running ? key.Matches(now)
                : person!.Contract.TypeContract == TypeContract.LOAN && ClubOf(person.Contract.LoanParentTeamId) == key.Club
                    && entry.Loan?.Matches(now) == true)) continue;
            if (now != null && entries.Exists(e => e.State == State.Running && e.Key.Matches(now)))
            {
                entry.End(key.Club == now.Club ? "Renewed" : "Transferred", now.Start);
                continue;
            }
            // The day can finish before the queued Left event arrives.
            if (last != null && Day(last.TransferDate) < key.Start.Date) last = null;
            entry.End(retired ? nameof(DepartureReason.Retired) : departure ?? last?.Departure.ToString() ?? "No match",
                now?.Start ?? Day(last?.TransferDate ?? GlobalValues.CurrentDate));
            ended.Add((key.Person, entry.Reason!));
        }
        return ended;
    }

    // While a day passes, someone can be between two clubs on the other thread. The check after the day sees where they ended up.
    private static bool IsDayPassing => CalendarController.Instance is { IsDayInProgress: true };

    private static void Gone(DataUser person, DepartureReason reason)
    {
        if (Current(person) == null) Data.Value.Away.Remove(person.Id);
        if (!IsDayPassing) Tell(Compare(person.Id, reason.ToString()));
    }

    // The player knows about a release, and about a contract that ran out.
    private static void Tell(List<(string Person, string Reason)> ended)
    {
        var names = string.Join(", ", ended.Where(e => e.Reason is not (nameof(DepartureReason.ReleasedByClub) or nameof(DepartureReason.ContractExpired)))
            .Select(e => DataUsers.Get(e.Person)).Where(p => p != null).Select(p => LinkFormatter.DisplayName(p!)).Distinct());
        if (names != "") Messages.Show(T($"Extra terms ended: {names}. The contract or deal they belonged to is gone."), 12f, null, null, true);
    }

    /// <summary>Whether this contract has the receipt of a payment or a consequence.</summary>
    internal static bool Has(Terms terms, string id)
    {
        lock (Gate) return Active && Data.Value.Entries.Find(e => e.Terms == terms)?.Payments.Contains(id) == true;
    }

    /// <summary>Notes a consequence that costs no money. True only the first time for each contract and id.</summary>
    internal static bool Once(Terms terms, string id)
    {
        lock (Gate)
        {
            if (!Active || Data.Value.Entries.Find(e => e.Terms == terms) is not { } entry || entry.Payments.Contains(id)) return false;
            entry.Payments.Add(id);
            return true;
        }
    }

    /// <summary>
    /// Whether this was paid. A crash or an error can leave only the game's half of a payment, so its books are asked too, and the receipt is made up for.
    /// </summary>
    internal static bool WasPaid(Terms terms, string id)
    {
        lock (Gate)
        {
            if (!Active || Data.Value.Entries.Find(e => e.Terms == terms) is not { } entry) return false;
            if (entry.Payments.Contains(id)) return true;
            if (!IsBooked(Tag(entry, id))) return false;
            entry.Payments.Add(id);
            return true;
        }
    }

    private static string Tag(Entry entry, string id) => $"[QP:{id}:{entry.Key.Person}:{entry.Key.Start.Ticks / TimeSpan.TicksPerDay}]";

    /// <summary>Whether a booking with this tag at its end is in the game's books of your club or academy.</summary>
    internal static bool IsBooked(string tag) => new[] { DataFinances.Club, DataFinances.Academy }.Any(ledger =>
        ledger?.Transactions.Snapshot().Any(t => t.Description?.EndsWith(tag, StringComparison.Ordinal) == true) == true);

    /// <summary>
    /// Pays once for each contract and id, for terms from <see cref="InUse"/>. <paramref name="book"/> has to end the booking's description with the tag it gets.
    /// </summary>
    internal static bool TryPay(Terms? terms, string id, Action<string> book)
    {
        lock (Gate)
        {
            if (string.IsNullOrWhiteSpace(id) || terms == null || !Active || Data.Value.Entries.Find(e => e.Terms == terms) is not { } entry || entry.Payments.Contains(id)) return false;
            if (WasPaid(terms, id)) return false;
            var tag = Tag(entry, id);
            // FinanceOperation can notify other mods before it returns.
            entry.Payments.Add(id);
            var booked = false;
            // The loader swallows an error inside a patched game function, so only the books tell whether it worked.
            try { book(tag); booked = IsBooked(tag); }
            finally { if (!booked) entry.Payments.Remove(id); }
            return booked;
        }
    }
}
