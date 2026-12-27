using System;
using HarmonyLib;
using UnityEngine;

namespace QualityLib;

/// <summary>
/// Opens a mod's own page where the game would open its roster buyout window: for the button on another club's page, also while a bid for that club
/// waits, and for a button of its own if you add one. Everything that goes wrong leads to the game's window.
/// </summary>
public static class BuyoutPages
{
    private static ModPage? _page;
    private static Func<bool>? _isOn;
    private static OrganizationWindow? _club; // The game asks before it withdraws a bid, and only this page of its can do that.
    private static DataTeam? _failed;
    private static bool _hasButton;
    private static bool _broken; // Since our page or button failed, until the page can be drawn again.
    private static GameObject? _hidden; // The game's button, while ours stands in for it.

    /// <summary>Uses this page for roster buyouts. It is opened for the club that sells.</summary>
    /// <param name="isOn">Asked on each click. With false the game does what it always does.</param>
    public static void Use(ModPage page, Func<bool> isOn)
    {
        (_page, _isOn) = (page, isOn);
        Plugin.Need(Mark("roster buyouts on their own page"), typeof(BuyoutPagePatch));
    }

    /// <summary>
    /// Adds a button for the page of <see cref="Use"/> to the bar at the top, on the page of a club you could buy from and on its Squad page. It
    /// stands in for the game's own button on the club's page, which is hidden while this one is there. It comes and goes with <c>isOn</c>. While a
    /// bid for another club is out, a click says so. Call it once, after <see cref="Use"/>.
    /// </summary>
    public static void AddButton(string caption)
    {
        if (_page is not { } page) throw new InvalidOperationException("Call BuyoutPages.Use first.");
        _hasButton = true;
        foreach (var name in new[] { "organization", "squad" })
            ScreenButtons.Add(new(page.ModId, caption, OpenFromButton, () => !_broken && Club() is { } club && IsOffered(club), name));
    }

    /// <summary>The other club on screen, on its own page or its Squad page.</summary>
    private static DataTeam? Club()
    {
        if (!GamePages.IsOpen) return null;
        var window = MainWindows._instance._currentWindow;
        return window?.TryCast<OrganizationWindow>()?._team ?? window?.TryCast<SquadWindow>()?._team;
    }

    private static RosterBuyoutPageButton StateOf(DataTeam club, out DataTeam? busy)
    {
        var state = RosterBuyout.ButtonFor(club, club.Id == GlobalValues.TeamId, out var seller);
        busy = seller;
        return state;
    }

    private static bool IsOffered(DataTeam club) => Ask.Any(_isOn) && StateOf(club, out _) != RosterBuyoutPageButton.Hidden;

    private static void OpenFromButton()
    {
        if (_page is not { } page || Club() is not { } seller || GamePages.IsCovered()) return;
        if (StateOf(seller, out var busy) == RosterBuyoutPageButton.BusyElsewhere)
        {
            Messages.Show(string.Format(CreatorDataEmails.Emails.RosterBuyoutPendingElsewhere, busy?.Name), 8f);
            return;
        }
        // The page's Withdraw asks through the game's club page, also if that one isn't the page on screen.
        Open(page, MainWindows._instance._organization?.TryCast<OrganizationWindow>(), seller);
    }

    private static void ShowButton()
    {
        if (!_hasButton || !GamePages.IsOpen || GlobalValues.DataTeam == null) return;
        try
        {
            if (MainWindows._instance._currentWindow?.TryCast<OrganizationWindow>() is not { } window || window._team is not { } club
                || window._buyoutBtn is not { } button || button == null) return;
            var theirs = button.gameObject;
            if (!_broken && IsOffered(club))
            {
                if (!theirs.activeSelf) return;
                theirs.SetActive(false);
                _hidden = theirs;
            }
            else if (_hidden != null && _hidden == theirs)
            {
                _hidden = null;
                if (StateOf(club, out _) != RosterBuyoutPageButton.Hidden) theirs.SetActive(true);
            }
        }
        catch (Exception e)
        {
            _broken = true; // Or it would be logged every frame.
            Plugin.Logger.LogError($"Could not show the button for a roster buyout: {e}");
            Ui.Safely("the game's roster buyout button", () => { if (_hidden != null) _hidden.SetActive(true); });
            _hidden = null;
        }
    }

    /// <summary>Asks the game's question before the open bid is withdrawn, as its own button does. Does nothing if there is no bid.</summary>
    public static void AskToWithdraw()
    {
        if (_club is { } club && club != null && RosterBuyout.Pending() is { } offer) club.AskToWithdraw(offer);
    }

    /// <summary>Whether the page has taken over from what the game's button would do.</summary>
    internal static bool TakeOver(OrganizationWindow club)
    {
        if (_page is not { } page) return false;
        try { return !club._buyoutOnOwnTeam && club._team is { } seller && Open(page, club, seller); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not look at the club for a roster buyout: {e}"); return false; }
    }

    private static bool Open(ModPage page, OrganizationWindow? club, DataTeam seller)
    {
        try
        {
            if (!Ask.Any(_isOn) || !GamePages.IsOpen || GamePages.IsCovered()) return false;
            if (RosterBuyout.Pending() is { } offer ? offer.SellerTeamId != seller.Id : !RosterBuyout.CanBid(seller)) return false;
            _club = club;
            page.Open(seller);
            return true;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not open the page for a roster buyout: {e}"); }
        _broken = true;
        Ui.Safely("going back to the game's roster buyout", () => Leave(page));
        return false;
    }

    /// <summary>The page couldn't be drawn. What the game has for it opens instead, once the drawing is over.</summary>
    internal static void Failed(ModPage page)
    {
        if (page == _page) (_failed, _broken) = (page.Team, true);
    }

    internal static void Drawn(ModPage page)
    {
        if (page == _page) _broken = false;
    }

    internal static void Tick()
    {
        ShowButton();
        if (_failed is not { } seller || _page is not { } page || GlobalValues.DataTeam == null) return; // The club's page can't be drawn while a career is closing.
        _failed = null;
        Leave(page);
        Ui.Safely("the game's roster buyout", () =>
        {
            if (RosterBuyout.Pending() is { } offer)
            {
                if (offer.SellerTeamId == seller.Id) AskToWithdraw();
            }
            else if (RosterBuyout.CanBid(seller)) RosterBuyoutWindow.Open(seller);
        });
    }

    internal static void Forget() => (_club, _failed, _broken, _hidden) = (null, null, false, null);

    /// <summary>Back to where the player came from, unless the game has already gone on to another page.</summary>
    private static void Leave(ModPage page)
    {
        if (GamePages.Current != page.Name) return;
        var windows = MainWindows._instance;
        if (windows._historyBack.Count > 0) windows.GoBack();
        else windows.SwitchWindows("home");
    }
}

/// <summary>Only the button on a club's page comes through here. Nothing else opens the game's window.</summary>
[HarmonyPatch(typeof(OrganizationWindow), nameof(OrganizationWindow.OnBuyoutRosterClick))]
internal static class BuyoutPagePatch
{
    private static bool Prefix(OrganizationWindow __instance) => !BuyoutPages.TakeOver(__instance);
}
