#nullable disable
using System;
using System.Collections.Generic;
using HarmonyLib;
using static QualityLib.TestTools.TestCommands;

namespace QualityLib.TestTools;

internal static class RosterSaleCommands
{
    private static readonly List<string> _sold = new();
    private static readonly Dictionary<string, int> _wages = new();
    private static readonly Dictionary<string, long> _ends = new();
    private static readonly HashSet<string> _played = new();
    private static string _buyerClubId, _receivingId, _sellerId;
    private static int _price, _buyerBefore, _buyerAfter, _ledgerBefore, _ledgerAfter, _matchesSince, _retirements;
    private static long _saleTicks;
    private static int _academyMatches;
    private static bool _acceptAcademy, _invites;

    internal static void Register()
    {
        TestCommands.Register("rostersell", "rostersell main|academy <club or any>: sells the whole academy roster to that club's main team or academy.", Sell);
        TestCommands.Register("rosterfill", "rosterfill: signs five free agents aged 23 or less for the empty academy.", _ => Fill());
        TestCommands.Register("rostercheck", "rostercheck: the academy, the last sale, and world faults.", _ => Check());
        TestCommands.Register("rosterletter", "rosterletter main|academy: a fitting letter now, and opens it. Ignores the 180 days and the waits.", Letter);
        TestCommands.Register("rosteranswer", "rosteranswer yes|no: presses the open letter.", AnswerLetter);
        TestCommands.Register("rosterstate", "rosterstate: the stored letter, waits and finished sales.", _ => Print(Call("state")));
        TestCommands.Register("rosterpage", "rosterpage [keep N | ask [yes|half|no|chance]]: opens the page where you negotiate, keeps the Nth who would go, or sends the highest price. The buyer meets you halfway unless you say otherwise.", Page);
        TestCommands.Register("rosteroffer", "rosteroffer [show | main | academy]: offers the roster to other clubs, as the button does. Ignores the 180 days and the waits. With main or academy it prepares a club that fits first. With show it only opens the academy's Squad page with the button.", OfferRoster);
        new Harmony(Plugin.Id + ".rostersale").CreateClassProcessor(typeof(HeldPlaces)).Patch();
        RosterSaleTests.Register();
        DayAdvance.Before("eskimodev.rostersale", _ =>
        {
            if (_acceptAcademy) Invitations.Settle();
        });
        DayAdvance.After("eskimodev.rostersale", Watch);
    }

    private static void Sell(string[] a)
    {
        if (a.Length < 2)
        {
            Fail("rostersell main|academy <club or any>");
            return;
        }
        var toAcademy = a[0].Equals("academy", StringComparison.OrdinalIgnoreCase);
        if (!toAcademy && !a[0].Equals("main", StringComparison.OrdinalIgnoreCase))
        {
            Fail("main or academy");
            return;
        }
        var mine = GlobalValues.DataTeam;
        var academy = mine?.GetAcademyTeam();
        if (mine == null || academy == null)
        {
            Fail("no own academy");
            return;
        }
        if (DataTeams.List == null || ContractEngine.Instance == null || FinancesEventEngine.Instance == null || DataFinances.Academy == null)
        {
            Fail("clubs, contracts or the academy ledger are missing");
            return;
        }
        var players = Roster(academy);
        Print($"date {GlobalValues.CurrentDate.ToString("dd MMM yyyy")} academy {academy.Name} {academy.Id} players {players.Count} squad {Count(academy.FullSquad)} five {Join(academy.MainSquad)} ERS {academy.ERS} place {AnalystEventEngine.WorldPlace(academy)}");
        foreach (var player in players)
        {
            if (player.Contract == null)
            {
                Fail($"{player.Id} has no contract");
                return;
            }
            var deal = OpenDeal(player);
            if (deal != null)
            {
                Fail($"{player.Id} is {deal}");
                return;
            }
            var alone = new Il2CppSystem.Collections.Generic.List<DataPlayer>();
            alone.Add(player);
            Print($"  {player.Id} wage {player.Contract.Salary} value {RosterBuyout.CalculatePrice(alone.Cast<Il2CppSystem.Collections.Generic.IEnumerable<DataPlayer>>(), 1f)} end {player.Contract.EndDate.ToString("dd MMM yyyy")}");
        }
        if (players.Count < 3)
        {
            Fail($"academy has {players.Count} players");
            return;
        }
        if (!SellerTournaments(academy)) return;

        var priced = new Il2CppSystem.Collections.Generic.List<DataPlayer>();
        var values = new Il2CppSystem.Collections.Generic.List<int>();
        foreach (var player in players)
        {
            priced.Add(player);
            var alone = new Il2CppSystem.Collections.Generic.List<DataPlayer>();
            alone.Add(player);
            values.Add(RosterBuyout.CalculatePrice(alone.Cast<Il2CppSystem.Collections.Generic.IEnumerable<DataPlayer>>(), 1f));
        }
        var price = RosterBuyout.CalculatePrice(priced.Cast<Il2CppSystem.Collections.Generic.IEnumerable<DataPlayer>>(), 1f);
        if (price < 0)
        {
            Fail($"price {price}");
            return;
        }
        var shares = RosterBuyout.SplitPrice(price, values.Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<int>>());
        if (shares == null || shares.Length != players.Count)
        {
            Fail("the price did not split");
            return;
        }
        var shareSum = 0;
        foreach (var share in shares) shareSum += share;
        if (shareSum != price)
        {
            shares[shares.Length - 1] += price - shareSum;
            shareSum = price;
        }
        Print($"price {price} share sum {shareSum}");

        var key = string.Join(" ", a[1..]);
        DataTeam buyer;
        if (key.Equals("any", StringComparison.OrdinalIgnoreCase))
        {
            buyer = Pick(toAcademy, price, players.Count);
            if (buyer == null)
            {
                Fail("no club can take this roster");
                return;
            }
            Print($"buyer {buyer.Name} {buyer.Id}");
        }
        else
        {
            var found = Matches(key);
            if (found.Count != 1)
            {
                Fail(found.Count == 0 ? $"no club matches {key}" : $"more than one club is called {key}");
                return;
            }
            buyer = found[0];
            var problem = BuyerProblem(buyer, toAcademy, price, players.Count);
            if (problem != null)
            {
                Fail(problem);
                return;
            }
            Print($"buyer {buyer.Name} {buyer.Id}");
        }
        var receiving = toAcademy ? buyer.GetAcademyTeam() : buyer;
        Print($"receiving {receiving.Name} {receiving.Id} squad {Count(receiving.FullSquad)} five {Join(receiving.MainSquad)} transfer {buyer._transferBudget} ERS {receiving.ERS} place {AnalystEventEngine.WorldPlace(receiving)}");

        var ledger = DataFinances.LedgerOfUserSquad(academy) ?? DataFinances.Academy;
        Forget();
        foreach (var player in players)
        {
            _sold.Add(player.Id);
            _wages[player.Id] = player.Contract.Salary;
            _ends[player.Id] = player.Contract.EndDate.Ticks;
        }
        Hold();
        try
        {
            var result = RosterSales.Sell(academy, buyer, toAcademy, players, price, true);
            if (!result.Moved)
            {
                Forget();
                Fail(result.Problem);
                return;
            }
            _buyerClubId = buyer.Id;
            _receivingId = receiving.Id;
            _sellerId = academy.Id;
            _price = price;
            _saleTicks = GlobalValues.CurrentDate.Ticks;
            _buyerBefore = result.BuyerBefore;
            _buyerAfter = result.BuyerAfter;
            _ledgerBefore = result.AcademyBefore;
            _ledgerAfter = result.AcademyAfter;
            Print($"sale done price {price} players {_sold.Count} money {(result.MoneyOk ? "ok" : "WRONG")} squads {(result.SquadsMatch ? "ok" : "WRONG")}");
        }
        finally { Release(false); }
    }

    private static string Call(string command) => (string)TrainingPageTests.Ask("RosterSale", "Try", command);

    internal static bool SendLetter(bool academy)
    {
        Hold();
        var sent = false;
        try
        {
            var verb = academy ? "force academy" : "force main";
            sent = Call(verb) == "yes";
            if (!sent && Prepare(academy)) sent = Call(verb) == "yes";
            if (sent) ClearOpenBuyer();
            return sent;
        }
        finally { if (!sent) Release(false); }
    }

    internal static bool Prepare(bool academy)
    {
        var mine = GlobalValues.DataTeam;
        if (mine == null) return false;
        HeldPlaces.Clear();
        var ours = mine.GetAcademyTeam() ?? Experiments.Academy();
        if (ours == null) return false;
        var players = Roster(ours);
        if (players.Count < 5 && !SignYoung(ours, 5 - players.Count)) return false;
        players = Roster(ours);
        if (players.Count < 3) return false;
        if (Count(ours.MainSquad) < 5) SetFive(ours, players);
        if (academy)
        {
            var old = new List<DataPlayer>();
            foreach (var player in players)
                if (player.Age > 23) old.Add(player);
            foreach (var player in old)
                ContractEngine.Instance.EndContract(player, false, default);
            ours.PurgeGhostSquadEntries();
            if (old.Count > 0 && !SignYoung(ours, old.Count)) return false;
            if (old.Count > 0)
            {
                players = Roster(ours);
                if (players.Count < 3) return false;
                SetFive(ours, players);
            }
        }
        DataTeam chosen = null;
        DataTeam receiving = null;
        if (!academy)
            chosen = receiving = Choose(false, mine, ours);
        else
        {
            foreach (var club in AcademyClubs(mine, ours))
            {
                var academyTeam = club.GetAcademyTeam();
                if (academyTeam == null || !Stock(club, academyTeam)) continue;
                chosen = club;
                receiving = academyTeam;
                break;
            }
        }
        if (chosen == null || receiving == null)
        {
            if (academy) Print("no academy club");
            return false;
        }
        if (!academy) ours.ERS = 50000;
        Arm(chosen, receiving);
        if (academy) HeldPlaces.Hold(chosen.Id, mine.Id);
        Career.RefreshRanking();
        if (!academy && AnalystEventEngine.WorldPlace(chosen) < 60)
        {
            chosen.ERS = DataTeam.MinERS;
            Career.RefreshRanking();
        }
        if (academy && !FarEnough(mine, chosen))
        {
            Print($"rank gap {AnalystEventEngine.WorldPlace(chosen)} against {AnalystEventEngine.WorldPlace(mine)}");
            return false;
        }
        if (academy)
        {
            var squad = Roster(ours);
            foreach (var player in squad)
            {
                Level(player, 10f);
                ClearDeal(player.Id);
            }
            SetFive(ours, squad);
            foreach (var player in Roster(receiving)) Level(player, 3f);
            SetFive(receiving, Roster(receiving));
            Arm(chosen, receiving);
            if (!Weaker(receiving, ours))
            {
                Print($"five {Average(receiving):0.0} against {Average(ours):0.0}");
                return false;
            }
        }
        var yours = academy ? " yours " + AnalystEventEngine.WorldPlace(mine) : "";
        Print($"prepared {(academy ? "academy" : "main")} {chosen.Name} place {AnalystEventEngine.WorldPlace(chosen)}{yours}");
        return FiveCount(receiving) >= 5 && FiveCount(ours) >= 5;
    }

    private static int FiveCount(DataTeam team)
    {
        if (team?.MainSquad == null) return 0;
        var count = 0;
        foreach (var id in team.MainSquad.Snapshot())
            if (!string.IsNullOrEmpty(id) && DataPlayers.Get(id) != null) count++;
        return count;
    }

    private static float Average(DataTeam team)
    {
        if (team?.MainSquad == null) return 0;
        float sum = 0;
        var count = 0;
        foreach (var id in team.MainSquad.Snapshot())
        {
            var player = string.IsNullOrEmpty(id) ? null : DataPlayers.Get(id);
            if (player == null) continue;
            sum += player.Rating;
            count++;
        }
        return count == 0 ? 0 : sum / count;
    }

    private static bool Weaker(DataTeam buyer, DataTeam academy)
    {
        var own = Average(academy);
        return own > 0 && Average(buyer) * 1000f <= own * 950f + 0.5f;
    }

    private static void Arm(DataTeam club, DataTeam receiving)
    {
        club._transferBudget = 500_000_000;
        club.RosterFreezeUntil = default;
        if (receiving == null) return;
        receiving.RosterFreezeUntil = default;
        ClearTournament(club);
        ClearTournament(receiving);
    }

    /// <summary>A club that has an academy, full squads first. One in a deal or a tournament is left for later.</summary>
    private static List<DataTeam> AcademyClubs(DataTeam mine, DataTeam ours)
    {
        var rows = new List<(int rank, int place, DataTeam team)>();
        foreach (var club in EveryTeam())
        {
            if (club == null || club.IsAcademy || club.IsDisbanded || club.Id == mine.Id || DataTeam.IsOwnedByUser(club)) continue;
            var academyTeam = club.GetAcademyTeam();
            if (academyTeam == null || academyTeam.Id == ours.Id) continue;
            var blocked = Busy(academyTeam);
            foreach (var player in Roster(academyTeam))
                if (OpenDeal(player) != null) blocked = true;
            var place = AnalystEventEngine.WorldPlace(club);
            rows.Add((blocked ? 2 : Roster(academyTeam).Count >= 5 ? 0 : 1, place < 1 ? 10000 : place, club));
        }
        rows.Sort((a, b) =>
        {
            var rank = a.rank.CompareTo(b.rank);
            if (rank != 0) return rank;
            var place = a.place.CompareTo(b.place);
            return place != 0 ? place : string.Compare(a.team.Name, b.team.Name, StringComparison.Ordinal);
        });
        var clubs = new List<DataTeam>();
        foreach (var row in rows) clubs.Add(row.team);
        return clubs;
    }

    /// <summary>Five weak players, none in a deal, and room for the arrivals. Someone in a deal stays.</summary>
    private static bool Stock(DataTeam club, DataTeam academy)
    {
        if (club == null || academy == null || ContractEngine.Instance == null) return false;
        for (var n = 0; n < 8 && Roster(academy).Count > 5; n++)
        {
            var players = Roster(academy);
            DataPlayer worst = null;
            foreach (var player in players)
            {
                if (OpenDeal(player) != null) return false;
                if (worst == null || player.Rating < worst.Rating) worst = player;
            }
            if (worst == null) return false;
            var before = players.Count;
            ContractEngine.Instance.EndContract(worst, false, default);
            academy.PurgeGhostSquadEntries();
            if (Roster(academy).Count >= before) return false;
        }
        if (Roster(academy).Count > 5) return false;
        foreach (var player in Roster(academy))
            if (OpenDeal(player) != null) return false;
        var need = 5 - Roster(academy).Count;
        if (need > 0 && !SignYoungFor(club.Id, academy, need)) return false;
        var squad = Roster(academy);
        if (squad.Count < 5) return false;
        SetFive(academy, squad);
        return FiveCount(academy) >= 5;
    }

    /// <summary>Every skill at the same value, 0 to 20. The game works out a player's rating from them and ignores one that is set.</summary>
    internal static void Level(DataPlayer player, float value)
    {
        for (var skill = 0; skill <= 19; skill++) player.Attributes.SetValue((AttributeType)skill, value, false, false);
    }

    private static bool FarEnough(DataTeam mine, DataTeam chosen)
    {
        var yours = AnalystEventEngine.WorldPlace(mine);
        var theirs = AnalystEventEngine.WorldPlace(chosen);
        return theirs >= 1 && yours >= theirs + 30;
    }

    private static DataTeam Choose(bool academy, DataTeam mine, DataTeam ours)
    {
        DataTeam best = null, fallback = null;
        var bestPlace = int.MaxValue;
        var fallbackPlace = int.MaxValue;
        foreach (var club in EveryTeam())
        {
            if (club == null || club.IsAcademy || club.IsDisbanded || club.Id == mine.Id || DataTeam.IsOwnedByUser(club)) continue;
            var place = AnalystEventEngine.WorldPlace(club);
            if (place < 1) continue;
            if (!academy && place < 60) continue;
            var receiving = academy ? club.GetAcademyTeam() : club;
            if (receiving == null || receiving.Id == ours.Id || FiveCount(receiving) < 5) continue;
            if (!Busy(club) && !Busy(receiving) && place < bestPlace) { best = club; bestPlace = place; }
            else if (place < fallbackPlace) { fallback = club; fallbackPlace = place; }
        }
        var chosen = best ?? fallback;
        if (chosen != null && best == null)
        {
            ClearTournament(chosen);
            ClearTournament(academy ? chosen.GetAcademyTeam() : chosen);
        }
        return chosen;
    }

    private static bool Busy(DataTeam team) => RosterSales.Playing(team) != null;

    internal static void ClearTournament(DataTeam team)
    {
        if (team == null) return;
        if (DataTournaments.IsTeamActiveInAnyTournament(team.Id))
        {
            DataTournament live = null;
            DataTournaments.TryGetTeamActiveTournament(team.Id, out live);
            if (live != null) live.State = TournamentState.Registration;
        }
        if (Invitations.Scheduled == null) return;
        foreach (var tournament in Invitations.Scheduled)
        {
            if (tournament?.Participants == null || !tournament.Participants.ContainsKey(team.Id)) continue;
            if (!tournament.Participants[team.Id].IsActive) continue; // It is out already, and the others play on.
            tournament.Participants.Remove(team.Id);
            if (tournament.DateStart.Ticks <= GlobalValues.CurrentDate.Ticks) tournament.State = TournamentState.Registration;
        }
    }

    private static void ClearOpenBuyer()
    {
        var bits = Call("side").Split(' ');
        if (bits.Length < 3 || bits[0].Length == 0 || bits[0] == "none") return;
        var buyer = DataTeams.Get(bits[0]);
        if (buyer == null) return;
        var receiving = bits[1] == "academy" ? buyer.GetAcademyTeam() : buyer;
        if (!int.TryParse(bits[2], out var price) || price <= 0) price = 1;
        if (buyer._transferBudget < price + 5_000_000) buyer._transferBudget = price + 50_000_000;
        buyer.RosterFreezeUntil = default;
        if (receiving != null) receiving.RosterFreezeUntil = default;
        ClearTournament(buyer);
        ClearTournament(receiving);
    }

    private static bool SignYoung(DataTeam academy, int count) => SignYoungFor(GlobalValues.TeamId, academy, count);

    private static bool SignYoungFor(string clubId, DataTeam academy, int count)
    {
        if (count <= 0) return true;
        if (ContractEngine.Instance == null || DataPlayers.List == null || academy == null) return false;
        var signed = 0;
        foreach (var player in DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot())
        {
            if (signed >= count) break;
            if (player == null || !string.IsNullOrEmpty(player.TeamId) || player.Age <= 0 || player.Age > 23) continue;
            if (OpenDeal(player) != null) continue;
            var wage = player.Contract == null || player.Contract.Salary < 0 ? 0 : player.Contract.Salary;
            Sign(player, clubId, true, wage, 12, 0);
            var now = DataPlayers.Get(player.Id);
            if (now == null || now.TeamId != academy.Id)
            {
                if (now != null && !string.IsNullOrEmpty(now.TeamId)) ContractEngine.Instance.EndContract(now, false, default);
                continue;
            }
            signed++;
        }
        return signed >= count;
    }

    internal static bool AnswerLetter(bool yes)
    {
        Hold();
        try { return Call(yes ? "answer yes" : "answer no") == "yes"; }
        finally { Release(false); }
    }

    private static void Letter(string[] a)
    {
        if (a.Length < 1 || !a[0].Equals("main", StringComparison.OrdinalIgnoreCase) && !a[0].Equals("academy", StringComparison.OrdinalIgnoreCase))
        {
            Fail("rosterletter main|academy");
            return;
        }
        if (!SendLetter(a[0].Equals("academy", StringComparison.OrdinalIgnoreCase))) Fail("no fitting club");
        else
        {
            Print(Call("state"));
            OpenLetter();
        }
    }

    private static void AnswerLetter(string[] a)
    {
        if (a.Length < 1 || !a[0].Equals("yes", StringComparison.OrdinalIgnoreCase) && !a[0].Equals("no", StringComparison.OrdinalIgnoreCase))
        {
            Fail("rosteranswer yes|no");
            return;
        }
        if (!AnswerLetter(a[0].Equals("yes", StringComparison.OrdinalIgnoreCase))) Fail("no open letter");
        else Print(Call("state"));
    }

    private static void Page(string[] a)
    {
        var verb = a.Length == 0 ? "page" : a[0].ToLowerInvariant();
        var command = verb switch
        {
            "page" when a.Length == 0 => "page",
            "keep" when a.Length == 2 && int.TryParse(a[1], out _) => "keep " + a[1],
            "ask" when a.Length == 1 => "ask half",
            "ask" when a.Length == 2 && a[1] is "yes" or "half" or "no" or "chance" => "ask " + a[1],
            _ => null,
        };
        if (command == null)
        {
            Fail("rosterpage, rosterpage keep N or rosterpage ask [yes|half|no|chance]");
            return;
        }
        Hold();
        try
        {
            if (Call(command) != "yes") Fail($"{command} was refused, terms {Call("terms")}");
            else Print($"{command}: terms {Call("terms")}, {Call("state")}");
        }
        finally { Release(false); }
    }

    /// <summary>What has to stay switched on afterwards stays on: the button, and the days until the answer.</summary>
    private static void OfferRoster(string[] a)
    {
        var verb = a.Length == 0 ? "" : a[0].ToLowerInvariant();
        if (a.Length > 1 || verb is not ("" or "show" or "main" or "academy"))
        {
            Fail("rosteroffer, rosteroffer show, rosteroffer main or rosteroffer academy");
            return;
        }
        Hold();
        var done = false;
        try
        {
            if (verb == "show")
            {
                if (GlobalValues.DataTeam?.GetAcademyTeam() is not { } academy)
                {
                    Fail("no own academy");
                    return;
                }
                GamePages.OpenTeam(academy);
                done = true;
                return;
            }
            if (verb != "" && !Prepare(verb == "academy"))
            {
                Fail("no fitting club");
                return;
            }
            done = Call("putup loose") == "yes";
            if (!done)
            {
                Fail(Call("whynot loose"));
                return;
            }
            Call("replyin 7"); // Not drawn, so that a list of commands knows when the letter is open.
            Print(Call("state"));
        }
        finally { if (!done) Release(false); }
    }

    internal static void OpenLetter()
    {
        var mail = Call("mail");
        if (mail.Length == 0)
        {
            Fail("no roster letter");
            return;
        }
        var split = mail.Split('\n', 2);
        var ticks = long.Parse(split[0]);
        var subject = split.Length > 1 ? split[1] : "";
        foreach (var email in DataEmails.Emails.Snapshot())
        {
            if (email != null && email.Date.Ticks == ticks && email.Subject == subject)
            {
                Emails.Open(email);
                return;
            }
        }
        Fail("no roster letter");
    }

    private static void Hold()
    {
        Call("hold");
        // It has given the career's yes, so a question that was already on screen would only cover the pictures.
        if (MenuWindow.Current?.Page is { IsWindow: true, Title: "Quality Plus" }) ModMenu.Close();
    }

    private static void Release(bool keep)
    {
        if (!keep) Call("release");
    }

    private static void Fill()
    {
        var academy = GlobalValues.DataTeam?.GetAcademyTeam();
        if (academy == null)
        {
            Fail("no own academy");
            return;
        }
        if (ContractEngine.Instance == null)
        {
            Fail("contracts are missing");
            return;
        }
        academy.PurgeGhostSquadEntries();
        if (Count(academy.FullSquad) > 0)
        {
            Fail($"academy has {Count(academy.FullSquad)} players");
            return;
        }
        var candidates = new List<DataPlayer>();
        if (DataPlayers.List != null)
            foreach (var player in DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot())
            {
                if (player == null || !string.IsNullOrEmpty(player.TeamId) || player.Age <= 0 || player.Age > 23) continue;
                if (OpenDeal(player) != null) continue;
                candidates.Add(player);
            }
        candidates.Sort((a, b) => b.Rating.CompareTo(a.Rating));
        if (candidates.Count < 5)
        {
            Fail($"found {candidates.Count} free agents aged 23 or less");
            return;
        }
        Print($"date {GlobalValues.CurrentDate.ToString("dd MMM yyyy")} academy {academy.Name} candidates {candidates.Count}");
        var signed = new List<DataPlayer>();
        for (var i = 0; i < 5; i++)
        {
            var player = candidates[i];
            var wage = player.Contract == null || player.Contract.Salary < 0 ? 0 : player.Contract.Salary;
            Print($"free {player.Id} age {player.Age} rating {player.Rating:0.0} wage {wage}");
            Sign(player, GlobalValues.TeamId, true, wage, 12, 0);
            var now = DataPlayers.Get(player.Id);
            if (now != null) signed.Add(now);
        }
        SetFive(academy, signed);
        _acceptAcademy = true;
        if (!_invites)
        {
            _invites = true;
            Invitations.Register("eskimodev.rostersale", invite => _acceptAcademy && invite.ForAcademy && invite.CanRegister ? InviteReply.Accept : InviteReply.Leave);
        }
        BuiltInCommands.AcademyPoints = 900;
        Career.RefreshRanking();
        var table = new Il2CppSystem.Collections.Generic.List<DataTeam>();
        foreach (var team in EveryTeam()) table.Add(team);
        var raised = TeamRatingDrift.RaiseToTargetNow(academy, DataTeams.GetFullSquadERSPlace(academy), table.Count);
        Career.RefreshRanking();
        Invitations.Settle();
        Print($"filled squad {Join(academy.FullSquad)} five {Join(academy.MainSquad)} ERS {academy.ERS} place {DataTeams.GetFullSquadERSPlace(academy)} raised {raised}");
    }

    private static void Check()
    {
        var academy = GlobalValues.DataTeam?.GetAcademyTeam();
        Show("academy", academy);
        Print($"academy match days {_academyMatches}");
        var proof = Call("proof");
        Print("stored " + proof);
        if (proof != "none")
        {
            var bits = proof.Split(' ');
            if (bits.Length >= 6)
            {
                var home = GlobalValues.DataTeam?.GetAcademyTeam()?.Id;
                // The buyer's name comes first and can have spaces, so the players are counted from the end.
                foreach (var id in bits[^1].Split(','))
                {
                    if (id.Length == 0) continue;
                    var player = DataPlayers.Get(id);
                    var team = string.IsNullOrEmpty(player?.TeamId) ? null : DataTeams.Get(player!.TeamId);
                    Print($"stored {id} team {team?.Name ?? player?.TeamId ?? "missing"}{(player == null || player.TeamId == home ? " WRONG" : "")}");
                }
            }
        }
        if (string.IsNullOrEmpty(_receivingId)) Print("no sale");
        else
        {
            Print($"sale {new DateTime(_saleTicks):dd MMM yyyy} price {_price} seller {_sellerId}");
            var receiving = DataTeams.Get(_receivingId);
            Show("receiving", receiving);
            var club = DataTeams.Get(_buyerClubId);
            if (club == null) Print($"buyer club missing {_buyerClubId}");
            else if (club.Id == _receivingId) Print($"buyer club is the receiving team {club.Name}");
            else Show("buyer club", club);
            foreach (var id in _sold)
            {
                var player = DataPlayers.Get(id);
                var clubs = ClubsOf(id);
                var wage = player?.Contract == null ? -1 : player.Contract.Salary;
                var sameWage = _wages.TryGetValue(id, out var old) && old == wage;
                var once = clubs.Count == 1 && clubs[0] == _receivingId;
                var end = player?.Contract == null ? "-" : player.Contract.EndDate.ToString("dd MMM yyyy");
                var was = _ends.TryGetValue(id, out var ticks) ? new DateTime(ticks).ToString("dd MMM yyyy") : "-";
                var ended = player != null && player.Contract != null && player.Contract.EndDate.Ticks <= GlobalValues.CurrentDate.Ticks && clubs.Count == 0 && string.IsNullOrEmpty(player.TeamId);
                var note = "";
                if (player == null || (clubs.Count != 1 && !ended)) note = " WRONG";
                else if (ended) note = " ended";
                else if (!once || !sameWage) note = GlobalValues.CurrentDate.Ticks == _saleTicks ? " WRONG" : " later";
                Print($"sold {id} team {player?.TeamId ?? "missing"} clubs {string.Join(" ", clubs)} wage {wage} was {old} end {end} was {was}{note}");
            }
            var paid = _buyerBefore - _buyerAfter;
            var got = _ledgerAfter - _ledgerBefore;
            Print($"moved buyer {paid} academy {got} price {_price} buyer {_buyerBefore} to {_buyerAfter} ledger {_ledgerBefore} to {_ledgerAfter}{(paid == _price && got == _price ? "" : " WRONG")}");
            Print($"receiving match days since the sale {_matchesSince}");
            foreach (var id in _sold) Print($"played {id} {(_played.Contains(id) ? "yes" : "no")}");
        }
        World();
    }

    private static void Watch()
    {
        if (_acceptAcademy) Invitations.Settle();
        if (GlobalValues.TodayMatches == null) return;
        var academyId = GlobalValues.DataTeam?.GetAcademyTeam()?.Id;
        foreach (var match in GlobalValues.TodayMatches.Snapshot())
        {
            if (match == null) continue;
            if (!string.IsNullOrEmpty(academyId) && (match.Team1Id == academyId || match.Team2Id == academyId)) _academyMatches++;
            if (string.IsNullOrEmpty(_receivingId) || (match.Team1Id != _receivingId && match.Team2Id != _receivingId)) continue;
            _matchesSince++;
            var team = DataTeams.Get(_receivingId);
            if (team?.MainSquad == null) continue;
            foreach (var id in team.MainSquad.Snapshot())
                if (id != null && _sold.Contains(id)) _played.Add(id);
        }
    }

    private static void Sign(DataPlayer player, string clubId, bool toAcademy, int wage, int months, int share)
    {
        var today = GlobalValues.CurrentDate;
        var offer = new ContractOffer();
        offer.Id = player.Id + ":roster:" + today.Ticks + ":" + share;
        offer.CreateDate = today;
        offer.TransferDate = today;
        offer.DurationMonth = months;
        offer.UserId = player.Id;
        offer.User = player;
        offer.TeamInput = clubId;
        offer.Salary = wage;
        offer.TransferPrice = share;
        offer.TypeContract = TypeContract.FULLTIME;
        offer.ToAcademy = toAcademy;
        offer.IsActiveNegolations = false;
        ContractEngine.CreateNewContractPlayer(offer);
        var booked = MarketBook.Book(offer);
        ClearDeal(player.Id);
        Print($"signed {player.Id} book {booked} team {DataPlayers.Get(player.Id)?.TeamId} wage {DataPlayers.Get(player.Id)?.Contract?.Salary}");
    }

    internal static void ClearDeal(string id)
    {
        if (string.IsNullOrEmpty(id)) return;
        Clear(DataOffers.ContractOffers);
        Clear(DataOffers.TransferOffers);
        Clear(DataOffers.ContractTransfers);

        void Clear(Il2CppSystem.Collections.Generic.List<ContractOffer> rows)
        {
            if (rows == null) return;
            foreach (var row in rows.Snapshot())
                if (row != null && row.UserId == id) rows.Remove(row);
        }
    }

    private static void SetFive(DataTeam team, List<DataPlayer> newcomers)
    {
        var ranked = new List<DataPlayer>();
        foreach (var player in newcomers)
            if (player != null && player.Id != null && player.TeamId == team.Id) ranked.Add(player);
        ranked.Sort((a, b) => b.Rating.CompareTo(a.Rating));
        var keep = new List<string>();
        for (var i = 0; i < ranked.Count && keep.Count < 5; i++) keep.Add(ranked[i].Id);
        if (team.MainSquad != null)
            foreach (var id in team.MainSquad.Snapshot())
                if (!string.IsNullOrEmpty(id) && !keep.Contains(id)) team.RemovePlayerFromMainSquad(id);
        var have = new HashSet<string>();
        if (team.MainSquad != null)
            foreach (var id in team.MainSquad.Snapshot())
                if (id != null) have.Add(id);
        foreach (var id in keep)
            if (have.Add(id)) team.AddPlayerToMainSquad(id);
        team.EnsureMainSquadFilled(true);
    }

    private static void DropMissing(DataTeam team)
    {
        if (team.MainSquad == null) return;
        foreach (var id in team.MainSquad.Snapshot())
        {
            var player = string.IsNullOrEmpty(id) ? null : DataPlayers.Get(id);
            if (player != null && player.TeamId == team.Id) continue;
            Print($"drop {id} from {team.Name} five");
            team.RemovePlayerFromMainSquad(id);
        }
    }

    private static bool SellerTournaments(DataTeam academy)
    {
        var seen = new HashSet<string>();
        if (DataTournaments.IsTeamActiveInAnyTournament(academy.Id))
        {
            DataTournament live = null;
            DataTournaments.TryGetTeamActiveTournament(academy.Id, out live);
            if (!Allow(live)) return false;
        }
        if (Invitations.Scheduled != null)
            foreach (var tournament in Invitations.Scheduled)
                if (tournament != null && tournament.IsAcademyParticipant && !Allow(tournament)) return false;
        return true;

        bool Allow(DataTournament tournament)
        {
            if (tournament != null && !seen.Add(tournament.Id ?? tournament.Name ?? "?")) return true;
            if (tournament == null || tournament.DateStart.Ticks <= GlobalValues.CurrentDate.Ticks)
            {
                Fail($"{academy.Name} is in {(tournament == null ? "a tournament" : tournament.Name)}");
                return false;
            }
            Print($"future tournament {tournament.Name} still has {academy.Name}, starts {tournament.DateStart.ToString("dd MMM yyyy")}");
            return true;
        }
    }

    private static string BuyerProblem(DataTeam buyer, bool toAcademy, int price, int incoming)
    {
        if (buyer == null) return "no club";
        if (buyer.IsAcademy) return "that club is an academy";
        if (buyer.IsDisbanded) return "that club is disbanded";
        if (buyer.Id == GlobalValues.TeamId || DataTeam.IsOwnedByUser(buyer)) return "that is your club";
        var receiving = toAcademy ? buyer.GetAcademyTeam() : buyer;
        if (receiving == null) return $"{buyer.Name} has no academy";
        if (buyer._transferBudget < price) return $"{buyer.Name} has {buyer._transferBudget} and the price is {price}";
        if (DataTournaments.IsTeamActiveInAnyTournament(receiving.Id)) return $"{receiving.Name} is in a tournament";
        var count = Count(receiving.FullSquad);
        var need = count + incoming - 10;
        if (need <= 0) return null;
        var free = Weakest(receiving, need).Count;
        if (free < need) return $"{receiving.Name} has {count} players and {free} can leave for {incoming} arrivals";
        return null;
    }

    private static DataTeam Pick(bool toAcademy, int price, int incoming)
    {
        var rows = new List<(int place, DataTeam team)>();
        foreach (var team in EveryTeam())
        {
            if (team == null || BuyerProblem(team, toAcademy, price, incoming) != null) continue;
            rows.Add((AnalystEventEngine.WorldPlace(team), team));
        }
        rows.Sort((a, b) =>
        {
            var place = a.place.CompareTo(b.place);
            return place != 0 ? place : string.Compare(a.team.Name, b.team.Name, StringComparison.Ordinal);
        });
        return rows.Count == 0 ? null : rows[0].team;
    }

    private static List<DataPlayer> Weakest(DataTeam team, int need)
    {
        var found = new List<DataPlayer>();
        if (need <= 0 || team?.FullSquad == null) return found;
        foreach (var id in team.FullSquad.Snapshot())
        {
            var player = string.IsNullOrEmpty(id) ? null : DataPlayers.Get(id);
            if (player == null || player.Contract == null || OpenDeal(player) != null) continue;
            found.Add(player);
        }
        found.Sort((a, b) => a.Rating.CompareTo(b.Rating));
        if (found.Count > need) found.RemoveRange(need, found.Count - need);
        return found;
    }

    private static string OpenDeal(DataUser user)
    {
        if (user == null) return "missing";
        if (ContractEngine.IsOnLoan(user)) return "on loan";
        if (DataOffers.HasActiveNegotiations(user)) return "in negotiations";
        if (DataOffers.HasAgreedPendingDeal(user)) return "in a deal";
        if (user.Id != null && DataOffers.HasLiveRowFor(user.Id)) return "in a deal";
        return null;
    }

    private static List<DataPlayer> Roster(DataTeam academy)
    {
        var players = new List<DataPlayer>();
        var seen = new HashSet<string>();
        var list = academy.GetAllPlayers();
        if (list != null)
            foreach (var player in list.Snapshot()) Keep(player);
        if (academy.FullSquad != null)
            foreach (var id in academy.FullSquad.Snapshot())
                if (!string.IsNullOrEmpty(id)) Keep(DataPlayers.Get(id));
        return players;

        void Keep(DataPlayer player)
        {
            if (player == null || string.IsNullOrEmpty(player.Id) || player.TeamId != academy.Id || !seen.Add(player.Id)) return;
            players.Add(player);
        }
    }

    private static void Show(string label, DataTeam team)
    {
        if (team == null)
        {
            Print($"{label} missing");
            return;
        }
        Print($"{label} {team.Name} {team.Id} squad {Count(team.FullSquad)} five {Count(team.MainSquad)} ERS {team.ERS} place {AnalystEventEngine.WorldPlace(team)} table {DataTeams.GetERSPlace(team)} tournament {(DataTournaments.IsTeamActiveInAnyTournament(team.Id) ? "yes" : "no")} transfer {team._transferBudget} operational {team.OperationalBudget} wage {team.WageBudget} marketing {team.MarketingBudget}");
        var ledger = DataFinances.LedgerOfUserSquad(team);
        Print(ledger == null ? $"{label} ledger none" : $"{label} ledger transfer {ledger.TransferBudget} unallocated {ledger.UnlocatedBudget} operational {ledger.OperationalBudget} wage {ledger.WageBudget} marketing {ledger.MarketingBudget} transactions {(ledger.Transactions == null ? 0 : ledger.Transactions.Count)}");
        Print($"{label} squad {Join(team.FullSquad)}");
        Print($"{label} five {Join(team.MainSquad)}");
    }

    private static void World()
    {
        var memberOf = new Dictionary<string, HashSet<string>>();
        var byClub = new Dictionary<string, HashSet<string>>();
        var tooMany = new List<string>();
        if (DataTeams.List != null)
            foreach (var team in EveryTeam())
            {
                if (team == null || string.IsNullOrEmpty(team.Id)) continue;
                if (!byClub.ContainsKey(team.Id)) byClub[team.Id] = new HashSet<string>();
                Note(team.FullSquad, team.Id);
                Note(team.FullStaff, team.Id);
                if (Count(team.FullSquad) > 10) tooMany.Add($"{team.Name} {team.Id} {Count(team.FullSquad)}");
            }
        var duplicates = new List<string>();
        foreach (var pair in memberOf)
            if (pair.Value.Count > 1) duplicates.Add($"{pair.Key} {string.Join(" ", pair.Value)}");
        var homeless = new List<string>();
        var missing = new List<string>();
        var freeOnTeam = new List<string>();
        var seen = new HashSet<string>();
        if (DataPlayers.List != null)
            foreach (var user in DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()) Look(user?.Id, user?.TeamId);
        if (DataStaffs.List != null)
            foreach (var user in DataStaffs.List.Cast<Il2CppSystem.Collections.Generic.List<DataStaff>>().Snapshot()) Look(user?.Id, user?.TeamId);
        Faults("two clubs", duplicates);
        Faults("team id without a place", homeless);
        Faults("free agents with a team", freeOnTeam);
        Faults("teams over 10", tooMany);
        Faults("team id that does not exist", missing);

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

        void Look(string id, string teamId)
        {
            if (string.IsNullOrEmpty(id) || !seen.Add(id)) return;
            if (string.IsNullOrEmpty(teamId))
            {
                if (memberOf.ContainsKey(id)) freeOnTeam.Add($"{id} {string.Join(" ", memberOf[id])}");
                return;
            }
            if (DataTeams.Get(teamId) == null) missing.Add($"{id} TeamId {teamId}");
            else if (!byClub.TryGetValue(teamId, out var have) || !have.Contains(id)) homeless.Add($"{id} TeamId {teamId}");
        }
    }

    internal static List<string> ClubsOf(string id)
    {
        var clubs = new List<string>();
        if (DataTeams.List == null || string.IsNullOrEmpty(id)) return clubs;
        foreach (var team in EveryTeam())
        {
            if (team?.FullSquad == null) continue;
            foreach (var member in team.FullSquad.Snapshot())
                if (member == id) clubs.Add(team.Id);
        }
        return clubs;
    }

    private static void Faults(string title, List<string> rows)
    {
        Print($"{title} {rows.Count}{(rows.Count > 0 ? " WRONG" : "")}");
        var shown = rows.Count > 20 ? 20 : rows.Count;
        for (var i = 0; i < shown; i++) Print($"WRONG {rows[i]}");
    }

    private static string Retired(DataTeam receiving, DataTeam academy)
    {
        var id = receiving.Id + "#retired" + (++_retirements) + academy.Id;
        while (DataTeams.Get(id) != null) id = receiving.Id + "#retired" + (++_retirements) + academy.Id;
        return id;
    }

    private static void Forget()
    {
        _sold.Clear();
        _wages.Clear();
        _ends.Clear();
        _played.Clear();
        _matchesSince = 0;
        _price = _buyerBefore = _buyerAfter = _ledgerBefore = _ledgerAfter = 0;
        _buyerClubId = _receivingId = _sellerId = null;
        _saleTicks = 0;
        _academyMatches = 0;
        _acceptAcademy = false;
    }

    private static List<DataTeam> Matches(string key)
    {
        DataTeam byId = null;
        var byName = new List<DataTeam>();
        foreach (var team in EveryTeam())
        {
            if (team == null) continue;
            if (team.Id == key) byId = team;
            else if (Same(team.Name, key) || Same(team.Nick, key)) byName.Add(team);
        }
        if (byId != null) return new List<DataTeam> { byId };
        return byName;
    }

    private static List<DataTeam> EveryTeam() => DataTeams.List.Cast<Il2CppSystem.Collections.Generic.List<DataTeam>>().Snapshot();

    private static int Count(Il2CppSystem.Collections.Generic.List<string> list) => list == null ? 0 : list.Count;

    private static string Join(Il2CppSystem.Collections.Generic.List<string> ids) => ids == null ? "-" : string.Join(" ", ids.Snapshot());

    private static bool Same(string value, string key) => value != null && value.Equals(key, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Keeps one club at the top of the ranking and another at the bottom. The game works out every club's points again from its line-ups and results, so
/// points that are only set once are gone the next time.
/// </summary>
[HarmonyPatch(typeof(DataStandings), nameof(DataStandings.RecomputeAll))]
internal static class HeldPlaces
{
    private static string _top, _bottom;

    internal static void Hold(string top, string bottom) => (_top, _bottom) = (top, bottom);

    internal static void Clear() => (_top, _bottom) = (null, null);

    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Il2CppSystem.Collections.Generic.IReadOnlyList<DataTeam> teams)
    {
        if (_top == null || DataTeams.Get(_top) is not { } top || DataTeams.Get(_bottom) is not { } bottom) return;
        (top.ERS, bottom.ERS) = (9000, DataTeam.MinERS);
        DataStandings.PublishStandingKeys(teams);
        DataTeams.InvalidateMaxErsCache();
    }
}
