using System;
using System.Collections.Generic;
using System.Linq;

namespace QualityLib;

/// <summary>
/// The game writes about a player's contract or loan on the day that is exactly 6, 3 or 1 months before its end. Counted from 30 June, six months
/// are 30 December, so nothing ever comes for an end on the 31st. This sends only those letters, with the game's own texts.
/// </summary>
internal static class MissedNotices
{
    private const int TextVariants = 5, SquadLimit = 10; // Both are fixed numbers in the game's code.
    private static bool _warned;

    internal static bool Enabled { get; set; } = true; // The tests also look at what the game does without the fix.

    internal static void NewDay()
    {
        if (!Enabled || GlobalValues.DataTeam is not { } club) return;
        var today = Day(GlobalValues.CurrentDate);
        if (today.AddDays(1).Day != 1) return; // Only the last day of a month can stand for later days of a longer one.
        Try(() => Contracts(club, today));
        Try(() => Loans(club, today));
    }

    private static void Try(Action send)
    {
        try { send(); }
        catch (Exception e)
        {
            if (!_warned) Plugin.Logger.LogWarning($"Could not send a contract or loan notice that the game leaves out. {e.Message}");
            _warned = true;
        }
    }

    private static DateTime Day(Il2CppSystem.DateTime date) => new DateTime(date.Ticks).Date;

    /// <summary>True if this is the day for the notice, but the game's own sum doesn't arrive at the end date.</summary>
    private static bool IsLeftOut(DataPlayer player, TypeContract type, DateTime today, int months)
    {
        if (player.Contract is not { IsContract: true } contract || contract.TypeContract != type) return false;
        var end = Day(contract.EndDate);
        return end > today.AddMonths(months) && end.AddMonths(-months) == today && !DataOffers.ReturnIsUserInTransfers(player);
    }

    private static void Contracts(DataTeam club, DateTime today)
    {
        foreach (var team in new[] { club, club.GetAcademyTeam() })
        {
            if (team == null) continue;
            foreach (var months in UserEventEngine._expiryThresholds)
            {
                var players = team.GetAllPlayers().Snapshot().Where(p => IsLeftOut(p, TypeContract.FULLTIME, today, months)).ToList();
                if (players.Count == 0) continue;
                var variant = 1 + (today.DayOfYear + months) % TextVariants;
                var subject = Text(UserEventEngine.ContractExpirySubjectKey(variant), IsBossMale);
                MailPage.ContractReminder(Send(club, team.Id == club.Id ? subject : $"{subject} - {team.Name}", Text(UserEventEngine.ContractExpiryIntroKey(variant), IsBossMale),
                    players.Select(p => Line(p, today)), Text(UserEventEngine.ContractExpiryOutroKey(variant), IsBossMale)));
            }
        }
    }

    /// <summary>Players on loan here, and the club's own at other clubs.</summary>
    private static void Loans(DataTeam club, DateTime today)
    {
        var everyone = club.GetAllPlayersAndAcademy().Snapshot();
        var here = everyone.Select(p => p.Id).ToHashSet();
        everyone.AddRange(DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot().Where(p => !here.Contains(p.Id)
            && p.Contract is { IsContract: true, TypeContract: TypeContract.LOAN } loan && DataTeam.IsOwnedByUser(LoanEngine.ResolveLoanParentId(loan))));
        foreach (var months in UserEventEngine._loanReturnThresholds)
        {
            var players = everyone.Where(p => IsLeftOut(p, TypeContract.LOAN, today, months)).ToList();
            if (players.Count == 0) continue;
            // Like the game, which only warns about a full squad in the last of the three.
            Send(club, Text("LoanReturn_Subject", IsBossMale), Text("LoanReturn_Intro", players.Any(p => p.IsMale)),
                players.Select(p => Line(p, today) + (months == 1 ? NoSeat(p) : "")), Text("LoanReturn_Outro", IsBossMale));
        }
    }

    private static string Line(DataPlayer player, DateTime today)
    {
        var end = Day(player.Contract.EndDate);
        return $"- {LinkFormatter.FormatPlayerContract(player, LinkDisplayMode.Nick)} ({player.Name} {player.Surname}): {T($"{end:d MMMM yyyy}")} ({(end - today).Days} {CreatorDataEmails.Emails.DaysWord})";
    }

    /// <summary>The game's warning if more players come back by that day than there are seats now, or nothing.</summary>
    private static string NoSeat(DataPlayer player)
    {
        var parent = LoanEngine.ResolveLoanParentId(player.Contract);
        if (string.IsNullOrEmpty(parent) || DataTeams.Get(parent) is not { IsDisbanded: false } home) return "";
        // Holds only the club's own two teams.
        if (!UserEventEngine.OwnLoanHomecomingsBy(new(Day(player.Contract.EndDate).Ticks)).TryGetValue(parent, out var returns)) return "";
        if (returns.Count <= LoanEngine.FreeSeatsAtHome(home)) return "";
        var slots = new Il2CppSystem.Collections.Generic.Dictionary<string, string>();
        slots.Add("team", Emails.Link(home));
        slots.Add("limit", $"{SquadLimit}");
        return "\n" + EmailTexts.Fill(Text("LoanReturn_SquadFullWarning", player.IsMale), slots.Cast<Il2CppSystem.Collections.Generic.IReadOnlyDictionary<string, string>>());
    }

    private static DataStaff? Boss => DataStaffs.GetMyStaffByRole(StaffRole.CEO);
    private static bool IsBossMale => Boss?.IsMale ?? true;

    private static string Text(string key, bool isMale)
    {
        var text = EmailTexts.Get(key);
        // The game answers with the key itself if it has no such text.
        if (string.IsNullOrEmpty(text) || text == key) throw new InvalidOperationException($"The game has no text called {key}.");
        return GenderTextResolver.Resolve(text, isMale);
    }

    /// <summary>From the scout to the CEO, or from the club if there is none, as the game does it.</summary>
    private static DataEmail Send(DataTeam club, string subject, string intro, IEnumerable<string> lines, string outro)
    {
        var texts = CreatorDataEmails.Emails;
        var boss = Boss;
        var scout = DataStaffs.GetMyStaffByRole(StaffRole.Scout, true);
        var greeting = texts.GreetingLine(boss, boss == null ? null : LinkFormatter.Format(boss, LinkDisplayMode.FullName));
        var sender = scout == null ? texts.BoardOfDirectors
            : $"{LinkFormatter.Format(scout, LinkDisplayMode.FullName)}\n{GenderTextResolver.Resolve(texts.SignatureRole(scout.Role), scout.IsMale)}";
        return Emails.Send(subject, $"{greeting}\n\n{intro}\n\n{string.Join("\n", lines)}\n\n{outro}\n\n{sender}\n{Emails.Link(club)}",
            scout == null ? EmailAuthorFactory.Create(club) : EmailAuthorFactory.Create(scout));
    }
}
