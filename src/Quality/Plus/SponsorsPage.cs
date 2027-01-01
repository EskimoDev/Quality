using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using QualityLib;
using UnityEngine;

namespace Quality;

internal enum SponsorTab { Overview, Mine, Offers }

/// <summary>
/// My sponsors and Offers fill the page. On Overview the game keeps the list and all its actions.
/// </summary>
internal static class SponsorsPage
{
    internal const int Usual = 12; // Months, as without an answer.

    private static FilledPart? _part;
    private static SponsorTab _tab = SponsorTab.Mine;
    private static bool _showsGames; // The game's Overview, until another page or one of our tabs opens.
    private static string? _picked, _offer; // Ids of sponsors: whose contract, and whose offer.
    private static SponsorDeal _kind;
    private static int _months = Usual;
    private static float _answered; // When the last offer was.
    private static NativePart? _overview;
    private static readonly PageSize Size = new();
    private static bool _changed;
    private static readonly List<(CanvasGroup Group, float Alpha, bool Interacts, bool Blocks)> Hidden = new();

    internal static void Attach()
    {
        GameParts.Fill(Plugin.Id, GamePart.Sponsors, () => Finances.IsActive && !GlobalValues.IsTutorial && !_showsGames, Draw);
        PageButtons.Add(Plugin.Id, "sponsors", T("My sponsors"), () => Show(SponsorTab.Mine), NeedsButtons, ButtonColor.Cyan);
        PageButtons.Add(Plugin.Id, "sponsors", T("Offers"), () => Show(SponsorTab.Offers), NeedsButtons, ButtonColor.Cyan);
        try
        {
            var harmony = new Harmony($"{Plugin.Id}.sponsors-page");
            harmony.Patch(AccessTools.Method(typeof(MainWindows), nameof(MainWindows.Show)), new HarmonyMethod(typeof(SponsorsPage), nameof(Opening)));
            harmony.Patch(AccessTools.Method(typeof(ChooseOfSponsors), nameof(ChooseOfSponsors.Sort)), postfix: new HarmonyMethod(typeof(SponsorsPage), nameof(GameTab)));
            foreach (var method in new[] { nameof(ChooseOfSponsors.ChooseSponor), nameof(ChooseOfSponsors.RenewStatus), nameof(ChooseOfSponsors.Init) })
                harmony.Patch(AccessTools.Method(typeof(ChooseOfSponsors), method), postfix: new HarmonyMethod(typeof(SponsorsPage), nameof(Changed)));
            // Don't cover the selection if a hook needed to keep it up to date is missing.
            Frames.Attach(harmony, typeof(SponsorsPage), nameof(Follow));
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not follow the game's Sponsors page. Its Overview has buttons back to the other tabs. {e}"); }
        GameEvents.CareerOpened += () =>
        {
            Restore();
            (_part, _tab, _showsGames, _picked, _offer, _kind, _months) = (null, SponsorTab.Mine, false, null, null, SponsorDeal.Safe, Usual);
        };
    }

    private static bool IsOnOverview() => _showsGames && Finances.IsActive && !GlobalValues.IsTutorial;
    private static bool NeedsButtons() => Finances.IsActive && !GlobalValues.IsTutorial && _part?.IsOpen != true && _overview?.Exists != true;

    private static void Changed() => _changed = _showsGames;

    // Wait until GameParts has given the page back. Selection, status and the end of a day can all arrive in the same frame.
    private static void Follow()
    {
        if (!_changed && _overview == null) return;
        try
        {
            if (!IsOnOverview() || GamePages.Current != "sponsors")
            {
                if (_overview != null) Finances.ForgetPreview();
                Restore();
                Changed(); // The pages can come back after a match without another selection.
                return;
            }
            if (_part?.IsOpen == true) return;
            var window = MainWindows._instance._sponsors.GetComponent<RectTransform>();
            if (Size.HasChanged(window, _changed)) _changed = true;
            if (!_changed) return;
            Restore();
            DrawOverview(window);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not draw the sponsor. Keeping the game's Overview. {e}");
            Restore();
        }
    }

    private static void DrawOverview(RectTransform window)
    {
        var page = MainWindows._instance._sponsors.Cast<SponsorsWindow>();
        var chooser = page._overview._sponsors;
        var sights = Finances.Sights();
        var bounds = PageSize.Room(window) ?? new Rect(Vector2.zero, window.rect.size);
        var size = PageSize.FullPage;
        _overview = NativeUi.Box(window, Color.clear);
        var box = _overview.Place(bounds.x, bounds.y, size.x, size.y).Rect;
        box.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().ignoreLayout = true;
        box.localScale = PageSize.Scale(bounds.size, size);
        box.name = "Quality overview";
        Tabs(box, SponsorTab.Overview, sights.Count(s => s.Asks != SponsorQuestion.None));
        SponsorDetails.Draw(box, chooser, sights);
        foreach (var button in page._topMenu._topbuttons.Snapshot()) Hide(button.gameObject);
        if (chooser._currentSponsor != null)
        {
            Hide(chooser.infoGo);
            Hide(chooser._offerBtn);
            Hide(chooser._fireBtn);
        }
    }

    private static void Hide(GameObject part)
    {
        var group = part.GetComponent<CanvasGroup>() ?? part.AddComponent<CanvasGroup>();
        Hidden.Add((group, group.alpha, group.interactable, group.blocksRaycasts));
        (group.alpha, group.interactable, group.blocksRaycasts) = (0f, false, false);
    }

    private static void Restore()
    {
        _changed = false;
        foreach (var (group, alpha, interacts, blocks) in Hidden)
            if (group != null) (group.alpha, group.interactable, group.blocksRaycasts) = (alpha, interacts, blocks);
        Hidden.Clear();
        _overview?.Remove();
        _overview = null;
    }

    /// <summary>After an answer, wherever it was given.</summary>
    internal static void Renew()
    {
        Finances.ForgetPreview();
        Changed();
        if (_part?.IsOpen == true) _part.Refresh();
    }

    /// <summary>After the option has changed.</summary>
    internal static void Switched()
    {
        Finances.ForgetPreview();
        if (!Finances.IsActive)
        {
            Restore();
            SponsorCards.CloseContract();
            _showsGames = false;
            SponsorShirt.GiveBack(onPage: _part?.IsOpen == true);
        }
        else if (GamePages.Current == "sponsors" && _part?.IsOpen != true)
            Show(SponsorTab.Overview);
        GameParts.Refresh();
    }

    private static void Opening(Windows __0)
    {
        try
        {
            if (MainWindows._instance is not { } windows) return;
            if (_showsGames) Finances.ForgetPreview();
            if (__0 == windows._sponsors) { Changed(); return; }
            Restore();
            _showsGames = false;
            SponsorShirt.GiveBack(onPage: false);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not follow which page opens. {e}"); }
    }

    /// <summary>The game's own tab My sponsors leads to ours.</summary>
    private static void GameTab(bool __0)
    {
        try
        {
            if (__0 && IsOnOverview()) Show(SponsorTab.Mine);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not open My sponsors. {e}"); }
    }

    internal static void Show(SponsorTab tab)
    {
        Finances.ForgetPreview();
        Restore();
        _showsGames = tab == SponsorTab.Overview;
        Changed();
        if (!_showsGames) _tab = tab;
        else
        {
            // The game may still be on its own tab My sponsors.
            if (MainWindows._instance._sponsors.TryCast<SponsorsWindow>() is { } page && page._overview._sponsors._onlyMySponsors) page._topMenu._topbuttons[0].onClick.Invoke();
            SponsorShirt.GiveBack(onPage: true);
        }
        GameParts.Refresh();
    }

    /// <summary>Opens the deals of one sponsor from anywhere in the career.</summary>
    internal static void OpenOffer(string sponsor)
    {
        PickOffer(sponsor);
        Show(SponsorTab.Offers);
        if (GamePages.Current != "sponsors") GamePages.Open("sponsors");
    }

    private static void PickOffer(string? sponsor)
    {
        if (_offer != sponsor) (_kind, _months) = (SponsorDeal.Safe, Usual);
        _offer = sponsor;
    }

    private static void Tabs(Transform box, SponsorTab tab, int count) =>
        NativeUi.Tabs(box, new[] { T("Overview"), T("My sponsors"), count > 0 ? T($"Offers ({count})") : T("Offers") }, (int)tab, to => Show((SponsorTab)to)).Place(0f, 0f);

    private static void Draw(FilledPart part, Panel panel) => panel.Box(part.Height, box =>
    {
        _part = part;
        var sights = Finances.Sights();
        var offers = sights.Where(s => s.Asks != SponsorQuestion.None).ToList();
        Tabs(box, _tab, offers.Count);
        RectTransform? shirt = null;
        if (_tab == SponsorTab.Offers) DrawOffers(box, sights, offers);
        else
        {
            if (sights.All(s => s.Sponsor.Id != _picked)) _picked = null;
            shirt = SponsorCards.Draw(box, sights, offers, _picked, id =>
            {
                _picked = _picked == id ? null : id;
                part.Refresh();
            });
        }
        part.Work = SponsorShirt.Follow(shirt);
    });

    private static void DrawOffers(RectTransform box, List<SponsorSight> sights, List<SponsorSight> offers)
    {
        if (offers.Count == 0)
        {
            SponsorOffers.DrawNone(box, sights);
            return;
        }
        var offer = offers.Find(o => o.Sponsor.Id == _offer) ?? offers[0];
        PickOffer(offer.Sponsor.Id);
        if (offers.Count > 1)
            TrainingPage.SmallList(box, offers.Select(o => o.Sponsor.Name).ToList(), offers.IndexOf(offer), at =>
            {
                PickOffer(offers[at].Sponsor.Id);
                _part?.Refresh();
            }, 620f, 4f, 230f, 34f).Rect.name = "Offer list";
        SponsorOffers.Draw(box, offer, sights.Count, _kind, _months, (kind, months) =>
        {
            (_kind, _months) = (kind, months);
            _part?.Refresh();
        }, leaves =>
        {
            // The next offer has its buttons in the same place, so the second half of a double click would answer it too.
            if (Time.unscaledTime < _answered + 0.6f) return;
            var isDone = Finances.Choose(offer.Sponsor.Id, offer.Letter, _kind, _months, leaves);
            if (isDone) _answered = Time.unscaledTime;
            if (isDone && offers.Count == 1) Show(SponsorTab.Mine);
            else _part?.Refresh(); // The next one, or it was answered in the email.
        });
    }
}
