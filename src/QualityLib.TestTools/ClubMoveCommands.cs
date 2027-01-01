#nullable disable
using System;
using System.Collections.Generic;
using UnityEngine;
using static QualityLib.TestTools.TestCommands;

namespace QualityLib.TestTools;

internal static class ClubMoveCommands
{
    private static readonly List<string> _left = new();

    internal static void Register()
    {
        TestCommands.Register("clubs", "clubs [n]: the first n clubs by ERS place, skipping academies, disbanded clubs and yours. 40 if n is left out.", Clubs);
        TestCommands.Register("clubmove", "clubmove <name or id> [force]: moves your manager to that club. force skips only the tournament check.", Move);
        // Signs the main team up for everything and keeps count of what your club and the ones you left play.
        TestCommands.Register("clubwatch", "clubwatch: accepts every invitation for the main team from now on, and prints a line about your club and the ones you left on the first of each month.", _ =>
        {
            Invitations.Register("eskimodev.clubtrial", invite => !invite.ForAcademy && invite.CanRegister ? InviteReply.Accept : InviteReply.Leave);
            DayAdvance.After("eskimodev.clubtrial", Watched);
        });
        TestCommands.Register("clubbusiness", "Lists one of your players for sale and bids for a player of another club, to leave business open.", _ =>
        {
            var mine = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot()[0];
            Print($"listed {mine.Id}: {MarketBook.List(mine)}");
            foreach (var team in AllClubs())
            {
                if (team == null || team.IsAcademy || DataTeam.IsOwnedByUser(team) || team.GetMainSquadPlayers().Count < 5) continue;
                var target = team.GetMainSquadPlayers().Snapshot()[1];
                ContractEngine.Instance.CreateTransferOffer(target, TypeContract.FULLTIME, 0, 300_000, GlobalValues.CurrentDate.AddDays(9), false);
                Print($"bid for {target.Id} of {team.Name}");
                break;
            }
            ShowOffers(new HashSet<string> { GlobalValues.TeamId });
        });
        TestCommands.Register("clubcheck", "clubcheck [id...]: prints your club, clubs left this session, and world faults.", Check);
    }

    private static readonly Dictionary<string, int> _played = new();

    private static void Watched()
    {
        Invitations.Settle(); // "until" throws open invitations away before Continue would answer them.
        var clubs = new List<string>(_left) { GlobalValues.TeamId };
        foreach (var match in GlobalValues.TodayMatches.Snapshot())
            foreach (var id in clubs)
                if (match != null && (match.Team1Id == id || match.Team2Id == id)) _played[id] = _played.GetValueOrDefault(id) + 1;
        if (GlobalValues.CurrentDate.Day != 1) return;
        foreach (var id in clubs)
        {
            var team = DataTeams.Get(id);
            Print($"{GlobalValues.CurrentDate.ToString("MMM yyyy")} {(id == GlobalValues.TeamId ? "MINE" : "LEFT")} {team.Name}: place {AnalystEventEngine.WorldPlace(team)}, match days {_played.GetValueOrDefault(id)}, squad {string.Join(" ", team.FullSquad.Snapshot())}, main {CountOf(team.MainSquad)}, staff {CountOf(team.FullStaff)}, titles {team.TrophyCount}, wages {Wages(team)}, "
                + (id == GlobalValues.TeamId ? $"all my money {DataFinances.TotalBudget}" : $"transfer {team._transferBudget}, wage budget {team.WageBudget}"));
        }
    }

    private static void Clubs(string[] a)
    {
        var n = 40;
        if (a.Length > 0 && !int.TryParse(a[0], out n))
        {
            Fail("clubs wants a number");
            return;
        }
        if (DataTeams.List == null)
        {
            Fail("no clubs are loaded");
            return;
        }
        var mine = GlobalValues.TeamId;
        var rows = new List<(int place, DataTeam team)>();
        foreach (var team in AllClubs())
        {
            if (team == null || team.IsAcademy || team.IsDisbanded || team.Id == mine) continue;
            rows.Add((AnalystEventEngine.WorldPlace(team), team));
        }
        rows.Sort((x, y) =>
        {
            var place = x.place.CompareTo(y.place);
            return place != 0 ? place : string.Compare(x.team.Name, y.team.Name, StringComparison.Ordinal);
        });
        if (n > rows.Count) n = rows.Count;
        for (var i = 0; i < n; i++)
        {
            var team = rows[i].team;
            var academy = team.GetAcademyTeam();
            var ceo = DataStaffs.GetByRoleAndTeam(StaffRole.CEO, team.Id);
            Print($"{rows[i].place} {team.Name} {team.Id} {CountOf(team.MainSquad)}/{CountOf(team.FullSquad)} staff {CountOf(team.FullStaff)} transfer {team._transferBudget} operational {team.OperationalBudget} wage {team.WageBudget} marketing {team.MarketingBudget} tournament {(DataTournaments.IsTeamActiveInAnyTournament(team.Id) ? "yes" : "no")} academy {(academy == null ? "no" : academy.Name)} CEO {(ceo == null ? "none" : ceo.Id)}");
        }
    }

    private static void Move(string[] a)
    {
        var oldTeam = GlobalValues.DataTeam;
        if (oldTeam == null || DataTeams.List == null)
        {
            Fail("no club is loaded");
            return;
        }
        var force = a.Length >= 2 && a[^1].Equals("force", StringComparison.OrdinalIgnoreCase);
        var key = string.Join(" ", force ? a[..^1] : a);
        if (string.IsNullOrWhiteSpace(key))
        {
            Fail("name or id");
            return;
        }
        var found = Matches(key);
        if (found.Count != 1)
        {
            Fail(found.Count == 0 ? $"no club matches {key}" : $"more than one club is called {key}");
            return;
        }
        var newTeam = found[0];
        if (newTeam.IsAcademy)
        {
            Fail("that club is an academy");
            return;
        }
        if (newTeam.Id == oldTeam.Id || newTeam.Id == GlobalValues.TeamId)
        {
            Fail("that is already your club");
            return;
        }
        if (GlobalValues.CurrentMatch != null || GlobalValues.WatchingMatch || GlobalValues.SuspendedUserMatch != null)
        {
            Fail("a match is in progress");
            return;
        }
        if (PlaysToday(oldTeam.Id, newTeam.Id))
        {
            Fail("one of the clubs plays today");
            return;
        }
        var oldAcademy = oldTeam.GetAcademyTeam();
        var newAcademy = newTeam.GetAcademyTeam();
        if (!force)
        {
            foreach (var id in new[] { oldTeam.Id, oldAcademy?.Id, newTeam.Id, newAcademy?.Id })
                if (!string.IsNullOrEmpty(id) && DataTournaments.IsTeamActiveInAnyTournament(id))
                {
                    Fail($"{Name(id)} is in a tournament");
                    return;
                }
        }
        var manager = DataStaffs.GetMyStaffByRole(StaffRole.CEO);
        if (manager == null)
        {
            Fail("this club has no CEO");
            return;
        }
        if (oldTeam.FullStaff == null || newTeam.FullStaff == null || DataFinances.Club == null || DataFinances.Academy == null)
        {
            Fail("a staff list or a ledger is missing");
            return;
        }

        DataStaff displaced = null;
        var extras = new List<DataStaff>();
        var staffs = newTeam.GetAllStaffs();
        if (staffs != null)
            foreach (var staff in staffs.Snapshot())
            {
                if (!Ceo(staff) || staff.Id == manager.Id) continue;
                if (displaced == null) displaced = staff;
                else extras.Add(staff);
            }
        if (force) Print("tournament check skipped");

        Print("open business");
        var sides = new HashSet<string>();
        foreach (var id in new[] { oldTeam.Id, oldAcademy?.Id, newTeam.Id, newAcademy?.Id })
            if (!string.IsNullOrEmpty(id)) sides.Add(id);
        var dropped = DropOffers(DataOffers.ContractOffers, sides, "contract");
        dropped += DropOffers(DataOffers.TransferOffers, sides, "transfer");
        dropped += DropOffers(DataOffers.ContractTransfers, sides, "agreed");
        dropped += DropBuyouts(sides);
        dropped += DropPrices(sides, oldTeam, oldAcademy, newTeam, newAcademy);
        Print($"open business dropped {dropped}");

        Print("money stored on the old clubs");
        Store(oldTeam, DataFinances.Club);
        Store(oldAcademy, DataFinances.Academy);

        // RemoveUser deletes talk data when the club is still GlobalValues.TeamId. AddUser of a CEO removes the CEO already there.
        Print("manager");
        Print($"manager {manager.Id} leaves {oldTeam.Name}");
        oldTeam.RemoveUser(manager);
        if (displaced != null)
        {
            Print($"CEO {displaced.Id} leaves {newTeam.Name} for {oldTeam.Name}");
            newTeam.RemoveUser(displaced);
        }
        else Print($"{newTeam.Name} had no CEO");
        foreach (var extra in extras)
        {
            Print($"extra CEO {extra.Id} removed from {newTeam.Name}");
            newTeam.RemoveUser(extra);
        }
        GlobalValues.SetTeam(newTeam);
        newTeam.AddUser(manager);
        if (displaced != null) oldTeam.AddUser(displaced);
        Print($"manager {manager.Id} is CEO of {newTeam.Name}");

        Print("new ledger");
        Fill(DataFinances.Club, newTeam);
        Fill(DataFinances.Academy, newAcademy);
        Print($"club transfer {DataFinances.Club.TransferBudget} unallocated {DataFinances.Club.UnlocatedBudget} operational {DataFinances.Club.OperationalBudget} wage {DataFinances.Club.WageBudget} marketing {DataFinances.Club.MarketingBudget}");
        Print($"academy transfer {DataFinances.Academy.TransferBudget} unallocated {DataFinances.Academy.UnlocatedBudget} operational {DataFinances.Academy.OperationalBudget} wage {DataFinances.Academy.WageBudget} marketing {DataFinances.Academy.MarketingBudget}");
        DataFinances.OnChangeBudget?.Invoke();

        Print("career warnings");
        if (DataTrainings.Trainings == null) Print("trainings list is missing");
        else
        {
            var count = DataTrainings.Trainings.Count;
            DataTrainings.Trainings.Clear();
            Print($"trainings cleared {count}");
        }
        Print($"talks closed {DataTalks.CloseTalksNobodyCanAnswer()}");
        var today = new Il2CppSystem.DateTime(GlobalValues.CurrentDate.Ticks);
        var bankruptcy = BankruptcyEventEngine.Instance;
        if (bankruptcy == null) Print("bankruptcy engine is missing");
        else
        {
            bankruptcy._stage = 0;
            bankruptcy._lastWarningDate = today;
            bankruptcy._isCareerEnded = false;
            Print("bankruptcy stage 0, warning date today, career open");
        }
        var inactivity = InactivityEventEngine.Instance;
        if (inactivity == null) Print("inactivity engine is missing");
        else
        {
            inactivity._stage = 0;
            inactivity._lastCompetitiveMatchDate = today;
            inactivity._isCareerEnded = false;
            Print("inactivity stage 0, last match today, career open");
        }
        Print("analyst month left as it is");

        var bars = Resources.FindObjectsOfTypeAll<TopMenuLogoAndName>();
        if (bars == null || bars.Length == 0) Print("top bar left as it is");
        else
        {
            foreach (var bar in bars)
                if (bar != null) bar.Init();
            Print("top bar refreshed");
        }

        _left.Remove(newTeam.Id);
        if (!_left.Contains(oldTeam.Id)) _left.Add(oldTeam.Id);
        Print($"moved from {oldTeam.Name} {oldTeam.Id} to {newTeam.Name} {newTeam.Id}");
    }

    private static void Check(string[] a)
    {
        var team = GlobalValues.DataTeam;
        if (team == null)
        {
            Fail("no club is loaded");
            return;
        }
        var academy = team.GetAcademyTeam();
        Print($"{team.Name} {team.Id} {(team.Id == GlobalValues.TeamId ? "TeamId matches" : "WRONG TeamId " + GlobalValues.TeamId)}");
        var ceo = DataStaffs.GetMyStaffByRole(StaffRole.CEO);
        Print(ceo == null ? "CEO none WRONG" : $"CEO {ceo.Id} {ceo.TeamId}{(ceo.TeamId == team.Id ? "" : " WRONG")}");
        People("squad", team.FullSquad, team.Id, false);
        People("main five", team.MainSquad, team.Id, false);
        People("staff", team.FullStaff, team.Id, true);
        var club = DataFinances.Club;
        var academyLedger = DataFinances.Academy;
        Print(club == null ? "ledger missing" : $"ledger transfer {club.TransferBudget} unallocated {club.UnlocatedBudget} operational {club.OperationalBudget} wage {club.WageBudget} marketing {club.MarketingBudget} transactions {(club.Transactions == null ? 0 : club.Transactions.Count)}");
        Print($"team fields transfer {team._transferBudget} operational {team.OperationalBudget} wage {team.WageBudget} marketing {team.MarketingBudget}");
        Print(academyLedger == null ? "academy ledger missing" : $"academy ledger transfer {academyLedger.TransferBudget} unallocated {academyLedger.UnlocatedBudget} operational {academyLedger.OperationalBudget} wage {academyLedger.WageBudget} marketing {academyLedger.MarketingBudget} transactions {(academyLedger.Transactions == null ? 0 : academyLedger.Transactions.Count)}");
        Print(academy == null ? "no academy" : $"academy {academy.Name} {academy.Id} fields transfer {academy._transferBudget} operational {academy.OperationalBudget} wage {academy.WageBudget} marketing {academy.MarketingBudget} tournament {(DataTournaments.IsTeamActiveInAnyTournament(academy.Id) ? "yes" : "no")}");
        Print($"wages {Wages(team)} sponsors {SponsorCount(team)} place {AnalystEventEngine.WorldPlace(team)}");
        var sides = new HashSet<string> { team.Id };
        if (!string.IsNullOrEmpty(academy?.Id)) sides.Add(academy.Id);
        ShowOffers(sides);
        var ours = new HashSet<string>();
        if (team.FullSquad != null)
            foreach (var id in team.FullSquad.Snapshot())
                if (id != null) ours.Add(id);
        var trainings = DataTrainings.Trainings;
        if (trainings != null)
            foreach (var training in trainings.Snapshot())
            {
                if (training == null) continue;
                var ok = training.PlayerId != null && ours.Contains(training.PlayerId);
                Print($"training {training.PlayerId} staff {training.StaffId}{(ok ? "" : " WRONG")}");
            }
        Print($"current match {(GlobalValues.CurrentMatch == null ? "none" : "set")} watching {GlobalValues.WatchingMatch} suspended {(GlobalValues.SuspendedUserMatch == null ? "none" : "set")}");
        var today = GlobalValues.TodayMatches;
        Print($"today {(today == null ? 0 : today.Count)}");
        if (today != null)
            foreach (var match in today.Snapshot())
                if (match != null) Print($"match {match.Team1Id} vs {match.Team2Id}");

        var show = new List<string>();
        foreach (var id in _left)
            if (!string.IsNullOrEmpty(id) && id != team.Id && !show.Contains(id)) show.Add(id);
        foreach (var id in a)
            if (!string.IsNullOrEmpty(id) && id != team.Id && !show.Contains(id)) show.Add(id);
        foreach (var id in show)
        {
            var other = DataTeams.Get(id);
            if (other == null) Print($"missing club {id}");
            else Short(other);
        }

        var memberOf = new Dictionary<string, HashSet<string>>();
        var byClub = new Dictionary<string, HashSet<string>>();
        var severalCeos = new List<string>();
        if (DataTeams.List != null)
            foreach (var clubTeam in AllClubs())
            {
                if (clubTeam == null || string.IsNullOrEmpty(clubTeam.Id)) continue;
                if (!byClub.ContainsKey(clubTeam.Id)) byClub[clubTeam.Id] = new HashSet<string>();
                Note(clubTeam.FullSquad, clubTeam.Id);
                Note(clubTeam.FullStaff, clubTeam.Id);
                var ids = new List<string>();
                var clubStaff = clubTeam.GetAllStaffs();
                if (clubStaff != null)
                    foreach (var staff in clubStaff.Snapshot())
                        if (Ceo(staff)) ids.Add(staff.Id);
                if (ids.Count > 1) severalCeos.Add($"{clubTeam.Name} {clubTeam.Id} {string.Join(" ", ids)}");
            }
        var duplicates = new List<string>();
        foreach (var pair in memberOf)
            if (pair.Value.Count > 1) duplicates.Add($"{pair.Key} {string.Join(" ", pair.Value)}");
        var homeless = new List<string>();
        var seen = new HashSet<string>();
        if (DataPlayers.List != null)
            foreach (var user in DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()) Homeless(user?.Id, user?.TeamId);
        if (DataStaffs.List != null)
            foreach (var user in DataStaffs.List.Cast<Il2CppSystem.Collections.Generic.List<DataStaff>>().Snapshot()) Homeless(user?.Id, user?.TeamId);
        Faults("two clubs", duplicates);
        Faults("team id without a place", homeless);
        Faults("several CEOs", severalCeos);

        void Note(Il2CppSystem.Collections.Generic.List<string> list, string clubId)
        {
            if (list == null) return;
            foreach (var id in list.Snapshot())
            {
                if (string.IsNullOrEmpty(id)) continue;
                if (!memberOf.TryGetValue(id, out var clubs)) memberOf[id] = clubs = new HashSet<string>();
                clubs.Add(clubId);
                byClub[clubId].Add(id);
            }
        }

        void Homeless(string id, string teamId)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(teamId) || !seen.Add(id)) return;
            if (!byClub.TryGetValue(teamId, out var have) || !have.Contains(id)) homeless.Add($"{id} TeamId {teamId}");
        }
    }

    private static void People(string label, Il2CppSystem.Collections.Generic.List<string> ids, string clubId, bool staff)
    {
        Print($"{label} {CountOf(ids)}");
        if (ids == null) return;
        foreach (var id in ids.Snapshot())
        {
            if (string.IsNullOrEmpty(id))
            {
                Print("  blank id WRONG");
                continue;
            }
            var teamId = staff ? DataStaffs.Get(id)?.TeamId : DataPlayers.Get(id)?.TeamId;
            Print($"  {id} {teamId ?? "missing"}{(teamId == clubId ? "" : " WRONG")}");
        }
    }

    private static void Short(DataTeam team)
    {
        var academy = team.GetAcademyTeam();
        var ceo = DataStaffs.GetByRoleAndTeam(StaffRole.CEO, team.Id);
        Print($"{team.Name} {team.Id} squad {CountOf(team.FullSquad)} main {CountOf(team.MainSquad)} staff {CountOf(team.FullStaff)} CEO {(ceo == null ? "none" : ceo.Id)} transfer {team._transferBudget} operational {team.OperationalBudget} wage {team.WageBudget} marketing {team.MarketingBudget} tournament {(DataTournaments.IsTeamActiveInAnyTournament(team.Id) ? "yes" : "no")}{(academy == null ? "" : $" academy {academy.Name} tournament {(DataTournaments.IsTeamActiveInAnyTournament(academy.Id) ? "yes" : "no")}")}");
    }

    private static void ShowOffers(HashSet<string> sides)
    {
        Show(DataOffers.ContractOffers, "contract");
        Show(DataOffers.TransferOffers, "transfer");
        Show(DataOffers.ContractTransfers, "agreed");

        void Show(Il2CppSystem.Collections.Generic.List<ContractOffer> rows, string label)
        {
            if (rows == null) return;
            foreach (var offer in rows.Snapshot())
                if (offer != null && (Hit(offer.TeamInput) || Hit(offer.TeamOutput)))
                    Print($"offer {label} {offer.UserId} from {Name(offer.TeamInput)} to {Name(offer.TeamOutput)} {offer.TransferDate}");
            bool Hit(string id) => id != null && sides.Contains(id);
        }
    }

    private static int DropOffers(Il2CppSystem.Collections.Generic.List<ContractOffer> rows, HashSet<string> sides, string label)
    {
        if (rows == null) return 0;
        var count = 0;
        foreach (var offer in rows.Snapshot())
        {
            if (offer == null || (offer.TeamInput == null || !sides.Contains(offer.TeamInput)) && (offer.TeamOutput == null || !sides.Contains(offer.TeamOutput))) continue;
            rows.Remove(offer);
            count++;
            Print($"offer {label} {offer.UserId} from {Name(offer.TeamInput)} to {Name(offer.TeamOutput)} {offer.TransferDate}");
        }
        return count;
    }

    private static int DropBuyouts(HashSet<string> sides)
    {
        var rows = DataOffers.RosterBuyouts;
        if (rows == null) return 0;
        var count = 0;
        foreach (var offer in rows.Snapshot())
        {
            if (offer == null || offer.SellerTeamId == null || !sides.Contains(offer.SellerTeamId)) continue;
            rows.Remove(offer);
            count++;
            Print($"buyout {offer.Id} seller {Name(offer.SellerTeamId)} price {offer.Price} reply {offer.ReplyDate}");
        }
        return count;
    }

    private static int DropPrices(HashSet<string> sides, params DataTeam[] teams)
    {
        var people = new HashSet<string>();
        foreach (var team in teams)
        {
            if (team == null) continue;
            Take(team.FullSquad);
            Take(team.FullStaff);
        }
        var list = DataOffers.Pricelist;
        if (list != null)
            foreach (var user in list.Snapshot())
                if (user != null && user.Id != null && user.TeamId != null && sides.Contains(user.TeamId)) people.Add(user.Id);
        var count = 0;
        if (list != null)
            foreach (var user in list.Snapshot())
            {
                if (user == null || user.Id == null || !people.Contains(user.Id)) continue;
                list.Remove(user);
                count++;
                Print($"pricelist {user.Id}");
            }
        foreach (var id in people) ForgetPrice(id);
        return count;

        void Take(Il2CppSystem.Collections.Generic.List<string> ids)
        {
            if (ids == null) return;
            foreach (var id in ids.Snapshot())
                if (id != null) people.Add(id);
        }
    }

    private static void ForgetPrice(string id)
    {
        if (DataOffers.PricelistAddedDates != null) DataOffers.PricelistAddedDates.Remove(id);
        if (DataOffers.PricelistGuaranteeDelivered != null) DataOffers.PricelistGuaranteeDelivered.Remove(id);
        if (DataOffers.PricelistFrozenPrices != null) DataOffers.PricelistFrozenPrices.Remove(id);
        if (DataOffers.PricelistLastSuitorDate != null) DataOffers.PricelistLastSuitorDate.Remove(id);
        if (DataOffers.PricelistOriginalPrices != null) DataOffers.PricelistOriginalPrices.Remove(id);
        if (DataOffers.PricelistAskingPrices != null) DataOffers.PricelistAskingPrices.Remove(id);
        if (DataOffers.PricelistLoanListings != null) DataOffers.PricelistLoanListings.Remove(id);
        if (DataOffers.PricelistDesiredDates != null) DataOffers.PricelistDesiredDates.Remove(id);
        if (DataOffers.PricelistLoanDurations != null) DataOffers.PricelistLoanDurations.Remove(id);
    }

    private static void Store(DataTeam team, BudgetLedger ledger)
    {
        if (team == null)
        {
            Print("no academy team, ledger not stored");
            return;
        }
        team._transferBudget = ledger.TransferBudget + ledger.UnlocatedBudget;
        team.OperationalBudget = ledger.OperationalBudget;
        team.WageBudget = ledger.WageBudget;
        team.MarketingBudget = ledger.MarketingBudget;
        Print($"{team.Name} transfer {team._transferBudget} operational {team.OperationalBudget} wage {team.WageBudget} marketing {team.MarketingBudget}");
    }

    private static void Fill(BudgetLedger ledger, DataTeam team)
    {
        ledger.TransferBudget = team == null ? 0 : team._transferBudget;
        ledger.OperationalBudget = team == null ? 0 : team.OperationalBudget;
        ledger.WageBudget = team == null ? 0 : team.WageBudget;
        ledger.MarketingBudget = team == null ? 0 : team.MarketingBudget;
        ledger.UnlocatedBudget = 0;
        ledger.Transactions = new Il2CppSystem.Collections.Generic.List<DataTransaction>();
    }

    private static List<DataTeam> Matches(string key)
    {
        DataTeam byId = null;
        var byName = new List<DataTeam>();
        foreach (var team in AllClubs())
        {
            if (team == null) continue;
            if (team.Id == key) byId = team;
            else if (Same(team.Name, key) || Same(team.Nick, key)) byName.Add(team);
        }
        if (byId != null) return new List<DataTeam> { byId };
        return byName;
    }

    private static bool PlaysToday(string left, string right)
    {
        var matches = GlobalValues.TodayMatches;
        if (matches == null) return false;
        foreach (var match in matches.Snapshot())
            if (match != null && (match.Team1Id == left || match.Team1Id == right || match.Team2Id == left || match.Team2Id == right)) return true;
        return false;
    }

    private static long Wages(DataTeam team)
    {
        long wages = 0;
        var players = team.GetAllPlayers();
        if (players != null)
            foreach (var player in players.Snapshot())
                wages += player?.Contract?.Salary ?? 0;
        var staffs = team.GetAllStaffs();
        if (staffs != null)
            foreach (var staff in staffs.Snapshot())
                wages += staff?.Contract?.Salary ?? 0;
        return wages;
    }

    private static int SponsorCount(DataTeam team)
    {
        var sponsors = team.GetSponsors();
        return sponsors == null ? 0 : sponsors.Snapshot().Count;
    }

    private static void Faults(string title, List<string> rows)
    {
        Print($"{title} {rows.Count}{(rows.Count > 0 ? " WRONG" : "")}");
        if (rows.Count > 20) return;
        foreach (var row in rows) Print($"WRONG {row}");
    }

    private static List<DataTeam> AllClubs() => DataTeams.List.Cast<Il2CppSystem.Collections.Generic.List<DataTeam>>().Snapshot();

    private static int CountOf(Il2CppSystem.Collections.Generic.List<string> list) => list == null ? 0 : list.Count;

    private static bool Ceo(DataStaff staff) => staff != null && (staff.Role & StaffRole.CEO) == StaffRole.CEO;

    private static bool Same(string value, string key) => value != null && value.Equals(key, StringComparison.OrdinalIgnoreCase);

    private static string Name(string id) => string.IsNullOrEmpty(id) ? "-" : DataTeams.Get(id)?.Name ?? id;
}
