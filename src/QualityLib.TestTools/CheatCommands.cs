using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Experiments;
using static QualityLib.TestTools.TestCommands;

namespace QualityLib.TestTools;

/// <summary>Puts the game in each situation the library can override, and counts what happens. Run them with a rule on and off to compare.</summary>
internal static class CheatCommands
{
    private static string Noted(DataTalkPromise promise)
    {
        if (promise.DataForCheck is not { } noted) return "nothing";
        var words = new List<string>();
        for (var i = 0; i < noted.Count; i++)
        {
            var word = noted[i]?.ToString();
            var person = string.IsNullOrEmpty(word) ? null : DataPlayers.Get(word)?.Nick ?? DataStaffs.Get(word)?.Name;
            words.Add(word == null ? "null" : $"\"{word}\"{(person == null ? "" : $" ({person})")}");
        }
        return string.Join(", ", words);
    }

    internal static void Register()
    {
        TestCommands.Register("matches", "matches main|academy <count>: plays that many best-of-threes against random teams and counts wins. Nothing is saved.", a =>
            Print($"{Team(a[0]).Name} won {Wins(Team(a[0]), int.Parse(a[1]))} of {a[1]}"));
        TestCommands.Register("bids", "bids <fee> <count> [loan|staff]: bids for that many people at other clubs and has the clubs answer at once.", a =>
            Print(Summary(Bids(int.Parse(a[0]), int.Parse(a[1]), a[^1] == "loan", a[^1] == "staff"))));
        TestCommands.Register("terms", "terms <wage> <months> <count> [staff]: offers that many people a contract and has them answer at once.", a =>
            Print(Summary(Terms(int.Parse(a[0]), int.Parse(a[1]), int.Parse(a[2]), a[^1] == "staff"))));
        TestCommands.Register("sell", "sell <price> <count> [loan]: a club bids for that many of your players, you ask this price, and the club answers at once.", a =>
        {
            var (asked, sold) = Sell(int.Parse(a[0]), int.Parse(a[1]), a[^1] == "loan");
            Print($"{sold} of {asked} clubs paid");
        });
        TestCommands.Register("bid", "bid <fee>: bids for one player at another club. The club answers in the days that follow.", a =>
        {
            _target = Players().First();
            ContractEngine.Instance.CreateTransferOffer(_target, TypeContract.FULLTIME, 0, int.Parse(a[0]), GlobalValues.CurrentDate.AddDays(9), false);
            Target();
        });
        TestCommands.Register("wage", "wage <wage> <months>: offers the player from the last bid a contract.", a =>
        {
            // The game's own window closes the accepted bid before it sends the contract.
            foreach (var bid in DataOffers.TransferOffers.Snapshot().Where(o => o.UserId == _target!.Id && o._isActiveNegolations)) ContractEngine.Instance.DeactivatedOffer(bid);
            ContractEngine.Instance.CreateContractOffer(_target, TypeContract.FULLTIME, int.Parse(a[1]), 1, int.Parse(a[0]), GlobalValues.CurrentDate.AddDays(5), 0, 0, 0, 0, false);
            Target();
        });
        TestCommands.Register("sign", "Presses the confirm button on the newest contract email.", _ =>
        {
            var email = DataEmails.Emails.Snapshot().Last(e => e.IsActive && e.Content?.TryCast<ContractOfferContent>() != null);
            email.Content.Actions.Confirm();
            Target();
        });
        TestCommands.Register("target", "Shows where the player from the last bid plays, and every offer for them.", _ => Target());
        TestCommands.Register("watch", "Starts watching the match whose window is open.", _ => Watch());
        TestCommands.Register("watchall", "watchall [speed]: starts watching the match whose window is open, makes every choice and plays all maps.", a => Watch().Concat(PlayThrough(a.Length > 0 ? float.Parse(a[0]) : 10f)));
        TestCommands.Register("page", "page <name>: opens one of the game's pages through the library, such as page squad.", a => { if (!GamePages.Open(a[0])) Fail("it can't be opened now"); return Paused(0.3f); });
        TestCommands.Register("live", "live [speed]: shows the score of the match being watched, and sets how fast it plays.", a =>
        {
            var match = Active<SimulationMod>().FirstOrDefault();
            if (match?.maps == null || match.manager == null) { Print(match == null ? "no match is being watched" : "the match has not started yet"); return; }
            if (a.Length > 0) match.manager.simulationSpeed = float.Parse(a[0]);
            Print($"speed {match.manager.simulationSpeed}, map {match.currentMapNo + 1} of {match.maps.Length}");
            foreach (var map in match.maps.Where(m => m?.playedRounds?.Count > 0))
            {
                var rounds = map.playedRounds.Snapshot().Where(r => r.roundResult != RoundData.RoundResult.NotPlayed).ToList();
                var won = rounds.GroupBy(r => SimulationMod.IsAttackWin(r.roundResult) ? r.attackTeam.name : r.defenceTeam.name);
                Print($"  {rounds.Count} rounds: {string.Join(", ", won.Select(g => $"{g.Key} {g.Count()}"))} ({string.Join(" ", rounds.Select(r => r.roundResult).Distinct())})");
            }
        });
        TestCommands.Register("nextmatch", "Shows today's match for the main team and the latest results.", _ =>
        {
            foreach (var m in GlobalValues.TodayMatches.Snapshot().Where(m => m.Team1Id == GlobalValues.TeamId || m.Team2Id == GlobalValues.TeamId)) Print($"today: {Score(m)}");
            foreach (var t in Invitations.Scheduled.Where(t => t.IsParticipant)) Print($"signed up for {t.Name}, starts {t.DateStart.ToString("dd MMM")}");
            if (GlobalValues.CurrentMatch is { } last) Print($"current: {Score(last)}");
        });
        TestCommands.Register("together", "Enters both teams in the next tournament, or shows how they are doing in the one they share.", _ =>
        {
            var team = Academy();
            var shared = Invitations.Scheduled.FirstOrDefault(t => t.IsParticipant && t.IsAcademyParticipant);
            if (shared == null)
            {
                shared = Invitations.Scheduled.Where(t => t.State == TournamentState.Upcoming).OrderBy(t => t.DateStart.Ticks).First();
                Trigger.Invitation(GlobalValues.DataTeam, shared);
                Trigger.Invitation(team, shared);
                CalendarController.Instance.CheckForEvents();
            }
            Print($"{shared.Name}, {shared.Tier}, {shared.DateStart:dd MMM} to {shared.DateEnd:dd MMM}, {shared.State}, {shared.Participants.Count} teams, main {shared.IsParticipant}, academy {shared.IsAcademyParticipant}");
            var (main, academy) = (GlobalValues.TeamId, team.Id);
            foreach (var id in shared.MatchIdList)
                if (MatchStorage.Get(id) is { } m && (m.Team1Id == main || m.Team2Id == main || m.Team1Id == academy || m.Team2Id == academy)) Print($"  {m.Type}: {Score(m)}{((m.Team1Id == main || m.Team2Id == main) && (m.Team1Id == academy || m.Team2Id == academy) ? " <- each other" : "")}");
        });
        TestCommands.Register("promises", "promises [clear] [text]: lists the promises you have made to staff and players and what the game noted for each, or forgets them. With text, only those about it.", a =>
        {
            foreach (var p in DataTalks.Promises.Snapshot())
            {
                if (a.LastOrDefault() is { } text && text != "clear" && !p.Subject.ToString().Contains(text)) continue;
                Print($"{p.Subject} to {p.Author?.Name ?? $"nobody ({p.AuthorId})"}, due {p.FinishDate.ToString("dd MMM")}, noted {Noted(p)}");
                if (a.FirstOrDefault() == "clear") DataTalks.RemovePromise(p);
            }
        });
        TestCommands.Register("deals", "Lists every open offer and agreed move that involves your club, and the newest emails.", _ =>
        {
            foreach (var (kind, offers) in new[] { ("bid", DataOffers.TransferOffers), ("terms", DataOffers.ContractOffers), ("agreed", DataOffers.ContractTransfers) })
                foreach (var o in offers.Snapshot().Where(o => o._isActiveNegolations && (DataTeam.IsOwnedByUser(o.TeamInput) || DataTeam.IsOwnedByUser(o.TeamOutput))))
                    Print($"{kind}: {o.User?.Name} from {DataTeams.Get(o.TeamOutput)?.Name} to {DataTeams.Get(o.TeamInput)?.Name}, {o.TypeContract}, fee {o.TransferPrice:N0}, moves {o.TransferDate.ToString("dd MMM")}, demand {o.PendingPlayerDemand}, retired {o.IsRetirementReservation}, "
                        + $"while playing {MarketBook.MayDealWhilePlaying(o.TeamOutput)}/{MarketBook.MayDealWhilePlaying(o.TeamInput)}, before event {MarketBook.MayCompleteBeforeBigEvent(o)}");
            foreach (var e in DataEmails.Emails.Snapshot().TakeLast(6)) Print($"email: {e.Subject}: {e.BodyBeforeContent?.Replace('\n', ' ')}");
        });
        TestCommands.Register("sponsors", "sponsors <count>: has that many of the most demanding sponsors turn the club down for its rating.", a => Print($"{AskSponsors(int.Parse(a[0]))} of {a[0]} signed"));
        TestCommands.Register("injuries", "Gives everyone at the club a certain chance of an injury.", _ => Print($"{Injuries()} injured or ill"));
        TestCommands.Register("sadden", "Lowers everyone's morale by one step.", _ => Print($"morale dropped for {Sadden()}"));
        TestCommands.Register("unrest", "Makes your players ambitious, underpaid, benched and disloyal, then counts who complains and who asks to leave.", _ =>
        {
            var (raises, bench, leave) = Unrest();
            Print($"{raises} want a raise, {bench} want to play, {leave} want to leave");
        });
        TestCommands.Register("condition", "condition [spoil]: shows the main team's form, morale, fitness and cohesion as the game works them out. With spoil, ruins them first.", a =>
        {
            var team = GlobalValues.DataTeam;
            var players = team.GetAllPlayers().Snapshot();
            if (a.FirstOrDefault() == "spoil") SpoilCondition();
            Print($"form {string.Join(" ", players.Select(p => p.Form))}, morale {string.Join(" ", players.Select(p => p.MentalStatus.CurrentStatus).Distinct())}, fitness {team.GetTeamPhysicalState():P0}, "
                + $"cohesion {Cohesion():P0}, points for form {MatchOddsCalculator.FormPoints(team):0.00}, for cohesion {MatchOddsCalculator.CohesionPoints(team):0.00}");
        });
        TestCommands.Register("training", "training [clear|fill|weakest]: lists training plans, after clearing or filling them. training <overview|players|maps> [player]: opens that tab of Quality's Training page. "
            + "training example: gives the club an ordinary team to look at there. Nothing is saved.", a =>
        {
            if (a.FirstOrDefault() is "overview" or "players" or "maps") return TrainingTabsTests.Show(a[0], string.Join(' ', a[1..]));
            if (a.FirstOrDefault() == "example") TrainingTabsTests.Example();
            if (a.FirstOrDefault() == "clear") DataTrainings.Trainings.Clear();
            if (a.FirstOrDefault() is "fill" or "weakest") Print($"changed {Training.Fill(a[0] == "weakest")} plans");
            foreach (var role in Training.Roles)
            {
                var trainer = DataStaffs.GetMyStaffByRole(role);
                if (trainer == null) { Print($"{role}: nobody employed"); continue; }
                foreach (var player in GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot())
                    Print($"{role}, {player.Nick}: {string.Join(", ", Training.PlanFor(player, trainer).Select(s => $"{s} {player.Attributes.GetValue(s):0.0}"))}");
            }
            return Enumerable.Empty<Wait>();
        });
        TestCommands.Register("scouted", "Counts other clubs' players the scout can't show in full.", _ =>
        {
            var (skills, missing) = Hidden();
            Print($"top skills hidden for {skills}, missing from the list {missing}, of 200");
        });
        TestCommands.Register("shop", "Puts the best basecamp and mouse in the cart and buys them.", _ =>
        {
            var (bill, paid, bought) = Shopping();
            Print($"bill {bill:N0}, paid {paid:N0}, {(bought ? "bought" : "not bought")}");
        });
    }

    private static string Summary(IEnumerable<Reply> replies) => string.Join(", ", replies.GroupBy(r => r).Select(g => $"{g.Count()} {g.Key}"));

    private static DataPlayer? _target;

    private static IEnumerable<Wait> Watch()
    {
        var window = Active<PopupStartDebugMatch>().FirstOrDefault();
        if (window == null) Fail("no match window is open");
        window!.StartSimulation();
        yield return Wait.Until(() => Active<SimulationMod>().Length > 0, "the match to open", 60f);
        yield return Wait.Pause(1f);
    }

    private static IEnumerable<Wait> PlayThrough(float speed)
    {
        SimulationMod? match;
        var told = 0;
        while ((match = Active<SimulationMod>().FirstOrDefault()) != null && !match.MatchEndScreenUp)
        {
            if (Active<MapBanScreenUi>().FirstOrDefault() is { } bans)
            {
                static bool Ready(UnityEngine.UI.Button button) => button != null && button.gameObject.activeInHierarchy && button.IsInteractable();
                if (Ready(bans.continueBtn)) bans.OnPlayBtn();
                else if (Ready(bans.selecTBtn)) bans.OnTBtn();
                else if (bans.mapBanBtns.FirstOrDefault(b => b.interactable && !b.picked) is { } map)
                {
                    bans.OnSelectMap(map.id);
                    bans.OnSelectBtn();
                }
            }
            match.isWatching = true; // As when watching other teams, nobody has to choose tactics.
            if (match.manager != null) match.manager.simulationSpeed = speed;
            var rounds = match.maps?.Sum(m => m?.playedRounds?.Count ?? 0) ?? 0;
            if (rounds >= told + 5)
            {
                told = rounds;
                var players = new System.Collections.Generic.List<PlayerStats>();
                if (MatchStatsRecorder._instance?._playerMapStats is { } records) foreach (var record in records) if (record.Value.RoundCount > 0) players.Add(PlayerStats.Of(record.Value));
                var sum = players.Aggregate(default(PlayerStats), (a, b) => a + b);
                if (sum.Rounds > 0)
                    Print(FormattableString.Invariant($"{told} rounds, {players.Count} players: kills {(double)sum.Kills / sum.Rounds:0.000}, deaths {(double)sum.Deaths / sum.Rounds:0.000}, assists {(double)sum.Assists / sum.Rounds:0.000}, damage {(double)sum.Damage / sum.Rounds:0.0}, kast {(double)sum.KastRounds / sum.Rounds:0.000}, opening {(double)sum.OpeningKills / sum.Rounds:0.000}, multi {(double)sum.MultiKillRounds / sum.Rounds:0.000}, clutches {(double)sum.ClutchesWon / sum.Rounds:0.000}"));
            }
            yield return Wait.Pause(0.4f);
        }
    }

    private static string Score(DataMatch m) => $"{m.Date.ToString("dd MMM")} {DataTeams.Get(m.Team1Id)?.Name} {m.Team1Score}-{m.Team2Score} {DataTeams.Get(m.Team2Id)?.Name}, {m.SeriesType}, over {m.IsMatchOver}";

    private static void Target()
    {
        if (_target == null) { Print("bid for someone first"); return; }
        Print($"{_target.Nick} (rating {_target.Rating:0.0}) plays for {DataTeams.Get(_target.TeamId)?.Name}");
        foreach (var (kind, offers) in new[] { ("bid", DataOffers.TransferOffers), ("terms", DataOffers.ContractOffers), ("signed", DataOffers.ContractTransfers) })
            foreach (var o in offers.Snapshot().Where(o => o.UserId == _target.Id)) Print($"  {kind}: fee {o.TransferPrice:N0}, wage {o.Salary:N0}, open {o._isActiveNegolations}, answer due {o.CheckDate.ToString("dd MMM")}, moves {o.TransferDate.ToString("dd MMM")}");
        foreach (var e in DataEmails.Emails.Snapshot().Where(e => e.Subject?.Contains(_target.Nick) == true)) Print($"  email: {e.BodyBeforeContent?.Replace('\n', ' ')}");
    }

    private static DataTeam Team(string name) => name == "academy" ? GlobalValues.DataTeam.GetAcademyTeam() : GlobalValues.DataTeam;
}
