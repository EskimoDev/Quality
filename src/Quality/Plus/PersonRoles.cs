using System.Collections.Generic;
using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

internal static partial class PlusCharacter
{
    /// <summary>Whether someone would think about another role because they hardly play or their contract runs out.</summary>
    internal static bool HasLittleToLose(DataPlayer player) => ContractHelper.GetContractMonthsRemaining(player) <= PlusNumbers.LastMonths
        || DaysBenched(player, GlobalValues.DataTeam) >= PlusNumbers.BenchedDays;
}

/// <summary>The IGL, the academy team's leader, and stepping back for a young player.</summary>
internal static partial class PersonCharacter
{
    [ThreadStatic] private static bool _filling;
    private static string? _leading; // Whose contract window is open with an offer to lead the academy team.
    private static bool _opening;

    /// <summary>What a player says about a role: words, their colour, and the button if there is something to do.</summary>
    /// <param name="Title">What an answer is about, for a role that names somebody.</param>
    internal readonly record struct Role(string Text, ButtonColor Color, string Button = "", Action? Click = null, string Title = "");

    private static void AttachRoles()
    {
        AcademyRules.MayJoin += player =>
        {
            lock (Gate) return Current?.Clubs.GetValueOrDefault(GlobalValues.TeamId)?.Lead is { Moved: true } lead && lead.Id == player.Id;
        };
        // Before a save on the same frame. The move itself waits until the game has finished with the contract.
        GameEvents.ContractStarted += signing => Change(book =>
        {
            var club = Here(book);
            if (club.Lead is not { } lead || lead.Id != signing.Person.Id) return;
            if (lead.Offer == signing.Contract.Id) (lead.Due, lead.Since) = (true, Today);
            else if (lead.Moved && signing.To?.IsAcademy == true) (lead.Wage, lead.Promise) = (0, new()); // Goes on there, under the new contract.
            else club.Lead = null;
        });
        // The last look at the old contract, as the new one can begin during the day.
        DayAdvance.Before(Plugin.Id, _ => Change(book =>
        {
            if (Here(book).Lead is { Due: false } lead && DataPlayers.Get(lead.Id) is { } player) Remember(lead, player);
        }));
        GameEvents.Signed += _ =>
        {
            // The rest of the day still works with the squads on its own thread. CheckLeader makes the move after it.
            if (CalendarController.Instance is not { IsDayInProgress: true }) Change(book => MoveLeader(Here(book)));
        };
        GameEvents.CareerOpened += () => _leading = null;
    }

    private static void CheckRoles(Book book)
    {
        if (GlobalValues.DataTeam is not { } team) return;
        var club = Here(book);
        CheckIgl(club, team);
        CheckLeader(book, club);
        CheckSteps(club);
    }

    // The IGL

    private static DataPlayer? Igl(DataTeam? team) => (team?.GetMainSquadPlayers()).Snapshot().FirstOrDefault(p => p.IsIGL);
    private static int Voice(DataPlayer player) => Trait(player.Id, PersonTrait.Voice);
    private static bool Starts(DataPlayer player) => player.TeamId == GlobalValues.TeamId && GlobalValues.DataTeam.MainSquad.Contains(player.Id);

    // The game picks somebody itself when the role is empty.
    private static void Filling(DataTeam __instance, out bool __state)
    {
        __state = _filling;
        _filling = true;
    }

    private static void Filled(bool __state) => _filling = __state;

    // Nobody saw who got the role in a pause, so someone new was chosen. The same cover goes on, with its days moved.
    private static void ForgetIgl(Club club, string team, int gap)
    {
        if (club.Next is { Day: > 0 } next) next.Day += gap;
        var now = team == GlobalValues.TeamId ? Igl(GlobalValues.DataTeam)?.Id ?? "" : "";
        if (now == (club.Next?.Id ?? club.Igl)) return;
        // What the manager took before the pause still counts.
        if (club.Next is { Taken: true } && now != "" && now != club.Igl) club.Next = new() { Id = now, Taken = true };
        else (club.Igl, club.Covering, club.Before, club.Next) = (now, false, "", null);
    }

    /// <summary>Whether the IGL only covers, the way SettleIgl will count it. A change nobody saw is the game's own.</summary>
    private static bool Covers(Club club, DataPlayer now)
    {
        var next = club.Next?.Id == now.Id ? club.Next : null;
        var voice = next?.Voice ?? Voice(now);
        if (club.Igl == now.Id) return club.Covering && (next == null || next.Filled || voice < 0);
        if (!Has(now.Id) || club.Igl == "" && club.Next == null) return false; // The first one Quality sees has the role for good.
        return next == null || next.Filled || next.Day > 0 && voice < 0;
    }

    /// <summary>The last day for an IGL who only covers. It counts from the day they got the role.</summary>
    private static int CoverEnd(Club club, DataPlayer now)
    {
        var until = club.Members.GetValueOrDefault(now.Id)?.CoverUntil ?? 0;
        var day = club.Next?.Id == now.Id ? club.Next!.Day : Today;
        return club.Igl == now.Id || day < until ? until : day + CoverDays;
    }

    /// <summary>Compares the IGL with the one of the last day. Nobody in between counts.</summary>
    private static void SettleIgl(Club club)
    {
        if (Igl(GlobalValues.DataTeam) is not { } now) return;
        var (covers, until) = (Covers(club, now), CoverEnd(club, now));
        if (club.Igl != now.Id)
        {
            if (!club.Covering) club.Before = club.Igl;
            club.Igl = now.Id;
            if (covers && club.For(now.Id) is var member && member.CoverUntil != until) (member.CoverUntil, member.Reminded) = (until, false);
        }
        (club.Covering, club.Next) = (covers, null);
    }

    private static void CheckIgl(Club club, DataTeam team)
    {
        if (!club.Covering || Igl(team) is not { } now) return;
        var member = club.For(now.Id);
        var next = After(club, team, now);
        if (Today < member.CoverUntil)
        {
            if (member.Reminded || member.CoverUntil - Today > CoverNotice || next?.Id == now.Id) return;
            member.Reminded = true;
            RoleLetter(now, T($"Covers as IGL until {Date(member.CoverUntil):d MMMM yyyy}.") + " "
                + (next == null ? T("Nobody else in the starting five would do it.") : T($"Then {next.Nick} has the role.")));
            return;
        }
        if (next == null) return; // The cover goes on until there is somebody.
        if (next.Id == now.Id) { club.Covering = false; return; }
        team.SetIGL(next.Id);
        SettleIgl(club); // This day is counted already.
        if (next.IsIGL) RoleLetter(now, T($"The 90 days as IGL are over. {next.Nick} has the role."));
    }

    /// <summary>Who has the role once the cover is over: the one before, the cover if they are willing, or the best of the others who are.</summary>
    private static DataPlayer? After(Club club, DataTeam team, DataPlayer now)
    {
        var willing = team.GetMainSquadPlayers().Snapshot().Where(p => Voice(p) >= 0).ToList();
        return willing.Find(p => p.Id == club.Before) ?? willing.Find(p => p.Id == now.Id) ?? willing.OrderByDescending(p => DataTeam.CaptainScore(p)).FirstOrDefault();
    }

    private static void RoleLetter(DataPlayer p, string text) =>
        Emails.Send(T($"{p.Nick}: agreed role, {Date(Today):d MMMM yyyy}"), $"{Emails.Link(p)}\n\n{text}", EmailAuthorFactory.Create(p));

    /// <summary>The tick on Squad. It asks the same as the player's page.</summary>
    private static bool Ticked(PlayerSquadCard __instance)
    {
        try
        {
            if (!Active || __instance._player is not { } player || !Own(player) || !Starts(player)) return true;
            Appoint(player);
            return false;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not ask about the IGL. {e}"); return true; }
    }

    /// <summary>The last day they would do it, or the first day they can be asked again. Both are null for someone who does it for good.</summary>
    private static (DateTime? Until, DateTime? Again) Cover(DataPlayer player)
    {
        var (voice, agreed) = (Voice(player), AgreedVoice(player.Id));
        if (voice >= 0 && !(agreed < 0)) return (null, null);
        var until = Find(player.Id)?.CoverUntil ?? 0;
        if (until > 0 && Today >= until && Today < until + CoverDays) return (null, Date(until + CoverDays));
        return agreed >= 0 ? (null, null) : (Date(Today < until ? until : Today + CoverDays), null);
    }

    internal static void Appoint(DataPlayer player)
    {
        Learn(player.Id, PersonTrait.Voice);
        var (until, again) = Cover(player);
        var title = T($"Make {player.Nick} IGL?");
        if (again is { } day)
        {
            NativeUi.Tell(title, T($"Not before {day:d MMMM yyyy}."));
            return;
        }
        var (now, then, changes) = TeamRating(player);
        var text = T($"Team rating {now:0.0} to {then:0.0}.") + changes + "\n";
        var question = AskIgl(player);
        if (question.How != null)
        {
            IglWindow.Question(player, question, text, until, () => Give(player, question));
            return;
        }
        if (until is { } end) text += " " + T($"Would cover until {end:d MMMM yyyy}.");
        if (Igl(GlobalValues.DataTeam) is { } before && before.Id != player.Id) text += " " + T($"{before.Nick} gives up the role.");
        NativeUi.Ask(title, text, () => Give(player, question));
    }

    /// <param name="asked">What the question said.</param>
    private static void Give(DataPlayer player, IglQuestion asked)
    {
        // The day or the squad can have changed behind the question.
        if (!Active || !Own(player) || !Starts(player) || Cover(player).Again != null) return;
        if (AskIgl(player) is var now && (Said(now) != Said(asked) || !now.CanPay))
        {
            Appoint(player);
            return;
        }
        GlobalValues.DataTeam.SetIGL(player.Id);
        // The game only moves the tick. The cards would show the old ratings until Squad is opened again.
        if (MainWindows._instance?._currentWindow?.TryCast<SquadWindow>() is { } squad) squad.Renew();
        GameParts.Refresh();
        EmailCards.Refresh(); // A letter that asked for the role back has nothing left to ask.
    }

    /// <summary>
    /// The average of the starting five's own ratings, now and with this IGL, and a line for each player whose rating changes. The game works a rating
    /// out each time from who has the role, so these are the numbers Squad shows afterwards.
    /// </summary>
    private static (float Now, float Then, string Changes) TeamRating(DataPlayer next)
    {
        var five = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot();
        var before = five.Where(p => p.IsIGL).ToList();
        var ratings = five.Select(p => p.Rating).ToList();
        try
        {
            foreach (var p in five) p.IsIGL = p.Id == next.Id;
            var lines = "";
            foreach (var (p, was) in five.Zip(ratings).OrderByDescending(p => p.First.Id == next.Id))
            {
                var (from, to) = (was.ToString("0.0", Translations.Culture), p.Rating.ToString("0.0", Translations.Culture));
                if (from != to) lines += "\n" + T($"{p.Nick}: {from} to {TrainingPage.Tag(p.Rating > was ? TrainingPage.Good : TrainingPage.Bad) + to + "</color>"}");
            }
            return (ratings.Average(), five.Average(p => p.Rating), lines);
        }
        finally
        {
            foreach (var p in five) p.IsIGL = before.Exists(b => b.Id == p.Id);
        }
    }

    // The leader of the academy team

    private static (int Months, int Wage) LeadTerms(DataPlayer p) => (Math.Min(LeadMonths - 1, MonthsLeft(p) + LeadMore), LeadWageOf(p));
    private static int LeadWageOf(DataPlayer p) => (int)Math.Ceiling(p.Salary * LeadWage);
    private static int MonthsLeft(DataPlayer p) => Math.Max(0, ContractHelper.GetContractMonthsRemaining(p));

    /// <summary>Whether the open contract window is an offer to lead the academy team, and the wage for that.</summary>
    internal static bool IsLeading(string id) => _leading == id && Active && IsWindowOpenFor(id);
    private static bool IsWindowOpenFor(string id) => PopupCreator.Instance?._popupContractOffer is { } window && window != null
        && window.gameObject.activeInHierarchy && window._user?.Id == id;
    internal static int? LeadWageFor(DataPlayer player) => IsLeading(player.Id) ? LeadWageOf(player) : null;

    private static string? WhyNotLead(Club club, DataPlayer p)
    {
        if (Voice(p) < 0) return T("Not in this career.");
        if (GlobalValues.DataTeam.GetAcademyTeam() is not { } academy) return T("There is no academy team.");
        if (club.Lead is { } lead && DataPlayers.Get(lead.Id) is { } other) return T($"{other.Nick} has this role.");
        if (Judging(p.Id)) return T("The agreed terms come first.");
        if (ContractEngine.IsOnLoan(p)) return T("Not during a loan.");
        if (Voice(p) == 0 && !PlusCharacter.HasLittleToLose(p)) return T("Only after 30 days on the bench or with 6 months left.");
        return HasSeat(academy) ? null : T("The academy team is full.");
    }

    // The game has the same limit for both of your teams.
    private static bool HasSeat(DataTeam team) => team.FullSquad.Count + AiMarketRules.CountPendingIncomingTransfers(team) < AcademySeats;

    private static bool CanLead(DataPlayer player, out string? talent)
    {
        talent = null;
        lock (Gate)
        {
            if (Current is not { } book || !Own(player) || player.Age < VeteranAge || WhyNotLead(Here(book), player) != null) return false;
            talent = Talent(Here(book), player)?.Nick;
            return true;
        }
    }

    // The move ends the game's own promises to the player, so that question comes before the offer.
    internal static void OfferLead(DataPlayer player)
    {
        if (CanLead(player, out _) && !AcademyRules.AskAboutPromises(player, () => OpenLead(player))) OpenLead(player);
    }

    private static void OpenLead(DataPlayer player)
    {
        if (!CanLead(player, out var talent)) return; // Things can have changed behind the question.
        if (ContractWindow.WhyNot(player, alone: true) is { } reason)
        {
            Messages.Show(reason);
            return;
        }
        var (months, wage) = LeadTerms(player);
        var text = T($"${(long)months * wage:N0} for {months} months, of which ${(long)Math.Min(months, MonthsLeft(player)) * player.Salary:N0} is owed already. One academy place.");
        if (talent != null) text += " " + T($"{talent} waits 16 weeks for maps instead of 8.");
        (_leading, _opening) = (player.Id, true);
        try { PopupCreator.Instance.ShowOffer(player); }
        finally { _opening = false; }
        Messages.Show(text, 20f);
    }

    // The contract page opens the window again after a visit elsewhere, when the old one is closed. Any other way in is an ordinary offer.
    // First, as that page opens in a hook too.
    [HarmonyPriority(Priority.First)]
    private static void OtherOffer(DataUser player)
    {
        try
        {
            if (!_opening && _leading is { } id && (id != player?.Id || GamePages.Current != Plugin.Id + ".contract" || IsWindowOpenFor(id))) _leading = null;
        }
        catch (Exception e)
        {
            _leading = null;
            Plugin.Logger.LogError($"Could not check the academy leader's contract window. {e}");
        }
    }

    private static void FillLead(DataUser user, ref int wage, ref int duration, bool isEmail, bool isAfterTransfer)
    {
        try
        {
            if (_leading == null) return;
            // An answer or another player means that the window from before was closed unsent.
            if (isEmail || isAfterTransfer || user?.Id != _leading) _leading = null;
            else if (Active && user!.TryCast<DataPlayer>() is { } player) (duration, wage) = LeadTerms(player);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not fill in the contract. {e}"); }
    }

    private static void LeadSent(ContractOfferPopup __instance) => Change(book =>
    {
        if (_leading is not { } id || __instance._isCreateInEmails || __instance._isAfterTransfer || __instance._user?.Id != id || DataPlayers.Get(id) is not { } player
            || DataOffers.ContractOffers.Snapshot().LastOrDefault(o => o.UserId == id && o._isActiveNegolations) is not { } offer) return;
        var club = Here(book);
        var lead = club.Lead = new() { Id = id, Offer = offer.Id, Talent = Talent(club, player)?.Id ?? "" };
        Remember(lead, player);
        _leading = null;
        GameParts.Refresh();
    });

    private static void Remember(Leader lead, DataPlayer player)
    {
        lead.Wage = player.Salary;
        if (PlusContracts.IsActive) lead.Promise = PlusContracts.For(player)?.Promise ?? new();
    }

    /// <summary>The answer to an offer to lead the academy team, or to a new contract for whoever does. Null for every other offer.</summary>
    private static bool? LeadAnswer(ContractOffer offer)
    {
        if (Current?.Clubs.GetValueOrDefault(GlobalValues.TeamId)?.Lead is not { } lead || lead.Id != offer.UserId || offer.TypeContract != TypeContract.FULLTIME
            || !DataTeam.IsOwnedByUser(offer.TeamInput) || DataPlayers.Get(lead.Id) is not { } player) return null;
        var fits = offer.TransferDate.AddMonths(offer.DurationMonth).Ticks <= GlobalValues.CurrentDate.AddMonths(LeadMonths).Ticks;
        if (lead.Moved) return fits || player.TeamId == GlobalValues.TeamId ? null : false; // The wage is up to the ordinary talks then.
        return lead.Offer == offer.Id ? fits && offer.Salary >= LeadWageOf(player) : null;
    }

    // It has an out parameter that the interop may write as ref.
    private static readonly MethodInfo LanHolds = AccessTools.Method(typeof(PlayerSquadCard), nameof(PlayerSquadCard.LanHoldingTheMove));
    private static bool IsLanHolding(DataTeam team, DataTeam academy) => LanHolds.Invoke(null, new object?[] { team, academy, null }) != null;

    private static void SendDown(DataPlayer player, DataTeam team, DataTeam academy)
    {
        team.RemoveUser(player);
        academy.AddUser(player);
        DataOffers.MoveSellerSide(player.Id, team.Id, academy.Id);
    }

    /// <summary>
    /// The game drops a contract that would move someone from the main team to the academy, so this one is an ordinary renewal, and here the
    /// player changes teams with the same three steps as after the button on Squad.
    /// </summary>
    private static void MoveLeader(Club club)
    {
        if (club.Lead is not { Due: true, Moved: false } lead || IsOverdue(lead) || DataPlayers.Get(lead.Id) is not { Retired: false } player
            || GlobalValues.DataTeam is not { } team || team.GetAcademyTeam() is not { } academy) return;
        if (player.TeamId == team.Id)
        {
            if (player.PhysicalStatus is { CurrentStatus: PhysicalStatusType.Vacation or PhysicalStatusType.OnEvent } || !HasSeat(academy)
                || IsLanHolding(team, academy)) return; // Tried again each day.
            SendDown(player, team, academy);
        }
        if (player.TeamId != academy.Id) return;
        lead.Moved = true;
        GameParts.Refresh();
    }

    /// <summary>Whether the move had to wait for more than 8 weeks.</summary>
    private static bool IsOverdue(Leader lead) => !lead.Moved && lead.Since > 0 && Today - lead.Since > PlusNumbers.CountedDays;

    // The lower wage was for leading the academy team. A wage raised since then stays.
    private static void EndLead(Club club, Leader lead, DataPlayer player)
    {
        if (player.Salary < lead.Wage) player.Contract.SetWage(lead.Wage);
        var now = PlusContracts.For(player)?.Promise;
        var before = now != null && PlusPlaces.ShareOf(now.Place) > PlusPlaces.ShareOf(lead.Promise.Place) ? now : lead.Promise;
        if (!GiveBack(club.For(player.Id), player, before, T($"The agreement to lead the academy team has ended. The wage is ${player.Salary:N0} a month."))) return;
        club.Lead = null;
    }

    /// <summary>
    /// Puts back what was promised before an agreement about a role, and writes. With five promised starts by now there is a notice about it.
    /// False if that has to wait for another matter, or for QP Contracts to be on.
    /// </summary>
    private static bool GiveBack(Member member, DataPlayer player, PlusContracts.Promise before, string words = "")
    {
        var some = before.Place != PlusPlace.None;
        var room = before.Place != PlusPlace.Starter || PlusCharacter.MayPromiseStarter(PlusContracts.Starters(player.Id));
        if (!room && member.Open != null || member.Open is { Cause: Cause.Promise, State: Stage.Waiting or Stage.Notice }) return false;
        var terms = some ? PlusContracts.Start(player) : PlusContracts.For(player);
        if (some && terms == null) return false;
        if (terms != null)
        {
            (terms.Promise, terms.Warned) = (before, null);
            PlusContracts.Run(() => PlusContracts.Recount(player.Id));
        }
        if (!room)
        {
            member.Open = NewMatter(Cause.Promise);
            member.Open.Place = before.Place;
        }
        else if (PlusPlaces.IsOn && PlusPlaces.ShareOf(before.Place) > 0)
            words = $"{words} {(before.Place == PlusPlace.Starter ? T("The promised starting place is back.") : T("The promised place in the rotation is back."))}".Trim();
        if (words != "") RoleLetter(player, words);
        GameParts.Refresh();
        return true;
    }

    private static void CheckLeader(Book book, Club club)
    {
        MoveLeader(club);
        if (club.Lead is not { } lead) return;
        var player = DataPlayers.Get(lead.Id);
        if (player is { Retired: false } && player.TeamId == GlobalValues.TeamId && (lead.Moved || IsOverdue(lead)))
        {
            EndLead(club, lead, player);
            return;
        }
        var team = lead.Moved ? GlobalValues.DataTeam.GetAcademyTeam()?.Id : GlobalValues.TeamId;
        if (player is not { Retired: false } || team == null || player.TeamId != team || !lead.Due && !IsOpen(lead.Offer))
        {
            club.Lead = null;
            GameParts.Refresh();
            return;
        }
        if (!lead.Moved) return;
        if (lead.Talent == "") lead.Talent = Talent(club, player)?.Id ?? "";
        if (DataPlayers.Get(lead.Talent) is not { } talent || !Own(talent) || TooFew(book, club, talent) == null) lead.BenchSince = 0;
        else if (lead.BenchSince == 0) lead.BenchSince = Today;

        static bool IsOpen(string id) => DataOffers.ContractOffers.Snapshot().Concat(DataOffers.ContractTransfers.Snapshot())
            .Any(o => o.Id == id && o._isActiveNegolations);
    }

    /// <summary>The leader's one talent. Their 8 weeks have to be over for as long again.</summary>
    private static bool WaitsLonger(Club club, string id) => club.Lead is { Moved: true } lead && lead.Talent == id
        && (lead.BenchSince == 0 || Today - lead.BenchSince < TalentDays - PlusNumbers.CountedDays);

    /// <summary>Your best young player on the bench, or in the five if there is nobody. Not one that somebody else has stepped back for.</summary>
    private static DataPlayer? Talent(Club club, DataPlayer except) => GlobalValues.DataTeam.GetAllPlayers().Snapshot()
        .Where(p => p.Id != except.Id && !p.Retired && p.Age <= TalentAge && !ContractEngine.IsOnLoan(p) && club.Members.Values.All(m => m.StepsBack != p.Id))
        .OrderBy(Starts).ThenByDescending(p => p.Rating).FirstOrDefault();

    // Stepping back

    private static void AgreeStep(DataPlayer player, string talent) => Change(book =>
    {
        var club = Here(book);
        if (PlacesRest || !Own(player) || Judging(player.Id) || Voice(player) <= 0 || Talent(club, player)?.Id != talent
            || PlusContracts.Start(player) is not { } terms) return;
        var member = club.For(player.Id);
        (member.StepsBack, member.GivenUp) = (talent, terms.Promise);
        (terms.Promise, terms.Warned) = (new(PlusPlace.Rotation, PlusPlace.Starter), null);
        PlusContracts.Run(() => PlusContracts.Recount(player.Id));
        GameParts.Refresh();
    });

    private static void CheckSteps(Club club)
    {
        if (PlacesRest) return;
        foreach (var (id, member) in club.Members.Where(m => m.Value is { Away: false, StepsBack: not "" }).ToList())
        {
            if (!Has(id) || DataPlayers.Get(id) is not { } player) continue;
            if (PlusContracts.For(player) is not { Promise: { Place: PlusPlace.Rotation } }) { member.StepsBack = ""; continue; }
            if (DataPlayers.Get(member.StepsBack) is { Retired: false } talent && (PlusContracts.ClubOf(talent.TeamId) == GlobalValues.TeamId
                || talent.Contract is { TypeContract: TypeContract.LOAN } loan && PlusContracts.ClubOf(loan.LoanParentTeamId) == GlobalValues.TeamId)) continue;
            if (GiveBack(member, player, member.GivenUp ?? new())) (member.StepsBack, member.GivenUp) = ("", null); // Otherwise tried again each day.
        }
    }

    // What the player's page shows

    /// <summary>Whether the Roles section is there for this player.</summary>
    internal static bool HasRoles(DataPlayer player) => Has(player.Id) && !player.Retired && player.Age >= VeteranAge
        && PlusContracts.ClubOf(player.TeamId) == GlobalValues.TeamId && !Hidden(player.Id);

    /// <summary>Nothing can be learned about someone neutral, so there the ordinary answers show at once.</summary>
    private static bool IsAsked(DataPlayer player) => Neutral(player.Id) || TraitShown(player.Id, PersonTrait.Voice);

    private static Role ToAsk(DataPlayer player, string text) => new(text, ButtonColor.Grey, T("Ask"), () => Learn(player.Id, PersonTrait.Voice));

    internal static Role IglRole(DataPlayer player)
    {
        lock (Gate)
        {
            if (!Starts(player)) return new(T("IGL in matches: only from the starting five."), ButtonColor.Grey);
            var club = Current?.Clubs.GetValueOrDefault(GlobalValues.TeamId);
            if (player.IsIGL && (club == null || !Covers(club, player))) return new(T("Is the IGL."), ButtonColor.Green);
            if (!IsAsked(player)) return ToAsk(player, T("IGL in matches"));
            void Click() => Appoint(player);
            if (player.IsIGL)
            {
                var text = T($"Covers as IGL until {Date(CoverEnd(club!, player)):d MMMM yyyy}.");
                return Voice(player) < 0 ? new(text, ButtonColor.Yellow) : new(text, ButtonColor.Yellow, T("Appoint"), Click);
            }
            var (until, again) = Cover(player);
            if (again is { } day) return new(T($"IGL in matches: not before {day:d MMMM yyyy}."), ButtonColor.Red);
            if (until != null) return new(T("Would cover for 90 days."), ButtonColor.Yellow, T("Appoint"), Click);
            var (now, then, _) = TeamRating(player);
            return new(T($"Would do it. Team rating {now:0.0} to {then:0.0}."), ButtonColor.Green, T("Appoint"), Click);
        }
    }

    internal static Role LeadRole(DataPlayer player)
    {
        lock (Gate)
        {
            if (Current is not { } book) return default;
            var club = Here(book);
            if (club.Lead is { } lead && lead.Id == player.Id)
                return lead.Moved ? new(T("Leads the academy team."), ButtonColor.Green)
                    : new(lead.Due ? T("Joins the academy team as soon as there is room.") : T("The offer for the academy team is out."), ButtonColor.Yellow);
            if (player.TeamId != GlobalValues.TeamId) return new(T("Is at the academy already."), ButtonColor.Grey);
            if (!IsAsked(player)) return ToAsk(player, T("Lead the academy team"));
            if (WhyNotLead(club, player) is { } reason) return new(reason, ButtonColor.Red);
            var (months, wage) = LeadTerms(player);
            return new(T($"Academy team: {months} months for ${wage:N0} a month."), ButtonColor.Green, T("Offer"), () => OfferLead(player));
        }
    }

    /// <summary>Null if nobody young is there to make room for, or no start is expected.</summary>
    internal static Role? StepRole(DataPlayer player)
    {
        lock (Gate)
        {
            if (Current is not { } book || PlacesRest || !Own(player)) return null;
            var club = Here(book);
            if (Find(player.Id)?.StepsBack is { Length: > 0 } agreed) return new(T($"Rotation, while {DataPlayers.Get(agreed)?.Nick} stays."), ButtonColor.Green);
            if (PlusContracts.For(player)?.Promise.Place == PlusPlace.Rotation || PlusCharacter.Expects(player) != PlusPlace.Starter
                || Talent(club, player) is not { } talent) return null;
            var title = T($"Rotation, so that {talent.Nick} starts");
            if (!IsAsked(player)) return ToAsk(player, title);
            if (Judging(player.Id)) return new(T("The agreed terms come first."), ButtonColor.Red);
            var question = PlusContracts.For(player)?.Promise.Place == PlusPlace.Starter
                ? T($"{player.Nick} keeps the same wage. If {talent.Nick} leaves, the promised starting place is back.")
                : T($"{player.Nick} keeps the same wage, for as long as {talent.Nick} stays.");
            if (Voice(player) > 0)
                return new(T($"Same wage, while {talent.Nick} stays."), ButtonColor.Green, T("Agree"), () => NativeUi.Ask(T($"Rotation, so that {talent.Nick} starts?"),
                    question, () => AgreeStep(player, talent.Id)), title);
            if (Trait(player.Id, PersonTrait.Aim) > 0) return new(T("Only with a starting place."), ButtonColor.Red, Title: title);
            return new(T("For 25% more wage."), ButtonColor.Yellow, T("Offer"), () =>
            {
                if (ContractWindow.WhyNot(player, alone: true) is { } reason) Messages.Show(reason);
                else PopupCreator.Instance.ShowOffer(player);
            }, title);
        }
    }
}
