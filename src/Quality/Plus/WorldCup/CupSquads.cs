using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

internal enum CupCut { Selected, Rating, Club, Rival, Retired, Unavailable, NoFive, Choice, Tied, Partnership, Declined }

internal sealed class CupPlayer
{
    public string Id = "", Club = "", Rival = "";
    public float Rating;
    public CupCut Cut;
    internal bool CanPlay => Cut is not (CupCut.Retired or CupCut.Unavailable or CupCut.Declined);
}

internal sealed class CupTeam
{
    public string Country = "";
    public int Seed, Group, Points;
    public List<CupPlayer> Players = new();
    public Dictionary<int, float>? Training;

    internal IEnumerable<CupPlayer> Five => Players.Where(p => p.Cut == CupCut.Selected);
    internal double Strength => Five.Sum(p => (double)p.Rating);

    // Also fills in a squad locked in an older save. Count a club once per starter.
    internal void LockTraining()
    {
        if (Training != null) return;
        var clubs = Five.Select(p => p.Club == "" ? null : DataTeams.Get(p.Club)?.MapTraining).ToArray();
        Training = MapPractice.All.ToDictionary(m => (int)m,
            m => clubs.Average(levels => levels != null && levels.TryGetValue(m, out var level) ? level : 50f));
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

    private static CupPlayer Read(DataPlayer player, CupEvent ev, int year)
    {
        var club = player.TeamId ?? "";
        if (club != "" && DataTeams.Get(club) is { IsAcademy: true } academy)
            club = DataTeam.ResolveOwningClub(academy)?.Id ?? club;
        return new()
        {
            Id = player.Id, Club = club, Rating = player.Retired ? 0 : player.Rating,
            Cut = player.Retired ? CupCut.Retired : Unavailable(player) ? CupCut.Unavailable
                : ev == CupEvent.Masters && !CupRelationships.WantsToPlay(player.Id, year) ? CupCut.Declined : CupCut.Rating
        };
    }

    private static bool Unavailable(DataPlayer p) => p.PhysicalStatus?.CurrentStatus is PhysicalStatusType.Injured or PhysicalStatusType.Sick;

    // Nothing changes a locked squad: no transfer, new rivalry, injury or retirement. Only someone the game no longer knows can't play.
    internal static List<DataPlayer> Lineup(CupTeam team) =>
        team.Five.Select(p => DataPlayers.Get(p.Id)).Where(p => p != null).ToList();

    private static bool Full(List<CupPlayer> side, CupPlayer p) => p.Club != "" && side.Count(other => other.Club == p.Club) >= 3;

    private static CupPlayer? Rival(List<CupPlayer> side, CupPlayer p, Func<string, string, bool> rivals) =>
        side.Find(other => other != p && rivals(other.Id, p.Id));

    // A greedy pick can lose two stronger players to one rival. Bound each branch by the best possible remaining ratings.
    internal static void Select(CupTeam team, string keep, Func<string, string, bool> rivals, Func<string, string?> partner)
    {
        var available = team.Players.Where(p => p.CanPlay).ToList();
        var forced = available.Find(p => p.Id == keep);
        if (forced != null && Rival(available, forced, rivals) == null) forced = null;
        var order = available.OrderByDescending(p => p.Rating).ThenBy(p => p.Id, StringComparer.Ordinal).ToList();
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
                order = available.OrderByDescending(p => p.Rating).ThenBy(p => p.Id, StringComparer.Ordinal).ToList();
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
        team.Players = team.Players.OrderByDescending(p => p.Rating).ThenBy(p => p.Id, StringComparer.Ordinal).ToList();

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
}
