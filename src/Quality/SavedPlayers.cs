using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>One email a day at most about what changed for the players starred in Scouting.</summary>
internal sealed class SavedPlayers
{
    private const int MonthsLeft = 6;

    /// <param name="ForScout">The game only shows this if the club's scout is good enough.</param>
    private sealed record State(string Key, string Text, bool ForScout = false);

    internal readonly ConfigEntry<bool> On;

    internal SavedPlayers(ConfigFile file, string section)
    {
        On = file.Bind(section, "WatchSavedPlayers", false, "Sends an email when something changes for a player you saved in Scouting.");
        DayAdvance.After(Plugin.Id, Look);
    }

    private void Look()
    {
        if (!On.Value) return;
        var notes = Notes.Kept.Value;
        var today = Home.Today.Date;
        // After a break nobody knows what is new, so start again from how things are now.
        if (notes.SavedPlayersSeen < today.AddDays(-1)) notes.SavedPlayers.Clear();
        notes.SavedPlayersSeen = today;

        var scout = ScoutingRow.GetScoutAbilityLevel();
        var academy = GlobalValues.DataTeam.GetAcademyTeam()?.Id;
        var known = new Dictionary<string, List<string>>();
        var changed = new List<(DataPlayer Player, List<State> News)>();
        foreach (var link in DataSavedUsers.Saved.Snapshot())
        {
            if (LinkHelper.ResolveUserLink(link)?.TryCast<DataPlayer>() is not { } player) continue; // Staff can be saved too.
            var hidden = ScoutingVisibility.IsHiddenFromScout(player, GlobalValues.TeamId, scout, academy);
            var states = Read(player, today).ToList();
            var before = notes.SavedPlayers.GetValueOrDefault(player.Id);
            var news = states.Where(s => !(hidden && s.ForScout) && before?.Contains(s.Key) != true).ToList();
            // What was told stays known while it is true, even if the scout can't see it for a while.
            known[player.Id] = states.Where(s => news.Contains(s) || before?.Contains(s.Key) == true).Select(s => s.Key).ToList();
            // How things were when the player was saved is no change.
            if (before != null && news.Count > 0) changed.Add((player, news));
        }
        if (changed.Count > 0) Send(changed);
        notes.SavedPlayers = known;
    }

    private static IEnumerable<State> Read(DataPlayer player, DateTime today)
    {
        if (string.IsNullOrEmpty(player.TeamId))
        {
            yield return new("no club", player.Retired ? T("has retired") : T("no longer has a club"));
            yield break;
        }
        if (DataOffers.IsInPriceList(player))
            yield return DataOffers.IsPricelistLoanListing(player.Id) ? new("loan", T("up for loan"), true) : new("sale", T("up for sale"), true);
        if (player.WantsTransfer && player.WantsTransferExpiry.Ticks > GlobalValues.CurrentDate.Ticks) yield return new("leave", T("wants to leave"), true);
        // The game shows the end of a contract to everyone. A loan has an end of its own, which isn't that of the contract.
        if (player.Contract is not { IsContract: true, TypeContract: TypeContract.FULLTIME } contract) yield break;
        var end = new DateTime(contract.EndDate.Ticks).Date;
        if (end.AddMonths(-MonthsLeft) <= today) yield return new($"contract {end:yyyy-MM-dd}", T($"contract ends on {end:d MMMM yyyy}"));
    }

    private static void Send(List<(DataPlayer Player, List<State> News)> changed)
    {
        var lines = changed.Select(c =>
        {
            var club = string.IsNullOrEmpty(c.Player.TeamId) ? null : DataTeams.Get(c.Player.TeamId);
            return $"{Emails.Link(c.Player)}{(club == null ? "" : $" ({Emails.Link(club)})")}: {string.Join(", ", c.News.Select(n => n.Text))}";
        });
        Emails.Send(changed.Count == 1 ? T($"News about {LinkFormatter.DisplayName(changed[0].Player)}") : T(changed.Count, "News about 1 saved player", $"News about {changed.Count} saved players"),
            changed.Count == 1 ? T($"This changed for a player you saved in Scouting:\n\n{string.Join("\n", lines)}")
                : T($"This changed for players you saved in Scouting:\n\n{string.Join("\n", lines)}"));
    }
}
