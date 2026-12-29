using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using BepInEx.Configuration;
using Il2CppInterop.Runtime;
using QualityLib;
using TMPro;

namespace Quality;

/// <summary>
/// An email 6 months, and again 1 month, before contracts that end would leave fewer than three of your ranking core. It stops no skip and changes
/// nothing: the only thing kept is which of the two has gone out.
/// </summary>
internal static class CoreReminder
{
    internal static readonly string Name = Mark("Core reminder");
    internal static readonly string Help = Mark("An email before contracts that end would leave fewer than three of your ranking core.");
    private const string Card = "core-reminder";
    private const int Early = 6, Late = 1; // Months before the day.
    private static ConfigEntry<bool> _switch = null!;

    internal static ConfigEntry<bool> Switch => _switch;

    internal static void Load(ConfigFile file) =>
        _switch = file.Bind("Quality Plus", "CoreReminder", false, "Warn by email before contracts that end would break your ranking core.");

    internal static void Attach()
    {
        _switch.SettingChanged += (_, _) => Check();
        DayAdvance.After(Plugin.Id, Check);
        EmailCards.Register(Plugin.Id, Card, DrawCard);
    }

    /// <summary>Sends the email if one is due. Call it whenever something that decides about it may have changed.</summary>
    internal static void Check()
    {
        if (_switch == null || !_switch.Value || !PlusContracts.IsActive) return;
        PlusContracts.Run(() =>
        {
            // A reminder that can't be made is no reason to stop all of Quality Plus.
            try { Remind(); }
            catch (Exception e) { Plugin.Logger.LogError($"Could not send the core reminder: {e}"); }
        });
    }

    private static void Remind()
    {
        if (GlobalValues.DataTeam is not { } club || Risk(club) is not { } risk) return;
        var (day, leaving, named) = risk;
        var today = LoanWatch.DateOf(GlobalValues.CurrentDate);
        var window = today >= day.AddMonths(-Late) ? Late : today >= day.AddMonths(-Early) ? Early : 0;
        var warned = PlusContracts.CoreWarned;
        foreach (var past in warned.Keys.Where(d => d < today).ToList()) warned.Remove(past);
        if (window == 0 || warned.TryGetValue(day, out var sent) && sent <= window) return;

        var teams = DataTeams.List;
        var before = DealSides.PlaceText(DataStandings.PlaceOf(club, teams));
        // With nobody left there may be no place to name.
        var place = PlaceWithout(club, leaving, teams);
        var after = DealSides.PlaceText(place);
        var nicks = named.Select(p => p.Nick).ToList();
        var names = nicks.Count == 1 ? nicks[0] : T($"{string.Join(", ", nicks.Take(nicks.Count - 1))} and {nicks[^1]}");
        var (one, ranked) = (nicks.Count == 1, place is > 0 and < int.MaxValue);
        var body = !ranked
            ? one ? T($"{names} is out of contract by {day:d MMMM yyyy}. Without them fewer than three of the five who earned our points are left, and we would lose our place at {before}.")
                : T($"{names} are out of contract by {day:d MMMM yyyy}. Without them fewer than three of the five who earned our points are left, and we would lose our place at {before}.")
            : one ? T($"{names} is out of contract by {day:d MMMM yyyy}. Without them fewer than three of the five who earned our points are left: about {after} instead of {before}.")
                : T($"{names} are out of contract by {day:d MMMM yyyy}. Without them fewer than three of the five who earned our points are left: about {after} instead of {before}.");
        var scout = DataStaffs.GetMyStaffByRole(StaffRole.Scout, true);
        EmailCards.Send(Plugin.Id, Card, string.Join(",", named.Select(p => p.Id)), T("Our ranking core is at risk"), body,
            scout == null ? EmailAuthorFactory.Create(club) : EmailAuthorFactory.Create(scout));
        warned[day] = window;
    }

    /// <summary>
    /// Your place once these players have gone, as the game works it out. It returns points and place as a pair, which reads as nonsense through the
    /// interop, so the place is read from the value itself.
    /// </summary>
    private static int PlaceWithout(DataTeam club, Il2CppSystem.Collections.Generic.HashSet<string> leaving,
        Il2CppSystem.Collections.Generic.IReadOnlyList<DataTeam> teams)
    {
        var pair = DataStandings.PreviewAfterLeaving(club, leaving, teams, GlobalValues.CurrentDate);
        return Marshal.ReadInt32(IL2CPP.il2cpp_object_unbox(pair.Pointer), sizeof(int)); // The points come first.
    }

    /// <summary>
    /// The first day on which the contracts that have ended by then break the core, everyone who has left by then, and those of them who are in the
    /// core. Null if there is no such day, or the core is broken already.
    /// </summary>
    private static (DateTime Day, Il2CppSystem.Collections.Generic.HashSet<string> Leaving, List<DataPlayer> Named)? Risk(DataTeam club)
    {
        var leaving = new Il2CppSystem.Collections.Generic.HashSet<string>();
        var ids = leaving.Cast<Il2CppSystem.Collections.Generic.IEnumerable<string>>();
        if (StandingsCore.BreaksCore(club, ids)) return null;

        // Whoever has an agreed deal that keeps them here doesn't count.
        var staying = DataOffers.ContractTransfers.Snapshot()
            .Where(d => d._isActiveNegolations && PlusContracts.ClubOf(MemberContract.ResolveDestinationTeamId(d)) == club.Id)
            .Select(d => d.UserId).ToHashSet();
        var players = club.GetAllPlayers().Snapshot().Where(p => p?.Contract is { IsContract: true } && !staying.Contains(p.Id))
            .Select(p => (Player: p, End: LoanWatch.DateOf(p.Contract.EndDate))).ToList();

        foreach (var ending in players.GroupBy(p => p.End).OrderBy(g => g.Key))
        {
            foreach (var (player, _) in ending) leaving.Add(player.Id);
            if (!StandingsCore.BreaksCore(club, ids)) continue;

            var everyone = players.Where(p => p.End <= ending.Key).Select(p => p.Player).ToList();
            var core = StandingsCore.CoreBrokenBy(club, leaving.Cast<Il2CppSystem.Collections.Generic.ICollection<string>>())
                ?.Cast<Il2CppSystem.Collections.Generic.ICollection<string>>();
            var named = core == null ? everyone : everyone.Where(p => core.Contains(p.Id)).ToList();
            return (ending.Key, leaving, named.Count > 0 ? named : everyone);
        }
        return null;
    }

    /// <summary>A button for each of them who is still here, with the day their contract ends beside it.</summary>
    private static void DrawCard(Panel panel, EmailCard card)
    {
        if (!PlusContracts.IsActive) return;
        foreach (var id in card.Data.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (DataPlayers.Get(id) is not { Contract: { IsContract: true } contract } player || PlusContracts.ClubOf(player.TeamId) != GlobalValues.TeamId) continue;
            var end = LoanWatch.DateOf(contract.EndDate);
            panel.Box(54f, box =>
            {
                var button = NativeUi.Button(box, T("NEW CONTRACT"), () => Offer(player), ButtonColor.Green).Place(4f, 5f, 260f, 44f);
                if (!GamePages.IsCovered() && ContractWindow.WhyNot(player, alone: true) is { } reason)
                {
                    button.Enabled = false;
                    button.Tooltip(reason);
                }
                var words = NativeUi.Text(box, T($"{player.Nick}, ends {end:d MMMM yyyy}"), 16f).Place(279f, 0f, box.rect.width - 285f, 54f).Rect.GetComponent<TMP_Text>();
                words.alignment = TextAlignmentOptions.Left;
            });
        }
    }

    private static void Offer(DataPlayer player)
    {
        if (ContractWindow.WhyNot(player, alone: true) is { } now) Messages.Show(now);
        else PopupCreator.Instance.ShowOffer(player);
    }
}
