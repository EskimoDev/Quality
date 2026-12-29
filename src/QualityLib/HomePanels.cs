using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>Where a panel goes on the Home page. The left and middle columns scroll. The right one has the ranking, which makes room.</summary>
public enum HomeColumn { Left, Middle, Right }

/// <summary>Where a panel is on Home, see <see cref="HomePanels.Placed"/>. The numbers start at 1, as in a saved layout.</summary>
/// <param name="Id">What a saved layout calls it.</param>
/// <param name="Title">Empty for the game's own parts, and for a panel whose mod isn't there.</param>
public sealed record HomePlace(string Id, string Title, int Page, int Column, int Place, HomeSize Size);

/// <summary>One of your own results among the recent ones on an arranged Home, see <see cref="HomePanels.AddResults"/>.</summary>
/// <param name="Name">The event, in bold.</param>
/// <param name="Stage">What kind of match it was, after the name.</param>
/// <param name="One">The first side, such as <see cref="Cell.Flag"/> or <see cref="Cell.Team"/>.</param>
/// <param name="Score">As it is to be read, such as "2 : 1".</param>
/// <param name="OnClick">Runs when the player clicks the row.</param>
/// <param name="Own">Marks the row like one of the club's matches.</param>
public sealed record HomeResult(DateTime Date, string Name, string Stage, Cell One, string Score, Cell Two, Action OnClick, bool Own = false);

/// <summary>Adds panels to the game's Home page, between its own ones and in the same look.</summary>
public static class HomePanels
{
    internal sealed record Entry(string ModId, string Title, HomeColumn Column, Func<bool> IsShown, Action<Panel> Draw, int Order, Func<int>? State = null, Func<bool>? InPlace = null)
    {
        /// <summary>What a saved layout calls the panel, so it must stay the same in every language and version.</summary>
        internal string Id { get; init; } = NameOf(ModId, Title);

        /// <summary>The sizes it can have on an arranged Home, smallest first. The first one is what it gets when it is added.</summary>
        internal IReadOnlyList<HomeSize> Sizes { get; init; } = new[] { HomeSize.Medium, HomeSize.Large };

        /// <summary>Fills the panel for the room of a size. Null means it draws all it has, and a place too small for that scrolls.</summary>
        internal Action<Panel, HomeSize>? DrawSized { get; init; }

        internal static string NameOf(string modId, string id) => $"{modId}.{id}".Replace(',', '-').Replace('=', '-');
    }

    internal static readonly List<Entry> All = new();

    /// <summary>Adds a panel. Call it when your mod loads.</summary>
    /// <param name="isShown">Asked each time Home is drawn, so an option can turn the panel off.</param>
    /// <param name="draw">Fills the panel. Runs when Home opens after a new day, a match or a signing, so it should be quick.</param>
    /// <param name="order">Panels with a lower number come first.</param>
    public static void Add(string modId, string title, HomeColumn column, Func<bool> isShown, Action<Panel> draw, int order = 0)
    {
        Plugin.Need(Mark("panels on the Home page"), typeof(HomePatch));
        All.Add(new(modId, title, column, isShown, draw, order));
    }

    /// <summary>The same for a panel that can also change between days, for example after an answer in Talk.</summary>
    /// <param name="state">Asked each time Home opens while the panel is shown, and with Home open at the end of a day and after a change of a budget or your squads. The panels are drawn again if the number is another one than before.</param>
    public static void Add(string modId, string title, HomeColumn column, Func<bool> isShown, Action<Panel> draw, Func<int> state, int order = 0)
    {
        Plugin.Need(Mark("panels on the Home page"), typeof(HomePatch));
        All.Add(new(modId, title, column, isShown, draw, order, state));
    }

    /// <summary>
    /// Adds a panel to the left column that can take the place of the game's own Organization part, at the top. The lines the game shows
    /// there stay, above and below what you draw. If that doesn't work, the game's part stays and the panel is where its order puts it.
    /// </summary>
    /// <param name="inPlace">Asked each time Home is drawn. False puts the panel between the others, and the game's part back.</param>
    public static void AddInsteadOfOrganization(string modId, string title, Func<bool> isShown, Func<bool> inPlace, Action<Panel> draw, int order = 0)
    {
        Plugin.Need(Mark("panels on the Home page"), typeof(HomePatch));
        All.Add(new(modId, title, HomeColumn.Left, isShown, draw, order, InPlace: inPlace));
    }

    /// <summary>
    /// Adds a panel that fits itself to the room it gets when players arrange Home themselves, see <see cref="Arrange"/>. Otherwise it is
    /// between the others in its column, as with the other ways to add one.
    /// </summary>
    /// <param name="id">A short name in English that never changes. A player's layout is saved with it.</param>
    /// <param name="sizes">The sizes it can have, smallest first. The first one is what it gets when a player adds it.</param>
    /// <param name="isShown">Asked where Home isn't arranged. On an arranged Home the player's layout says which panels are there.</param>
    /// <param name="draw">Fills the panel. With a size, the content must not be higher than <see cref="Room"/> of it. Null means there is no limit.</param>
    public static void Add(string modId, string id, string title, HomeColumn column, HomeSize[] sizes, Func<bool> isShown, Action<Panel, HomeSize?> draw, Func<int>? state = null, int order = 0)
    {
        Plugin.Need(Mark("panels on the Home page"), typeof(HomePatch));
        All.Add(Sized(new(modId, title, column, isShown, panel => draw(panel, null), order, state), id, sizes, draw));
    }

    /// <summary>The same for a panel that can take the place of Organization where Home isn't arranged.</summary>
    public static void AddInsteadOfOrganization(string modId, string id, string title, HomeSize[] sizes, Func<bool> isShown, Func<bool> inPlace, Action<Panel, HomeSize?> draw, int order = 0)
    {
        Plugin.Need(Mark("panels on the Home page"), typeof(HomePatch));
        All.Add(Sized(new(modId, title, HomeColumn.Left, isShown, panel => draw(panel, null), order, InPlace: inPlace), id, sizes, draw));
    }

    private static Entry Sized(Entry entry, string id, HomeSize[] sizes, Action<Panel, HomeSize?> draw) =>
        entry with { Id = Entry.NameOf(entry.ModId, id), Sizes = sizes, DrawSized = (panel, size) => draw(panel, size) };

    /// <summary>How high the content of a panel can be at a size, in the same units as <see cref="Panel.Box"/>. It is always 480 wide.</summary>
    public static float Room(HomeSize size) => (int)size * 200f - 75f;

    internal sealed record Arrangement(string ModId, Func<bool> IsOn, Func<string> Read, Action<string> Save, string Start, Action? TurnOff);
    internal static Arrangement? Arranged { get; set; }

    /// <summary>Whether the panels a player had on Home before find a place on it when they haven't arranged it yet.</summary>
    internal static bool CarryOver { get; set; } = true;

    /// <summary>
    /// Lets players arrange Home. Every panel and every part of the game's own page then has a fixed place, and an edit mode moves them.
    /// Only one mod can do this.
    /// </summary>
    /// <param name="isOn">False leaves Home as the game has it, with the panels between its parts.</param>
    /// <param name="read">The saved layout. Empty until the player has changed something.</param>
    /// <param name="save">Keeps the layout, for example in a setting.</param>
    /// <param name="start">The layout to begin with and to go back to, in the same form as a saved one. The game's own parts are called game.organization, game.featured, game.today, game.results and game.ranking.</param>
    /// <param name="keepShown">Until the player has changed something, panels that are on and not in <paramref name="start"/> go to the second page, and those that are off are left out. False uses <paramref name="start"/> as it is.</param>
    /// <param name="turnOff">Makes <paramref name="isOn"/> false, for a player who wants the game's own page back. Without it, the edit mode doesn't offer that.</param>
    public static void Arrange(string modId, Func<bool> isOn, Func<string> read, Action<string> save, string start, bool keepShown = true, Action? turnOff = null)
    {
        Plugin.Need(Mark("panels on the Home page"), typeof(HomePatch));
        Plugin.Need(Mark("Continue while Home is edited"), typeof(ContinueWhileEditingPatch));
        (Arranged, CarryOver) = (new(modId, isOn, read, save, start, turnOff), keepShown);
    }

    /// <summary>
    /// The panels on Home. On one the player arranged that is the layout in use, also with panels whose mod isn't there now. Otherwise it is
    /// the saved layout, if there is one, and then the other panels that are shown, which have no place: their page and place are 0.
    /// </summary>
    public static IReadOnlyList<HomePlace> Placed
    {
        get
        {
            var isOn = Arranged is { } arranged && arranged.IsOn();
            var places = isOn || !string.IsNullOrWhiteSpace(Arranged?.Read())
                ? HomeGrid.Layout.Spots.Select(s => new HomePlace(s.Id, All.FirstOrDefault(e => e.Id == s.Id)?.Title ?? "", s.Page + 1, s.Column + 1, s.Place + 1, (HomeSize)s.Size)).ToList()
                : new List<HomePlace>();
            if (!isOn) places.AddRange(All.Where(e => places.All(p => p.Id != e.Id) && IsShown(e)).OrderBy(e => e.Order).Select(e => new HomePlace(e.Id, e.Title, 0, (int)e.Column + 1, 0, e.Sizes[0])).ToList());
            return places;
        }
    }

    /// <summary>Whether the columns of an arranged Home scroll. All panels are on page 1 then, and a place is counted from the top of its column.</summary>
    public static bool Scrolls => HomeGrid.Layout.Scrolls;

    internal static (Func<HomeFinal, float> Height, Action<RectTransform, HomeFinal> Draw)? FinalDrawing { get; private set; }

    /// <summary>
    /// Draws the MVP of a tournament below its final, in the final's own place in the recent results of an arranged Home, for every final
    /// there. A click on the final opens the match, and one below it the player. Without this, the game's news about the MVP is above the
    /// results. Only one mod can do this.
    /// </summary>
    /// <param name="height">How much room you need below the final's row, or 0 to leave the row as it is.</param>
    /// <param name="draw">Gets the place with the row in it, which is <see cref="HomeFinal.RowHeight"/> higher than that. Its size is in <c>sizeDelta</c>.</param>
    public static void DrawFinal(Func<HomeFinal, float> height, Action<RectTransform, HomeFinal> draw) => FinalDrawing = (height, draw);

    private static readonly List<(string ModId, Func<IReadOnlyList<HomeResult>> Read)> MoreResults = new();

    /// <summary>
    /// Adds matches the game doesn't know to the recent results of an arranged Home, sorted in by date. Give only those of the last days.
    /// Where Home isn't arranged, the results are the game's own list, and this changes nothing.
    /// </summary>
    /// <param name="results">Asked each time Home opens or is drawn, so it should be quick.</param>
    public static void AddResults(string modId, Func<IReadOnlyList<HomeResult>> results)
    {
        Plugin.Need(Mark("panels on the Home page"), typeof(HomePatch));
        MoreResults.Add((modId, results));
    }

    /// <summary>What the mods add, newest first.</summary>
    internal static List<HomeResult> ReadResults()
    {
        var all = new List<HomeResult>();
        foreach (var (modId, read) in MoreResults)
        {
            try { all.AddRange(read()); }
            catch (Exception e) { Plugin.Logger.LogError($"{modId}: could not read the results for Home: {e}"); }
        }
        return all.OrderByDescending(r => r.Date).ToList();
    }

    /// <summary>True while an arranged Home is on screen and isn't being edited yet, for a button that calls <see cref="Edit"/>.</summary>
    public static bool CanEdit => GamePages.Current == "home" && HomeGrid.Layer != null && !HomeEditor.IsOpen;

    /// <summary>
    /// Lets the player move the panels of an arranged Home, see <see cref="Arrange"/>. Closes the options menu and opens Home first if that
    /// is needed. Does nothing where Home isn't arranged.
    /// </summary>
    public static void Edit()
    {
        ModMenu.Close();
        if (GamePages.Current == "home") HomeEditor.Open();
        else if (GamePages.Open("home")) GamePages.WhenFree("home", HomeEditor.Open);
    }

    private sealed record RankingTab(string ModId, string Caption, Func<bool> IsShown, Func<bool> IsOpen, Action<bool> Open, Action<Panel, float> Draw);
    private static readonly List<RankingTab> RankingTabs = new();
    private static readonly Dictionary<(string ModId, string Caption, float Room), float> LeftOver = new();

    /// <summary>Adds a tab beside the game's own ranking. Your panel then takes the whole place of the ranking while its tab is open.</summary>
    /// <param name="isOpen">Whether your tab is the open one. Keep it where it suits you, such as in a setting.</param>
    /// <param name="open">Called with true when the player opens your tab, and with false when they open another.</param>
    /// <param name="draw">Fills the panel. It is called twice: first with 0, then with the height that is left over, for a graph that uses all the room.</param>
    public static void AddRankingTab(string modId, string caption, Func<bool> isShown, Func<bool> isOpen, Action<bool> open, Action<Panel, float> draw)
    {
        Plugin.Need(Mark("panels on the Home page"), typeof(HomePatch));
        RankingTabs.Add(new(modId, caption, isShown, isOpen, open, draw));
    }

    /// <summary>
    /// Draws the panels again now. They are drawn for each new day, match and signing, so call this after anything else that changes yours,
    /// such as an option.
    /// </summary>
    public static void Refresh()
    {
        if (HomeGrid.IsSaving) return;
        _drawnFor = default;
        if (All.Count > 0 || Arranged != null) DrawIfChanged();
    }

    private static bool _isHeld, _isAsked;

    /// <summary>Makes many changes at once, such as to options that each call <see cref="Refresh"/>. The panels are drawn once, after the last one.</summary>
    public static void RefreshOnce(Action change)
    {
        (_isHeld, _isAsked) = (true, false);
        try { change(); }
        finally
        {
            _isHeld = false;
            if (_isAsked) Ui.Safely("the Home panels", Refresh);
        }
    }

    /// <summary>Saves a layout whose panels are moved without drawing them all. They still are if something else has changed too.</summary>
    internal static void Keep(HomeGrid.Page page, Action save)
    {
        var isRight = StateNow(page, true) == _drawnFor;
        save();
        if (isRight) _drawnFor = StateNow(page, true);
    }

    internal static void DrawIfChanged()
    {
        if (_home != null) Draw(_home);
    }

    internal const string Mark = "QualityPanel";
    internal const string TabMark = "QualityRankingTab";
    private static HomeWindow_rd2? _home;
    private static Image? _frame;

    private static bool _late;
    private static readonly PageSize Size = new();

    static HomePanels() => RecentMatches.Read += () => (_drawnFor, _late) = (default, true);

    internal static void Tick()
    {
        if (_home != null && GamePages.Current == "home")
        {
            if (Size.HasChanged(HomeGrid.Of(_home).Rect)) _late = true;
            if (Size.IsChanging && HomeEditor.IsOpen) HomeEditor.Cancel(); // The places are no longer where the player sees them.
        }
        HomeGrid.Tick();
        HomeEditor.Tick();
        if (!_late || Skips.IsSkipping || HomeEditor.IsDragging) return;
        _late = false;
        if (_home != null && _home.gameObject.activeInHierarchy) Draw(_home);
        else _drawnFor = default;
    }

    /// <summary>After a budget or squad change with Home open. A change during a day waits for <see cref="DayDone"/>.</summary>
    internal static void RefreshIfChanged()
    {
        if (CalendarController.Instance is { IsDayInProgress: false }) DayDone();
    }

    /// <summary>The game fills an open Home while it still works out the day, so what changes after that would only show once the page is opened again.</summary>
    internal static void DayDone()
    {
        if (_home != null && GamePages.Current == "home") Draw(_home);
    }

    // The page is filled again every time it opens, but the panels only change when something has happened.
    private static (IntPtr Page, long Day, int Career, int Changes, bool IsArranged, int State) _drawnFor;

    private static (IntPtr Page, long Day, int Career, int Changes, bool IsArranged, int State) StateNow(HomeGrid.Page page, bool arranged)
    {
        var state = Skips.IsSkipping ? 0 : arranged ? HomeGrid.State(page) : All.Where(e => e.State != null && IsShown(e)).Aggregate(0, (sum, e) => HashCode.Combine(sum, StateOf(e)));
        if (!Skips.IsSkipping && !arranged && All.Any(IsInstead)) state = HashCode.Combine(state, OrganizationState(page.Home));
        if (!Skips.IsSkipping) state = HashCode.Combine(state, RankingTabs.FindIndex(t => Asked(t, t.IsShown) && Asked(t, t.IsOpen)));
        state = HashCode.Combine(state, PageSize.Of(page.Rect)); // The tabs of the ranking and the graph are drawn for one size.
        return (page.Home.Pointer, GlobalValues.CurrentDate.Date.Ticks, GameEvents.Career, GameEvents.Changes, arranged, state);
    }

    internal static void Draw(HomeWindow_rd2 home)
    {
        if (_isHeld)
        {
            (_home, _isAsked) = (home, true);
            return;
        }
        var page = HomeGrid.Of(home);
        var arranged = HomeGrid.Settle(page);
        var now = StateNow(page, arranged);
        if (now == _drawnFor) return;
        _home = home;
        // Nobody can read the page while days fly by, and drawing it takes as long as part of a day. Tick does it when the skip has ended.
        if (Skips.IsSkipping) { _late = true; return; }
        if (!arranged) Clear(page);
        (_home, _drawnFor) = (home, now);
        Ui.Font ??= home.taskTxt.font;
        if (home.ranks.Concat(home.additionalRanks).FirstOrDefault(r => r.highlightOurTeamImg.gameObject.activeSelf)?.highlightOurTeamImg is { } own) (Look.Own, Look.OwnShape) = (own.color, own.sprite);
        if (arranged)
        {
            _frame = Look.IsGame ? page.Frame : null;
            HomeGrid.Draw(page);
            return;
        }

        // Every column is a list of titles and boxes.
        var (left, middle, right, ranking) = (page.Left, page.Middle, page.Right, page.List);
        var shown = All.Where(IsShown).OrderBy(e => e.Order).ToList();
        _frame = null;
        if (Look.IsGame && shown.Count > 0)
        {
            try { _frame = FindFrame(home.orgRt) ?? FindFrame(home.teamRt); }
            catch (Exception e) { Plugin.Logger.LogWarning($"Could not read the Home frame: {e.Message}"); }
        }
        var first = home.orgRt.GetSiblingIndex() + 1;
        if (shown.FirstOrDefault(IsInstead) is { } instead && PutInPlace(instead, home, left, first))
        {
            shown.Remove(instead);
            first++;
        }
        Stack(shown, HomeColumn.Left, left, first);
        Stack(shown, HomeColumn.Middle, middle, home.todayMatchesHolder.GetSiblingIndex() + 1);

        var title = page.Title ?? throw new InvalidOperationException("the title of the ranking isn't there");
        _space ??= (title.anchoredPosition.y, ranking.offsetMax.y);
        var used = 0f;
        foreach (var entry in shown.Where(e => e.Column == HomeColumn.Right)) used += Place(entry, right, 0, used);
        // The ranking starts below them, and keeps its bottom edge.
        title.anchoredPosition = new Vector2(title.anchoredPosition.x, _space.Value.Title - used);
        ranking.offsetMax = new Vector2(ranking.offsetMax.x, _space.Value.List - used);
        DrawRankingTabs(right, title, ranking, ranking.gameObject);
        LayoutRebuilder.MarkLayoutForRebuild(left);
        LayoutRebuilder.MarkLayoutForRebuild(middle);
    }

    private static (float Title, float List)? _space;

    /// <summary>Takes the panels out of the page's columns and gives the game's own parts their room back.</summary>
    internal static void Clear(HomeGrid.Page page)
    {
        _drawnFor = default;
        foreach (var column in page.Columns)
            for (var i = column.childCount - 1; i >= 0; i--)
                if (column.GetChild(i).name is Mark or TabMark) UnityEngine.Object.DestroyImmediate(column.GetChild(i).gameObject);
        // The game's own part comes back first, and only goes again once a panel is in its place.
        ShowHidden();
        if (_space is not { } space || page.Title == null) return;
        page.Title.anchoredPosition = new Vector2(page.Title.anchoredPosition.x, space.Title);
        page.List.offsetMax = new Vector2(page.List.offsetMax.x, space.List);
    }

    internal static void ShowHidden()
    {
        foreach (var part in Hidden) if (part != null) part.SetActive(true);
        Hidden.Clear();
    }

    // Look for the resizable image around the whole squad, excluding alerts and player pictures. One that only cuts off a list isn't a frame.
    internal static Image? FindFrame(RectTransform panel)
    {
        if (panel == null) return null;
        return panel.GetComponentsInChildren<Image>(true).FirstOrDefault(image =>
            image.enabled && image.sprite != null && (image.type is Image.Type.Sliced or Image.Type.Tiled) && image.GetComponent<Mask>() == null &&
            image.sprite.border != Vector4.zero && image.rectTransform.rect.width >= 480f &&
            image.rectTransform.rect.height >= panel.rect.height - 30f);
    }

    internal static bool IsShown(Entry entry)
    {
        try { return entry.IsShown(); }
        catch (Exception e) { Plugin.Logger.LogError($"{entry.ModId}: could not check whether to show {entry.Title}: {e}"); return false; }
    }

    internal static int StateOf(Entry entry)
    {
        try { return entry.State!(); }
        catch (Exception e) { Plugin.Logger.LogError($"{entry.ModId}: could not check whether {entry.Title} has changed: {e}"); return 0; }
    }

    // What is switched off of the game's Organization part: its title and its box.
    private static readonly List<GameObject> Hidden = new();
    private static HomeTeamMember[] _portraits = Array.Empty<HomeTeamMember>();
    private static bool _toldInPlace;

    /// <summary>True while a panel is drawn that takes the place of Organization.</summary>
    internal static bool IsInPlace { get; private set; }

    private static bool IsInstead(Entry entry)
    {
        if (entry.InPlace == null || !IsShown(entry)) return false;
        try { return entry.InPlace(); }
        catch (Exception e) { Plugin.Logger.LogError($"{entry.ModId}: could not check where to show {entry.Title}: {e}"); return false; }
    }

    /// <summary>Another number when the game has filled Organization with something else, also on the same day.</summary>
    private static int OrganizationState(HomeWindow_rd2 home)
    {
        try
        {
            var lines = home.teamAlerts.Snapshot().Aggregate(0, (sum, line) => HashCode.Combine(sum, line.txt.text, line.bg.color));
            return home.orgMembers.Aggregate(lines, (sum, member) => HashCode.Combine(sum, member.playerImg._link, member.frameImg.color, member.frameImg.gameObject.activeSelf));
        }
        catch { return 0; } // PutInPlace runs into the same and logs it.
    }

    /// <summary>The colour around a player's portrait in Organization, or null if it is the white one of a player who is well.</summary>
    internal static Color? RingOf(string id)
    {
        if (!IsInPlace || _portraits.FirstOrDefault(p => p.playerImg._link == id && p.frameImg.gameObject.activeSelf) is not { } portrait) return null;
        var color = portrait.frameImg.color;
        Color.RGBToHSV(color, out _, out var strength, out _);
        return strength > 0.2f ? color : null;
    }

    /// <summary>
    /// Draws a panel where the game has Organization, with copies of the game's lines around it, and hides the game's part. Copies, because
    /// the game destroys its own lines each time it fills the part, and fails if they are already gone.
    /// </summary>
    /// <returns>False if something is missing. Then nothing has changed.</returns>
    private static bool PutInPlace(Entry entry, HomeWindow_rd2 home, Transform left, int index)
    {
        Exception? problem = null;
        try
        {
            var title = TitleOf(home);
            Transform squad = home.teamRt;
            while (squad.parent != home.orgRt) squad = squad.parent ?? throw new InvalidOperationException("the portraits aren't in Organization");
            LayoutRebuilder.ForceRebuildLayoutImmediate(home.orgRt); // New lines get their width here.
            var lines = home.teamAlerts.Snapshot();
            if (lines.Any(line => line.transform.parent != home.orgRt)) throw new InvalidOperationException("the lines aren't in Organization");
            lines = lines.OrderBy(line => line.transform.GetSiblingIndex()).ToList();
            var (at, height) = (squad.GetSiblingIndex(), home.teamAlert_prefab.GetComponent<RectTransform>().rect.height);
            _portraits = home.orgMembers.ToArray();
            IsInPlace = true;
            Place(entry with { Draw = Draw }, left, index, null);
            if (problem == null)
            {
                if (title != null) Hidden.Add(title);
                Hidden.Add(home.orgRt.gameObject);
                foreach (var part in Hidden) part.SetActive(false);
                _toldInPlace = false;
                return true;
            }

            void Draw(Panel panel)
            {
                try
                {
                    foreach (var line in lines.Where(l => l.transform.GetSiblingIndex() < at)) Copy(line, panel, height);
                    entry.Draw(panel);
                    panel.Space();
                    foreach (var line in lines.Where(l => l.transform.GetSiblingIndex() > at)) Copy(line, panel, height);
                }
                catch (Exception e) { problem = e; }
            }
        }
        catch (Exception e) { problem = e; }
        finally { IsInPlace = false; }

        if (left.childCount > index && left.GetChild(index).name == Mark) UnityEngine.Object.DestroyImmediate(left.GetChild(index).gameObject);
        if (!_toldInPlace) Plugin.Logger.LogError($"{entry.ModId}: {entry.Title} can't take the place of Organization on Home, so the game's own part stays: {problem}");
        _toldInPlace = true;
        return false;
    }

    /// <summary>The word above the box, or null if nothing above it has words. Then it is in the box itself.</summary>
    internal static GameObject? TitleOf(HomeWindow_rd2 home)
    {
        for (var i = home.orgRt.GetSiblingIndex() - 1; i >= 0; i--)
        {
            var above = home.orgRt.parent.GetChild(i);
            if (above.GetComponentInChildren<TMP_Text>(true) == null) continue;
            if (home.taskTxt.transform.IsChildOf(above)) throw new InvalidOperationException("the title isn't above Organization");
            return above.gameObject;
        }
        return null;
    }

    /// <summary>The whole line as it is, so its words, colours, sign and any click come along.</summary>
    private static void Copy(HomeTeamAlert line, Panel panel, float height) => panel.Box(height, box =>
    {
        var width = line.GetComponent<RectTransform>().rect.width;
        var copy = UnityEngine.Object.Instantiate(line.gameObject, box, false);
        copy.name = "Line";
        // Letters from a second font are objects of their own. The copy makes them again.
        foreach (var letters in copy.GetComponentsInChildren<TMP_SubMeshUI>(true)) UnityEngine.Object.DestroyImmediate(letters.gameObject);
        Ui.Place(copy.GetComponent<RectTransform>(), 0f, 0f, width > 1f ? Mathf.Min(width, box.sizeDelta.x) : box.sizeDelta.x, height);
    });

    /// <summary>The tabs are level with the game's title, at the other end of its line, so the ranking keeps its height.</summary>
    /// <param name="ranking">Where the panel of an open tab goes.</param>
    /// <param name="list">The game's ranking, which is switched off then.</param>
    /// <returns>What was drawn in place of the ranking, or null if that is still there.</returns>
    internal static (RectTransform Box, RectTransform Content, float Height)? DrawRankingTabs(Transform right, RectTransform title, RectTransform ranking, GameObject list)
    {
        var shown = RankingTabs.Where(t => Asked(t, t.IsShown)).ToList();
        if (shown.Count == 0) return null;
        try
        {
            var open = shown.FindIndex(t => Asked(t, t.IsOpen));
            var bar = Ui.Empty(right, TabMark);
            var tabs = NativeUi.Tabs(bar, shown.Select(t => Translations.Of(t.ModId).Text(t.Caption)).Prepend(T("Ranking")).ToList(), open + 1, at =>
            {
                for (var i = 0; i < shown.Count; i++) shown[i].Open(i == at - 1);
                (_drawnFor, _late) = (default, true); // Not now: the tab that was clicked goes with it.
            });
            tabs.Place(0f, 0f);
            bar.pivot = new Vector2(1f, 0.5f);
            bar.sizeDelta = tabs.Rect.sizeDelta;
            var line = right.InverseTransformPoint(title.TransformPoint(title.rect.center)).y;
            var end = right.InverseTransformPoint(ranking.TransformPoint(new Vector3(ranking.rect.xMax, 0f))).x;
            bar.localPosition = new Vector3(end, line);
            // In some languages the title and the tabs are long. Smaller tabs then stay clear of it.
            var words = title.GetComponentsInChildren<Graphic>().Where(part => part.TryCast<TMP_SubMeshUI>() == null).Max(part => // Letters from a second font are a part as wide as the whole line.
                 right.InverseTransformPoint(part.rectTransform.TransformPoint(new Vector3(part.TryCast<TMP_Text>() is { } text ? text.textBounds.max.x : part.rectTransform.rect.xMax, 0f))).x);
            var free = end - words - 14f;
            if (bar.sizeDelta.x > free) bar.localScale = Vector3.one * Mathf.Clamp(free / bar.sizeDelta.x, 0.6f, 1f);
            if (open < 0) return null;

            const float width = 480f, side = 20f;
            var pad = Look.IsGame ? 15f : 10f;
            var box = Ui.Empty(right, TabMark);
            (box.anchorMin, box.anchorMax, box.pivot) = (ranking.anchorMin, ranking.anchorMax, ranking.pivot);
            (box.offsetMin, box.offsetMax) = (ranking.offsetMin, ranking.offsetMax);
            var room = box.rect.size;
            // A graph takes longest to draw, so try the height that was left over in this place last time.
            var place = (shown[open].ModId, shown[open].Caption, room.y);
            var (content, used) = Fill(LeftOver.GetValueOrDefault(place));
            var left = room.y - 2f * pad - used;
            if (left < -1f && LeftOver.Remove(place) || left > 1f)
            {
                if (left < 0f) Again(0f);
                if (room.y - 2f * pad - used is > 1f and var rest)
                {
                    LeftOver[place] = LeftOver.GetValueOrDefault(place) + rest;
                    Again(LeftOver[place]);
                }
            }
            Frame(box, (room.x - width) / 2f - side, 0f, width + 2f * side, room.y);
            if (Look.IsGame) content.SetAsLastSibling();
            list.SetActive(false);
            Hidden.Add(list);
            return (box, content, used);

            void Again(float extra)
            {
                UnityEngine.Object.DestroyImmediate(content.gameObject);
                (content, used) = Fill(extra);
            }

            (RectTransform Content, float Height) Fill(float extra)
            {
                var inner = Ui.Empty(box, "Content");
                var panel = new Panel(inner, width);
                shown[open].Draw(panel, extra);
                Ui.Place(inner, (room.x - width) / 2f, pad, width, panel.ContentHeight);
                return (inner, panel.ContentHeight);
            }
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not draw the tabs beside the ranking on Home, so the game's own part stays: {e}");
            for (var i = right.childCount - 1; i >= 0; i--)
                if (right.GetChild(i).name == TabMark) UnityEngine.Object.DestroyImmediate(right.GetChild(i).gameObject);
            return null;
        }
    }

    private static bool Asked(RankingTab tab, Func<bool> ask)
    {
        try { return ask(); }
        catch (Exception e) { Plugin.Logger.LogError($"{tab.ModId}: could not check the tab {tab.Caption} on Home: {e}"); return false; }
    }

    private static void Stack(List<Entry> shown, HomeColumn column, Transform into, int index)
    {
        foreach (var entry in shown.Where(e => e.Column == column)) Place(entry, into, index++, null);
    }

    /// <summary>Draws one panel. Columns that stack their children need no height; elsewhere it is how far down to start.</summary>
    private static float Place(Entry entry, Transform into, int index, float? down)
    {
        const float width = 480f, title = 50f, side = 20f;
        var pad = Look.IsGame ? 15f : 10f;
        var box = Ui.Empty(into, Mark);
        Ui.Place(box, 0f, 0f, width, title);
        box.SetSiblingIndex(index);

        Heading(box, Translations.Of(entry.ModId).Text(entry.Title), 0f, 21f);
        var content = Ui.Empty(box, "Content");
        var panel = Fill(content, width, entry.ModId, entry.Title, entry.Draw);
        var inside = Look.IsGame ? panel.ContentHeight : panel.Height;
        Ui.Place(content, 0f, title + pad, width, inside);
        var height = title + inside + 2f * pad;
        Frame(box, -side, title, width + 2f * side, height - title);
        if (Look.IsGame) content.SetAsLastSibling();
        box.sizeDelta = new Vector2(width, height);
        if (down is { } y)
        {
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(0.5f, 1f);
            box.anchoredPosition = new Vector2(0f, -y);
        }
        return height;
    }

    /// <summary>The title of a panel, with the game's sign to the left of it.</summary>
    internal static TextMeshProUGUI Heading(RectTransform box, string title, float x, float y)
    {
        var chevron = Ui.Text(box, "»", 24f, Look.Amber);
        chevron.fontStyle = FontStyles.Bold;
        Ui.Place(chevron.rectTransform, x - 20f, y, 20f, 26f);
        var heading = Ui.Text(box, title, 18f, Look.Text, TextAlignmentOptions.Left); // On one line with the other titles, whatever letters they have.
        heading.fontStyle = FontStyles.Bold;
        Ui.Place(heading.rectTransform, x, y, 480f, 30f);
        return heading;
    }

    /// <summary>Lets a panel draw itself. If that fails, only this one says so.</summary>
    internal static Panel Fill(RectTransform content, float width, string modId, string title, Action<Panel> draw)
    {
        var panel = new Panel(content, width);
        try { draw(panel); }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"{modId}: the Home panel {title} failed: {e}");
            panel.Note(T("This panel could not be drawn. The log has the details."));
        }
        return panel;
    }

    /// <summary>The game draws a thin box with brighter corners around each part of the page.</summary>
    internal static void Frame(RectTransform box, float x, float y, float width, float height)
    {
        if (Look.IsGame)
        {
            var frame = Ui.Layer(box, "Frame", _frame != null ? _frame.sprite : Look.PanelFrame, Color.white);
            if (_frame != null) Ui.CopyImage(_frame, frame.GetComponent<Image>());
            Ui.Place(frame, x, y, width, height);
            return;
        }

        const float corner = 12f;
        var faint = Look.Text with { a = 0.03f };
        var bright = Look.Text with { a = 0.14f };
        foreach (var (left, top, wide, tall, color) in new[]
        {
            (0f, 0f, width, 1f, faint), (0f, height, width, 1f, faint), (0f, 0f, 1f, height, faint), (width, 0f, 1f, height, faint),
            (0f, 0f, corner, 2f, bright), (0f, 0f, 2f, corner, bright), (width - corner, 0f, corner, 2f, bright), (width - 1f, 0f, 2f, corner, bright),
            (0f, height - 1f, corner, 2f, bright), (0f, height - corner, 2f, corner, bright), (width - corner, height - 1f, corner, 2f, bright), (width - 1f, height - corner, 2f, corner, bright),
        }) Ui.Place(Ui.Layer(box, "Frame", null!, color), x + left, y + top, wide, tall);
    }
}

[HarmonyPatch(typeof(HomeWindow_rd2), nameof(HomeWindow_rd2.Renew))]
internal static class HomePatch
{
    private static void Postfix(HomeWindow_rd2 __instance)
    {
        try { HomePanels.Draw(__instance); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not add the panels to Home: {e}"); }
    }
}
