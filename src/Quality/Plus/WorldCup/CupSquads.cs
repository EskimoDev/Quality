using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

// The file has the numbers of these, so new ones go last.
internal enum CupCut { Selected, Rating, Club, Rival, Retired, Unavailable, NoFive, Choice, Tied, Partnership, Declined, Substitute }

internal sealed class CupPlayer
{
    public string Id = "", Club = "", Rival = "";
    public float Rating;
    public CupCut Cut;
    /// <summary>In a squad the coach has chosen: whether the automatic one has this player too. The others in it were picked by hand.</summary>
    internal bool IsAutomatic;
    internal bool CanPlay => Cut is not (CupCut.Retired or CupCut.Unavailable or CupCut.Declined);
}

internal sealed class CupTeam
{
    public string Country = "";
    /// <summary>The group is -1 until the draw in a World Cup with a qualifier, and stays so for the countries that don't get through it.</summary>
    public int Seed, Group, Points;
    public List<CupPlayer> Players = new();
    public Dictionary<int, float>? Training;
    /// <summary>The strength of the automatic five, if the coach has chosen another one. Otherwise 0.</summary>
    public double Automatic;
    internal float? AutomaticBest;

    /// <summary>The starters. In an older file they are the whole squad.</summary>
    internal IEnumerable<CupPlayer> Five => Players.Where(p => p.Cut == CupCut.Selected);
    internal IEnumerable<CupPlayer> Substitutes => Players.Where(p => p.Cut == CupCut.Substitute);
    internal IEnumerable<CupPlayer> Squad => Players.Where(p => p.Cut is CupCut.Selected or CupCut.Substitute);
    /// <summary>What seeds and rankings go by. It never counts what the coach has changed, or the substitutes.</summary>
    internal double Strength => Automatic > 0 ? Automatic : Five.Sum(p => (double)p.Rating);

    // Also fills in a squad locked in an older save. Count a club once per starter.
    internal void LockTraining()
    {
        if (Training != null) return;
        var clubs = Five.Select(p => p.Club == "" ? null : DataTeams.Get(p.Club)?.MapTraining).ToArray();
        Training = MapPractice.All.ToDictionary(m => (int)m,
            m => clubs.Length == 0 ? 50f : clubs.Average(levels => levels != null && levels.TryGetValue(m, out var level) ? level : 50f)); // A damaged squad has nobody.
    }

    internal float Level(MapType map)
    {
        LockTraining();
        return Training!.GetValueOrDefault((int)map, 50f);
    }

    // Club seeding uses StableWobble alone. Use it only to settle ties, with the country as the stable id.
    internal MapType[] RankedMaps() => MapPractice.Pool.Distinct().OrderByDescending(Level)
        .ThenByDescending(m => MapTrainingEngine.StableWobble(Country, m)).ToArray();

    internal DataTeam MatchTeam(CupEdition cup, List<DataPlayer> five, string id)
    {
        var team = new DataTeam { Id = id, FirstPickMap = "", FirstBanMap = "", MainSquad = new(), FullSquad = new() };
        foreach (var player in five)
        {
            team.MainSquad.Add(player.Id);
            team.FullSquad.Add(player.Id);
        }
        foreach (var map in GlobalValues.AllMaps) team.MapTraining[map] = Level(map);
        if (Country == cup.Coach)
        {
            foreach (var pick in new[] { cup.Pick, cup.Pick2 })
                if (pick is int p) team.PermaPickMaps.Add((MapType)p);
            foreach (var ban in new[] { cup.Ban, cup.Ban2 })
                if (ban is int b) team.PermaBanMaps.Add((MapType)b);
        }
        else
        {
            var ranked = RankedMaps();
            for (var i = 0; i < Math.Min(MapPractice.MostPicks, ranked.Length / 2); i++)
            {
                team.PermaPickMaps.Add(ranked[i]);
                team.PermaBanMaps.Add(ranked[^(i + 1)]);
            }
        }
        return team;
    }
}

internal static class CupSquads
{
    /// <summary>Five starters and up to two substitutes.</summary>
    internal const int Size = 7;

    internal static string Country(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var country = CountrySpellings.Canonical(name.Trim());
        return country switch
        {
            "Non representative" or "Hong Kong" or "Macau" or "Macao" or "Faroe Islands" or "Gibraltar" or "Greenland" => "",
            "UAE" => "United Arab Emirates",
            "Macedonia" => "North Macedonia",
            _ => country ?? ""
        };
    }

    /// <summary>Every country with the squad an event would pick for it. See <see cref="For"/> for what the coach has chosen.</summary>
    internal static List<CupTeam> Countries(string keep, CupEvent ev, int year)
    {
        var players = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot();
        var countries = new List<CupTeam>();
        foreach (var group in players.Where(p => p != null && !string.IsNullOrEmpty(p.Id)).GroupBy(p => Country(p.Country)))
        {
            if (group.Key == "") continue;
            var team = new CupTeam { Country = group.Key, Players = group.DistinctBy(p => p.Id).Select(p => Read(p, ev, year)).ToList() };
            Select(team, keep, CupRelationships.AreRivals, CupRelationships.PartnerOf);
            countries.Add(team);
        }
        return countries;
    }

    /// <summary>The countries of an edition whose squads are still open, with the coach's own choice.</summary>
    internal static List<CupTeam> For(CupEdition cup)
    {
        var countries = Countries(cup.Keep, cup.Event, cup.Year);
        if (cup.Squad.Count > 0 && countries.Find(t => t.Country == cup.Coach) is { } ours) Apply(ours, cup.Squad, CupRelationships.AreRivals);
        return countries;
    }

    private static CupPlayer Read(DataPlayer player, CupEvent ev, int year)
    {
        var club = player.TeamId ?? "";
        if (club != "" && DataTeams.Get(club) is { IsAcademy: true } academy)
            club = DataTeam.ResolveOwningClub(academy)?.Id ?? club;
        return new()
        {
            Id = player.Id, Club = club, Rating = player.Retired ? 0 : player.Rating,
            Cut = player.Retired ? CupCut.Retired : Unavailable(player) ? CupCut.Unavailable
                : (ev is CupEvent.Masters or CupEvent.MayCup) && !CupRelationships.WantsToPlay(player.Id, year) ? CupCut.Declined : CupCut.Rating
        };
    }

    /// <summary>Who was called up for each player who turned the event down and would have been in the five. The best one is replaced by the best.</summary>
    internal static Dictionary<string, CupPlayer> Replacements(CupTeam team, string keep)
    {
        if (!team.Players.Exists(p => p.Cut == CupCut.Declined)) return new();
        var willing = new CupTeam { Country = team.Country, Players = team.Players.Select(p => new CupPlayer
        {
            Id = p.Id, Club = p.Club, Rating = p.Rating, Cut = p.Cut == CupCut.Declined ? CupCut.Rating : p.Cut
        }).ToList() };
        Select(willing, keep, CupRelationships.AreRivals, CupRelationships.PartnerOf);
        var wanted = willing.Five.Select(p => p.Id).ToHashSet();
        var missed = team.Players.Where(p => p.Cut == CupCut.Declined && wanted.Contains(p.Id)).OrderByDescending(p => p.Rating);
        return missed.Zip(team.Five.Where(p => !wanted.Contains(p.Id)).OrderByDescending(p => p.Rating)).ToDictionary(p => p.First.Id, p => p.Second);
    }

    private static bool Unavailable(DataPlayer p) => p.PhysicalStatus?.CurrentStatus is PhysicalStatusType.Injured or PhysicalStatusType.Sick;

    // Nothing changes a locked squad: no transfer, new rivalry, injury or retirement. Only someone the game no longer knows can't play.
    internal static List<DataPlayer> Lineup(CupTeam team) => Known(team.Five);

    private static List<DataPlayer> Known(IEnumerable<CupPlayer> players) => players.Select(p => DataPlayers.Get(p.Id)).Where(p => p != null).ToList();

    /// <summary>The five a country plays with today. With substitutes in the squad, the best fit one replaces a starter who is injured or ill. Everything that
    /// needs to know who plays asks this: the live match, the calculated one, the pages and the map training.</summary>
    internal static List<CupPlayer> Playing(CupEdition cup, CupTeam team)
    {
        var five = team.Five.ToList();
        if (!cup.HasSubstitutes) return five;
        static bool IsFit(CupPlayer p) => DataPlayers.Get(p.Id) is { } player && !Unavailable(player);
        var bench = team.Substitutes.Where(IsFit).OrderByDescending(p => p.Rating).ThenBy(p => p.Id, StringComparer.Ordinal).ToList();
        // A known but unfit starter can still play. A missing one cannot.
        foreach (var starter in five.Where(p => !IsFit(p)).OrderBy(p => DataPlayers.Get(p.Id) != null).ThenByDescending(p => p.Rating).ToList())
        {
            if (bench.Count == 0) break;
            five[five.IndexOf(starter)] = bench[0];
            bench.RemoveAt(0);
        }
        return five;
    }

    /// <summary>The starters who can't play today, each with the substitute who plays for them.</summary>
    internal static List<(CupPlayer Out, CupPlayer In)> Replaced(CupEdition cup, CupTeam team) =>
        team.Five.Zip(Playing(cup, team)).Where(p => p.First != p.Second).Select(p => (p.First, p.Second)).ToList();

    internal static List<DataPlayer> PlayersOf(CupEdition cup, CupTeam team) => Known(Playing(cup, team));

    internal static List<DataPlayer> MatchLineup(CupEdition cup, CupTeam team)
    {
        var five = Playing(cup, team);
        cup.Train(team, five);
        return Known(five);
    }

    private static bool Full(List<CupPlayer> side, CupPlayer p) => p.Club != "" && side.Count(other => other.Club == p.Club) >= 3;

    private static CupPlayer? Rival(List<CupPlayer> side, CupPlayer p, Func<string, string, bool> rivals) =>
        side.Find(other => other != p && rivals(other.Id, p.Id));

    private static List<CupPlayer> Best(IEnumerable<CupPlayer> players) => players.OrderByDescending(p => p.Rating).ThenBy(p => p.Id, StringComparer.Ordinal).ToList();

    // A greedy pick can lose two stronger players to one rival. Bound each branch by the best possible remaining ratings.
    internal static void Select(CupTeam team, string keep, Func<string, string, bool> rivals, Func<string, string?> partner)
    {
        var available = team.Players.Where(p => p.CanPlay).ToList();
        var forced = available.Find(p => p.Id == keep);
        if (forced != null && Rival(available, forced, rivals) == null) forced = null;
        var order = Best(available);
        var friends = available.ToDictionary(p => p.Id, p => partner(p.Id));
        var anyFriends = friends.Values.Any(id => id != null && friends.ContainsKey(id));
        var side = new List<CupPlayer>();
        var best = new List<CupPlayer>();
        double score = -1;
        var pairs = 0;
        if (forced != null)
        {
            side.Add(forced);
            order.Remove(forced);
            Search(0, forced.Rating, 0);
            side.Clear();
            if (best.Count == 0)
            {
                order = Best(available);
                forced = null;
            }
        }
        if (forced == null) Search(0, 0, 0);

        foreach (var p in available)
        {
            p.Rival = Rival(best, p, rivals)?.Id ?? "";
            if (best.Count == 0) p.Cut = CupCut.NoFive;
            else if (best.Contains(p)) p.Cut = CupCut.Selected;
            else if (p.Rival != "") p.Cut = CupCut.Rival;
            else if (Full(best, p)) p.Cut = CupCut.Club;
            else if (forced != null && p.Rating > forced.Rating) p.Cut = CupCut.Choice;
            else if (!best.Exists(q => q.Rating == p.Rating)) p.Cut = CupCut.Rating;
            else p.Cut = best.Where(q => q.Rating == p.Rating).All(q => best.Exists(m => m.Id == friends[q.Id]))
                ? CupCut.Partnership : CupCut.Tied;
        }
        // The substitutes are the strongest who still fit. The others keep the reason why they aren't in the five.
        if (best.Count == 5)
            foreach (var p in Best(available))
            {
                if (best.Count == Size) break;
                if (best.Contains(p) || Full(best, p) || Rival(best, p, rivals) != null) continue;
                best.Add(p);
                p.Cut = CupCut.Substitute;
            }
        team.Players = Best(team.Players);

        void Search(int start, double sum, int together)
        {
            var need = 5 - side.Count;
            if (need == 0)
            {
                if (sum > score || sum == score && together > pairs)
                    (best, score, pairs) = (new List<CupPlayer>(side), sum, together);
                return;
            }
            for (var i = start; i <= order.Count - need; i++)
            {
                var upper = sum;
                for (var j = i; j < i + need; j++) upper += order[j].Rating;
                if (upper < score || upper == score && (!anyFriends || pairs == 2)) break;
                var p = order[i];
                if (Full(side, p) || Rival(side, p, rivals) != null) continue;
                var friend = friends[p.Id] is { } id && side.Exists(q => q.Id == id);
                side.Add(p);
                Search(i + 1, sum + p.Rating, together + (friend ? 1 : 0));
                side.RemoveAt(side.Count - 1);
            }
        }
    }

    // The coach's own squad

    /// <summary>The ids of a squad: the starters and then the substitutes, the best first in each.</summary>
    internal static List<string> Places(CupTeam team) => Best(team.Five).Concat(Best(team.Substitutes)).Select(p => p.Id).ToList();

    /// <summary>A squad to save, with the places the coach had left empty as "" after the players. Fewer of them if there is no room.</summary>
    internal static List<string> WithEmpty(List<string> ids, List<string> before) =>
        ids.Concat(Enumerable.Repeat("", Math.Clamp(Size - ids.Count, 0, before.Count(id => id == "")))).ToList();

    /// <summary>Why a player can't have a place in the squad, or null if they can: Unavailable, Declined, Retired, Rival with the rival's id, or Club. Someone who
    /// is already in the squad only changes places.</summary>
    /// <param name="place">As in <see cref="Places"/>. Whoever has it now makes room.</param>
    internal static (CupCut Cut, string Rival)? Obstacle(CupTeam team, string id, int place, Func<string, string, bool> rivals)
    {
        var ids = Places(team);
        if (ids.Contains(id)) return null;
        if (team.Players.Find(p => p.Id == id) is not { } player) return (CupCut.Unavailable, "");
        if (!player.CanPlay) return (player.Cut, "");
        if (place >= 0 && place < ids.Count) ids.RemoveAt(place);
        var side = team.Players.Where(p => ids.Contains(p.Id)).ToList();
        return Rival(side, player, rivals) is { } rival ? (CupCut.Rival, rival.Id) : Full(side, player) ? (CupCut.Club, "") : null;
    }

    /// <summary>Whether these players may be a squad together: all can play, at most three are from one club and none are rivals.</summary>
    internal static bool Fits(CupTeam team, List<string> ids, Func<string, string, bool> rivals)
    {
        var side = new List<CupPlayer>();
        foreach (var id in ids)
        {
            if (team.Players.Find(p => p.Id == id) is not { CanPlay: true } player || side.Contains(player) || Full(side, player) || Rival(side, player, rivals) != null) return false;
            side.Add(player);
        }
        return true;
    }

    /// <summary>Gives a country the squad its coach chose, in place of the automatic one. Only the places of those who can't be in it any more are filled
    /// again. If too few are left for a five, the automatic squad stays.</summary>
    /// <returns>Who had to go, and who has the place now, or "" if nobody fits.</returns>
    internal static List<(string Out, string In)> Apply(CupTeam team, List<string> chosen, Func<string, string, bool> rivals)
    {
        var gone = new List<(string, string)>();
        if (team.Five.Count() != 5) return gone; // Nobody at all could make a five.
        foreach (var p in team.Players) p.IsAutomatic = p.Cut is CupCut.Selected or CupCut.Substitute;
        var available = Best(team.Players.Where(p => p.CanPlay));
        bool LeftEmpty(int i) => i >= 5 && i < chosen.Count && chosen[i] == "";
        var places = new CupPlayer?[Size];
        var kept = new List<CupPlayer>();
        var dropped = new HashSet<int>();
        // Where some no longer fit together, a starter stays before a substitute, and the better one before the other.
        foreach (var i in Enumerable.Range(0, Math.Min(Size, chosen.Count)).OrderBy(i => i >= 5).ThenByDescending(i => available.Find(p => p.Id == chosen[i])?.Rating ?? 0f))
        {
            if (available.Find(p => p.Id == chosen[i]) is { } player && !kept.Contains(player) && !Full(kept, player) && Rival(kept, player, rivals) == null)
            {
                places[i] = player;
                kept.Add(player);
            }
            else if (!LeftEmpty(i)) dropped.Add(i);
        }
        for (var i = 0; i < Size; i++)
        {
            if (places[i] == null && !LeftEmpty(i) && available.Find(p => !kept.Contains(p) && !Full(kept, p) && Rival(kept, p, rivals) == null) is { } next)
            {
                places[i] = next;
                kept.Add(next);
            }
            if (places[i] == null && i < 5)
            {
                // Nobody else fits, so a substitute moves up.
                var from = places[5] == null || places[6] is { } last && last.Rating > places[5]!.Rating ? 6 : 5;
                if (places[from] == null) return gone;
                (places[i], places[from]) = (places[from], null);
            }
            if (dropped.Contains(i)) gone.Add((chosen[i], places[i]?.Id ?? ""));
        }

        var strength = team.Strength;
        team.AutomaticBest ??= team.Five.Max(p => p.Rating);
        var five = places.Take(5).OfType<CupPlayer>().ToList();
        var least = five.Min(p => p.Rating);
        foreach (var p in available)
        {
            p.Rival = Rival(kept, p, rivals)?.Id ?? "";
            p.Cut = five.Contains(p) ? CupCut.Selected : kept.Contains(p) ? CupCut.Substitute : p.Rival != "" ? CupCut.Rival : Full(kept, p) ? CupCut.Club
                : p.Rating >= least ? CupCut.Choice : CupCut.Rating;
        }
        team.Automatic = strength;
        return gone;
    }

    /// <summary>Looks whether everyone the coach chose can still play, and keeps the filled places from then on, so that each change is told only once.</summary>
    internal static List<(string Out, string In)> Mend(CupEdition cup)
    {
        if (!cup.Open || cup.Coach == "" || cup.Squad.Count == 0
            || Countries(cup.Keep, cup.Event, cup.Year).Find(t => t.Country == cup.Coach) is not { } ours) return new();
        if (ours.Five.Count() != 5) return new(); // Keep the choice while the country can't field anyone's five.
        var gone = Apply(ours, cup.Squad, CupRelationships.AreRivals);
        if (gone.Count == 0 && ours.Automatic != 0) return gone;
        var ids = Places(ours);
        if (ours.Automatic == 0)
        {
            // The chosen players no longer fit together. Report the actual automatic replacements, not a partial repair.
            ids = ids.Take(Size - cup.Squad.Count(id => id == "")).ToList();
            var added = new Queue<string>(ids.Except(cup.Squad));
            gone = cup.Squad.Where(id => id != "" && !ids.Contains(id)).Select(id => (id, added.Count > 0 ? added.Dequeue() : "")).ToList();
        }
        if (gone.Count > 0) cup.Squad = WithEmpty(ids, cup.Squad);
        return gone;
    }
}
