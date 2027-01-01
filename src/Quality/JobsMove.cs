using System;
using System.Linq;
using HarmonyLib;
using QualityLib;

namespace Quality;

internal static partial class Jobs
{
    private static void AttachHooks(Harmony harmony)
    {
        void Guard(Type type, string method, string handler)
        {
            try { harmony.Patch(AccessTools.Method(type, method), prefix: new HarmonyMethod(typeof(Jobs), handler) { priority = Priority.First }); }
            catch (Exception e) { Plugin.Logger.LogError($"Could not watch {type.Name}.{method} for a change of club. {e}"); }
        }

        Guard(typeof(BankruptcyEventEngine), nameof(BankruptcyEventEngine.EndCareer), nameof(Bankruptcy));
        Guard(typeof(InactivityEventEngine), nameof(InactivityEventEngine.EndCareer), nameof(Inactivity));
        Guard(typeof(TransferOfferPopup), nameof(TransferOfferPopup.CreateOffer), nameof(Transfer));
        Guard(typeof(ContractOfferPopup), nameof(ContractOfferPopup.CreateOffer), nameof(Contract));
        Guard(typeof(ContractEngine), nameof(ContractEngine.CreateTransferOffer), nameof(Bid));
        Guard(typeof(ContractEngine), nameof(ContractEngine.SendAgainTransferOffer), nameof(Bid));
        Guard(typeof(ContractEngine), nameof(ContractEngine.CreateContractOffer), nameof(Terms));
        Guard(typeof(ContractEngine), nameof(ContractEngine.AddToTransfer), nameof(Agree));
        Offers.ClosedToBids += _ => Book is { Next.Length: > 0 };
        RosterBuyouts.WhyNot += (team, _) => Reason(team.Id);
        RosterBuyouts.Confirming += offer => Reason(offer.SellerTeamId);
        try { Frames.Attach(harmony, typeof(Jobs), nameof(Idle)); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not watch for an idle day to change clubs. {e}"); }
    }

    // EndCareer can run on the day thread. Leave the last warning in force in case Quality goes away.
    private static bool Bankruptcy(BankruptcyEventEngine __instance) => End("bankruptcy", () => __instance._stage = 2);
    private static bool Inactivity(InactivityEventEngine __instance) => End("inactivity", () => __instance._stage = 1);
    private static bool End(string reason, Action? keepWarning = null)
    {
        try
        {
            if (Book is not { } book || GlobalValues.ManagerUndismissable || book.Club != GlobalValues.TeamId) return true;
            keepWarning?.Invoke();
            if (book.Next == "" && book.Dismissal == "") book.Dismissal = reason;
            return false;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not offer another job after {reason}. {e}"); return true; }
    }

    internal static void Sack()
    {
        if (Book is { Next: "" } book && !End("results")) Choice(book);
    }

    internal static void Resign()
    {
        if (Book is not { Next: "", Dismissal: "" } book) return;
        Choice(book, resign: true);
        JobsPage.Open();
    }

    private static void Choice(JobBook book, bool resign = false)
    {
        if (book.Choices.Count != 0) return;
        var jobs = WithinReach(Candidates(book)).ToList();
        if (jobs.Count == 0)
        {
            Messages.Show(T("No club is available to take you."));
            book.Dismissal = "";
            return;
        }
        if (resign) book.Dismissal = "resigned";
        else Change(book, -10);
        book.Next = "";
        book.Applications.Clear();
        book.Choices = book.Offers.Select(o => o.Club).Concat(jobs.Select(j => j.Club.Id)).Distinct().ToList();
        book.Offers.Clear();
        book.Question = (++book.Serial).ToString();
        JobsPage.Reset();
        JobsMail.Ask(book);
    }

    internal static void Choose(string key, string id)
    {
        if (Book is not { } book || key != book.Question || !book.Choices.Contains(id) || DataTeams.Get(id) is not { IsDisbanded: false } team) return;
        Schedule(book, team, Target(Place(team)), Today);
        TryStart(book);
    }

    internal static JobOffer? Find(string key) => Book?.Offers.FirstOrDefault(o => o.Key == key && Today <= o.Deadline);
    internal static void Answer(string key, bool accept)
    {
        if (Book is not { Next: "", Dismissal: "" } book || Find(key) is not { } offer) return;
        if (!accept) { book.Offers.Remove(offer); book.Open.Remove(offer.Club); EmailCards.Refresh(); JobsPage.Refresh(); return; }
        if (DataTeams.Get(offer.Club) is { IsDisbanded: false } team) Schedule(book, team, offer.Goal, Today.AddDays(7));
    }

    private static void Schedule(JobBook book, DataTeam club, int goal, DateTime due)
    {
        book.Next = club.Id;
        _checked = default;
        book.GoalOnArrival = goal;
        book.Due = due;
        book.Leaving = book.Dismissal;
        book.Question = book.Dismissal = "";
        book.Choices.Clear();
        book.Applications.Clear();
        book.Offers.Clear();
        JobsPage.Refresh();
        EmailCards.Refresh();
        Emails.Send(T($"Joining {club.Name}"), T($"You start on the first quiet day from {due:d MMMM yyyy}. Until then you cannot make transfers."));
    }

    private static void Leaving(DayAdvancing day)
    {
        if (Book is not { } book) return;
        if (book.Dismissal != "")
        {
            Choice(book);
            if (book.Choices.Count == 0) return;
            day.Stop();
            JobsPage.Open();
            Messages.Show(T("Choose your next club on Jobs before you continue."));
        }
        else if (book.Next != "" && Today >= book.Due && DataTeams.Get(book.Next) is { } team && ClubMove.HasQuietSchedule(team))
        {
            day.Stop();
            _checked = default; // Continue is still in progress. Retry when the calendar is idle.
        }
    }

    // After the day engine, a skip or the saving screen may still be on top. Check the fixtures only once per idle day.
    private static DateTime _checked;
    private static void Idle()
    {
        try
        {
            if (Book is not { } book || book.Next == "" && book.Dismissal == "" || !Frames.InCareer || Skips.IsSkipping
                || CalendarController.Instance is not { IsDayInProgress: false }) return;
            if (book.Dismissal != "") Choice(book);
            else if (_checked != Today) TryStart(book);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check a change of club. {e}"); }
    }

    private static void TryStart(JobBook book)
    {
        void Withdraw(string? message)
        {
            book.Next = book.Leaving = "";
            JobsPage.Refresh();
            if (message != null) Emails.Send(T("Job withdrawn"), message);
        }

        if (Skips.IsSkipping || CalendarController.Instance is not { IsDayInProgress: false }) return;
        _checked = Today;
        if (Today < book.Due) return;
        if (DataTeams.Get(book.Next) is not { IsDisbanded: false } team)
        {
            Withdraw(T("The club is no longer playing. You can make transfers again."));
            return;
        }
        if (!ClubMove.IsQuietDay(team)) return;
        if (ClubMove.TryMove(team, out var reason))
            Messages.Show(T($"You are now the manager of {team.Name}. Your goal is {Goal(book.Goal)}."));
        else
        {
            Plugin.Logger.LogWarning($"Could not start the new job: {reason}");
            if (reason == "a day, match or tournament is in progress") return;
            if (reason == "could not back up the save")
            {
                Messages.Show(T("The backup failed. Check that you can save your career, then press Continue to try again."));
                return;
            }
            // QualityLib has already shown the backup to restore after an interruption.
            Withdraw(reason == "club change interrupted, restore the backup" ? null
                : T("The change of club failed. You can make transfers again. Check the log for details."));
        }
    }

    private static string? Reason(string? team)
    {
        if (Book is not { } book) return null;
        if (book.Next != "") return T("You have agreed to leave. You cannot make transfers before the move.");
        return book.Bans.TryGetValue(PlusContracts.ClubOf(team), out var until) && Today < until
            ? T($"You cannot bid for players from your former club until {until:d MMMM yyyy}.") : null;
    }

    private static bool Transfer(TransferOfferPopup __instance) => Allowed(null, false, transfer: __instance);
    private static bool Contract(ContractOfferPopup __instance) => Allowed(null, true, terms: __instance);
    private static bool Bid(DataUser player) => Allowed(player, false);
    private static bool Terms(DataUser player) => Allowed(player, true);

    private static bool Allowed(DataUser? person, bool contract, TransferOfferPopup? transfer = null, ContractOfferPopup? terms = null)
    {
        try
        {
            if (Book == null) return true;
            person ??= transfer?._user ?? terms?._user;
            if (person == null || contract && DataTeam.IsOwnedByUser(person.TeamId ?? "")) return true;
            if (Reason(person.TeamId) is not { } why) return true;
            if (transfer != null || terms != null) Messages.Show(why);
            return false;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check a bid before changing clubs. {e}"); return true; }
    }

    // The two email replies and automatic agreements also go through AddToTransfer.
    private static bool Agree(ContractOffer offer)
    {
        try
        {
            if (Book == null || offer == null) return true;
            var buying = DataTeam.IsOwnedByUser(offer.TeamInput ?? "");
            var selling = DataTeam.IsOwnedByUser(offer.TeamOutput ?? "");
            if (buying == selling || Reason(buying ? offer.TeamOutput : null) is not { } why) return true;
            if (!CalendarController.IsDayBeingComputed) Messages.Show(why);
            return false;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check an agreed transfer. {e}"); return true; }
    }
}
