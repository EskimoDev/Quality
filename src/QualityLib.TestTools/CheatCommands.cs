using System;
using System.Linq;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.TestCommands;

namespace QualityLib.TestTools;

/// <summary>Puts the game in each situation the library can override, and counts what happens. Run them with a rule on and off to compare.</summary>
internal static class CheatCommands
{
    internal static void Register()
    {
        TestCommands.Register("matches", "matches main|academy <count>: plays that many best-of-threes against random teams and counts wins. Nothing is saved.", a =>
        {
            var team = Team(a[0]);
            var count = int.Parse(a[1]);
            var wins = 0;
            foreach (var (rival, i) in Rivals().Take(count).Select((t, i) => (t, i)))
            {
                var first = i % 2 == 0; // Half as the first team and half as the second.
                var match = new DataMatch { Team1Id = first ? team.Id : rival.Id, Team2Id = first ? rival.Id : team.Id, SeriesType = SeriesType.Bo3, Date = GlobalValues.CurrentDate };
                var result = MatchesEngine.ResolveSeries(match);
                if (result.Team1Score > result.Team2Score == first) wins++;
            }
            Print($"{team.Name} won {wins} of {count}");
        });
        TestCommands.Register("bids", "bids <fee> <count> [loan|staff]: bids for that many people at other clubs and has the clubs answer at once.", a =>
        {
            var loan = a.LastOrDefault() == "loan";
            Offers(int.Parse(a[1]), "club", person =>
            {
                ContractEngine.Instance.CreateTransferOffer(person, loan ? TypeContract.LOAN : TypeContract.FULLTIME, loan ? 6 : 0, int.Parse(a[0]), GlobalValues.CurrentDate.AddDays(3), false);
                return Newest(DataOffers.TransferOffers);
            }, ContractEngine.Instance.CreateSigningTransferEmail, a.LastOrDefault() == "staff");
        });
        TestCommands.Register("terms", "terms <wage> <months> <count> [staff]: offers that many people a contract and has them answer at once.", a => Offers(int.Parse(a[2]), "person", person =>
        {
            ContractEngine.Instance.CreateContractOffer(person, TypeContract.FULLTIME, int.Parse(a[1]), 1, int.Parse(a[0]), GlobalValues.CurrentDate.AddDays(3), 0, 0, 0, 0, false);
            return Newest(DataOffers.ContractOffers);
        }, ContractEngine.Instance.CreateSigningContractEmail, a.LastOrDefault() == "staff"));
        TestCommands.Register("sell", "sell <price> <count> [loan]: a club bids for that many of your players, you ask this price, and the club answers at once.", a =>
        {
            var (type, months) = a.LastOrDefault() == "loan" ? (TypeContract.LOAN, 6) : (TypeContract.FULLTIME, 0);
            var answers = new System.Collections.Generic.List<string>();
            foreach (var (player, buyer) in GlobalValues.DataTeam.GetAllPlayers().Snapshot().Take(int.Parse(a[1])).Zip(Rivals()))
            {
                ContractEngine.Instance.CreateAIOfferToUserPlayer(buyer, player, 50_000, 12, type, months, GlobalValues.CurrentDate.AddDays(5), BuyerUrgency.Low, 1000);
                var bid = DataOffers.TransferOffers.Snapshot().LastOrDefault(o => o.UserId == player.Id);
                if (bid == null) { Print($"no bid could be made for {player.Nick}"); continue; }
                ContractEngine.Instance.SendUserCounterTransferOfferAsSeller(bid, int.Parse(a[0]), GlobalValues.CurrentDate.AddDays(5), type, months);
                var ask = DataOffers.TransferOffers.Snapshot().Last(o => o.UserId == player.Id);
                OfferResponseEngine.CreateAIResponseToUserCounterEmail(ContractEngine.Instance, ask);
                if (answers.Count < 2) Print($"  {player.Nick} to {buyer.Name} (budget {buyer.TransferBudget:N0}): {DataEmails.Emails.Snapshot().LastOrDefault()?.BodyBeforeContent?.Replace('\n', ' ')}");
                answers.Add(DataOffers.ContractTransfers.Snapshot().Any(o => o.UserId == player.Id) ? $"sold for {ask.TransferPrice:N0}" : "not sold");
            }
            Print($"asked {int.Parse(a[0]):N0}: {string.Join(", ", answers.GroupBy(x => x).Select(g => $"{g.Count()} {g.Key}"))}");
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
        TestCommands.Register("watch", "Starts watching the match whose window is open.", _ => Active<PopupStartDebugMatch>()[0].StartSimulation());
        TestCommands.Register("page", "page <name>: opens one of the game's pages through the library, such as page squad.", a => Print(GamePages.Open(a[0]) ? "opened" : "can't be opened now"));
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
        TestCommands.Register("promises", "promises [clear]: lists the promises you have made to staff and players, or forgets them.", a =>
        {
            foreach (var p in DataTalks.Promises.Snapshot())
            {
                Print($"{p.Subject} to {p.Author?.Name ?? $"nobody ({p.AuthorId})"}, due {p.FinishDate.ToString("dd MMM")}, details {p.DataForCheck?.Count ?? -1}");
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
        TestCommands.Register("sponsors", "sponsors <count>: has that many of the most demanding sponsors turn the club down for its rating.", a =>
        {
            var sponsors = DataSponsors.List.Cast<Il2CppSystem.Collections.Generic.List<DataSponsor>>().Snapshot()
                .Where(s => s.Status == SponsorStatus.Available).OrderByDescending(s => (int)s.Tier).Take(int.Parse(a[0])).ToList();
            foreach (var sponsor in sponsors) SponsorsEventEngine.Instance.UnavailableSponsor(sponsor, ReasonForRefusal.minRating);
            Print($"{sponsors.Count(s => SponsorsEventEngine.Instance.IsMySponsor(s))} of {sponsors.Count} signed: {string.Join(", ", sponsors.Select(s => $"{s.Name} {s.Tier} {s.Status}"))}");
        });
        TestCommands.Register("injuries", "Gives everyone at the club a certain chance of an injury.", _ =>
        {
            var certain = new UserEventEngine.EventChance { MinDailyChance = 1, MaxDailyChance = 1, MaxPerYear = 1000 };
            var members = GlobalValues.DataTeam.GetAllMembers().Snapshot();
            Print($"{members.Count(m => UserEventEngine.TryStartUserClubSpell(m, certain, certain))} of {members.Count} injured or ill");
        });
        TestCommands.Register("sadden", "Lowers everyone's morale by one step.", _ =>
        {
            var members = GlobalValues.DataTeam.GetAllMembers().Snapshot().Where(m => m.MentalStatus != null).ToList();
            var before = members.Select(m => m.MentalStatus.CurrentStatus).ToList();
            foreach (var member in members) member.MentalStatus.ShiftStatus(-1, MentalChangeReason.MoraleRecovery);
            Print($"morale dropped for {members.Where((m, i) => m.MentalStatus.CurrentStatus != before[i]).Count()} of {members.Count}");
        });
        TestCommands.Register("unrest", "Makes your players ambitious, underpaid, benched and disloyal, then counts who complains and who asks to leave.", _ =>
        {
            var today = GlobalValues.CurrentDate;
            var team = GlobalValues.DataTeam;
            var players = team.GetAllPlayers().Snapshot().Where(p => p.Contract?.Wage != null).ToList();
            team.LastTeamWageDemandDate = default;
            Career.MaxPlayers(team);
            foreach (var player in players)
            {
                player.Contract.Wage.CurrentValue = 1;
                player.Contract.StartDate = today.AddMonths(-12);
                player.Contract.EndDate = today.AddMonths(6);
                player.BenchRestlessnessWeeks = player.Age < 22 ? 3 : 4; // The game complains in exactly these weeks.
                player.WageDemandPending = false;
                player.WageDemandCooldownStart = default;
            }
            int raises = 0, bench = 0;
            Il2CppSystem.Func<float> always = (Func<float>)(() => 0f);
            TransferTriggerEngine.CheckWageDemands(today, team, (Action<DataPlayer, int, int>)((_, _, _) => raises++));
            TransferTriggerEngine.CheckBenchSitting(today, team, (Action<DataPlayer>)(_ => bench++), (Action<DataPlayer>)(_ => bench++));
            foreach (var player in players) player.Attributes.SetValue(AttributeType.Loyalty, 1, false, false);
            var leave = players.Count(p => TransferTriggerEngine.CheckTransferRequest(p, today, always) != TransferRequestReason.None);
            Print($"of {players.Count} players: {raises} want a raise, {bench} want to play, {leave} want to leave");
        });
        TestCommands.Register("condition", "condition [spoil]: shows the main team's form, morale, fitness and cohesion as the game works them out. With spoil, ruins them first.", a =>
        {
            var team = GlobalValues.DataTeam;
            var players = team.GetAllPlayers().Snapshot();
            if (a.FirstOrDefault() == "spoil")
                foreach (var player in players)
                {
                    player.Form = 20;
                    player.MentalStatus._currentStatus = MentalStatusType.Burnout;
                    player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Vacation;
                    player.Country = new[] { "Japan", "Brazil", "Finland", "Turkey", "Mongolia" }[players.IndexOf(player) % 5];
                    player.JoinDate = GlobalValues.CurrentDate; // People understand each other better the longer they are together.
                }
            Print($"form {string.Join(" ", players.Select(p => p.Form))}, morale {string.Join(" ", players.Select(p => p.MentalStatus.CurrentStatus).Distinct())}, fitness {team.GetTeamPhysicalState():P0}, "
                + $"cohesion {LanguageCohesion.Calculate(team.GetMainSquadPlayers().Cast<Il2CppSystem.Collections.Generic.IEnumerable<DataPlayer>>()):P0}, points for form {MatchOddsCalculator.FormPoints(team):0.00}, for cohesion {MatchOddsCalculator.CohesionPoints(team):0.00}");
        });
        TestCommands.Register("training", "training [clear|fill|weakest]: lists training plans, after clearing or filling them.", a =>
        {
            if (a.FirstOrDefault() == "clear") DataTrainings.Trainings.Clear();
            if (a.FirstOrDefault() is "fill" or "weakest") Print($"changed {Training.Fill(a[0] == "weakest")} plans");
            foreach (var role in Training.Roles)
            {
                var trainer = DataStaffs.GetMyStaffByRole(role);
                if (trainer == null) { Print($"{role}: nobody employed"); continue; }
                foreach (var player in GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot())
                    Print($"{role}, {player.Nick}: {string.Join(", ", Training.PlanFor(player, trainer).Select(s => $"{s} {player.Attributes.GetValue(s):0.0}"))}");
            }
        });
        TestCommands.Register("scouted", "Counts other clubs' players the scout can't show in full.", _ =>
        {
            var players = Players().Take(200).ToList();
            Print($"top skills hidden for {players.Count(p => ScoutAttributeGate.For(p).IsHidden(19.9f))}, missing from the list {players.Count(p => ScoutingVisibility.IsHiddenFromScout(p, GlobalValues.TeamId, 0, ""))}, of {players.Count}");
        });
        TestCommands.Register("shop", "Puts the best basecamp and mouse in the cart and buys them.", _ =>
        {
            foreach (var type in new[] { TypeShopItem.BOOTCAMP, TypeShopItem.MOUSE }) DataShopItems.AddToCart(DataShopItems.GetBestOf(type));
            var before = DataFinances.Get(BudgetType.OPERATIONAL);
            Print($"cart {DataShopItems.GetCartTotal():N0}, can afford {DataShopItems.CanAffordCart()}, basecamp {DataShopItems.GetOwnedDefault(TypeShopItem.BOOTCAMP)?.Model}");
            if (DataShopItems.CanAffordCart()) ShopEngine.Instance.BuyBucket();
            Print($"operating budget changed by {DataFinances.Get(BudgetType.OPERATIONAL) - before:N0}, basecamp {DataShopItems.GetInstalledSellableBootcamp()?.Model}");
            Print($"now owned: {string.Join(", ", DataShopItems.Owned.Snapshot().Select(i => i.Model))}");
            DataShopItems.ClearCart();
        });
    }

    private static DataPlayer? _target;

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

    private static System.Collections.Generic.IEnumerable<DataPlayer> Players() => DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
        .Where(p => !string.IsNullOrEmpty(p.TeamId) && p.TeamId != GlobalValues.TeamId && p.TeamId != GlobalValues.DataTeam.GetAcademyTeam()?.Id)
        .OrderBy(_ => Random.Shared.Next());

    private static System.Collections.Generic.IEnumerable<DataUser> Staff() => DataStaffs.List.Cast<Il2CppSystem.Collections.Generic.List<DataStaff>>().Snapshot()
        .Where(p => !string.IsNullOrEmpty(p.TeamId) && p.TeamId != GlobalValues.TeamId).OrderBy(_ => Random.Shared.Next());

    private static System.Collections.Generic.IEnumerable<DataTeam> Rivals() => Players().Select(p => p.TeamId).Distinct().Select(id => DataTeams.Get(id)).Where(t => t?.MainSquad?.Count >= 5);

    private static ContractOffer? Newest(Il2CppSystem.Collections.Generic.List<ContractOffer> offers) => offers.Snapshot().LastOrDefault();

    private static void Offers(int count, string who, Func<DataUser, ContractOffer?> make, Action<ContractOffer> answer, bool staff = false)
    {
        var answers = new System.Collections.Generic.List<string>();
        foreach (var person in (staff ? Staff() : Players().Cast<DataUser>()).Take(count).ToList())
        {
            var offer = make(person);
            if (offer?.UserId != person.Id) { Print($"no offer could be made for {person.Name}"); continue; }
            answer(offer);
            // A refusal closes the offer, and haggling names a price. The score is no use here, because the library raises it.
            answers.Add(!offer._isActiveNegolations ? "no" : offer.CounterOffer > 0 ? "haggling" : "yes");
            if (answers.Count <= 3) Print($"  {person.Name} (rating {person.Rating:0.0}): {answers[^1]}: {DataEmails.Emails.Snapshot().LastOrDefault()?.BodyBeforeContent?.Replace('\n', ' ')}");
        }
        Print($"{who} answers: {string.Join(", ", answers.GroupBy(a => a).Select(g => $"{g.Count()} {g.Key}"))}");
    }
}
