using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;

namespace Quality;

/// <summary>One of the tabs. It draws itself into an empty area as large as the page.</summary>
internal interface ITrainingTab
{
    /// <summary>What stands at the right end of the tabs, or nothing.</summary>
    string Count { get; }

    void Draw(RectTransform into);
}

/// <summary>
/// The Training page in place of the game's own: the tabs, what they share, and which player is open. Each tab has a file of its own. A click
/// draws only the parts it changes. Nothing runs while the page is closed.
/// </summary>
internal sealed class TrainingPage
{
    internal enum Tab { Overview, Players, Maps }

    // The game's page is 1617 by 980. The left part ends where its tables do, and the right part starts at the same place on every tab.
    internal const float Wide = 1050f, High = 980f, Right = 1077f, RightWide = 540f, Top = 48f, TickSide = 20f;

    private readonly ConfigEntry<bool> _on;
    private readonly ITrainingTab[] _tabs;
    private FilledPart? _part;
    private RectTransform? _box;
    private NativePart? _body, _count;
    private Tab _tab;
    private bool _isChanging;
    private List<Advice>? _advice;

    /// <summary>The id of the player who is open in Players. It stays when the page is left. Null for the first one.</summary>
    internal string? Player { get; private set; }

    internal TrainingPage(ConfigFile file)
    {
        _on = file.Bind("Training", "TrainingPage", true, "Replaces the game's Training page with one that recommends plans, trains automatically and shows every skill of a player at once.");
        _tabs = new ITrainingTab[] { new TrainingOverview(this), new TrainingPlayers(this), new TrainingMaps(this) };
        // The tutorial points at things on the game's own page.
        GameParts.Fill(Plugin.Id, GamePart.Training, () => _on.Value && !GlobalValues.IsTutorial, Draw);
        file.SettingChanged += (_, changed) => { if (!_isChanging && changed.ChangedSetting.Definition.Section == "Training") GameParts.Refresh(); };
        GameEvents.CareerOpened += () => (_tab, Player, _advice, _part, _box, _body, _count) = (Tab.Overview, null, null, null, null, null, null);
        GameEvents.Left += _ => _part?.Refresh(); // Unlike a signing, this doesn't draw the page again by itself.
    }

    internal void AddRow() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Training"))
        .Toggle(T("New Training page"), _on, T("Recommends plans and says why, keeps them up to date by itself if you want, and shows all skills of a player side by side. Turn it off to get the game's own page back."))
        .EnumChoice(T("Training forecast"), TrainingAuto.Forecast, f => f == ForecastStyle.Words ? T("Words") : T("Exact numbers"),
            T("How the Training page shows what a month brings. Exact numbers also give away how much a player can still grow, which the game keeps secret."))
        // The automatic training goes on without the page, so this has to switch it off.
        .Resets(TrainingAuto.Settings).OnReset(TrainingAuto.ResetMaps);

    private void Draw(FilledPart part, Panel panel) => panel.Box(High, box =>
    {
        (_part, _box, _advice) = (part, box, null);
        if (part.AskedFor is { } asked) _tab = asked == StaffRole.Analyst ? Tab.Maps : Tab.Players;
        NativeUi.Tabs(box, new[] { T("Overview"), T("Players"), T("Maps") }, (int)_tab, to => Open((Tab)to)).Place(0f, 2f);
        DrawBody();
    });

    /// <summary>Changes the tab, and the player who is open in Players if there is one.</summary>
    internal void Open(Tab tab, DataPlayer? player = null)
    {
        if (player != null) Player = player.Id;
        var isOther = _tab != tab;
        _tab = tab;
        if (player != null && isOther) _part?.Refresh(); // For the line below the open tab, too.
        else if (_box != null) DrawBody();
    }

    internal void Choose(DataPlayer player) => Player = player.Id;

    private void DrawBody()
    {
        _body?.Remove();
        _body = Fill(_box!, Color.clear, 0f, 0f, Right + RightWide, High);
        _body.Rect.name = $"Training {_tab}";
        _advice = null;
        _tabs[(int)_tab].Draw(_body.Rect);
        DrawCount();
    }

    /// <summary>Shows the count beside the tabs again.</summary>
    internal void DrawCount()
    {
        _count?.Remove();
        _count = _box != null && _tabs[(int)_tab].Count is { Length: > 0 } text ? OneLine(_box, text, 17f, Muted, Wide - 380f, 2f, 380f, 40f, TextAlignmentOptions.MidlineRight, least: Least) : null;
    }

    /// <summary>Changes a setting from the page itself, which then draws only what is different.</summary>
    internal void Change(Action change)
    {
        _isChanging = true;
        try { change(); }
        finally { _isChanging = false; }
    }

    private const float Pause = 0.3f;
    private float _free; // When the next of these clicks counts.

    /// <summary>
    /// For a click after which something else can lie under the mouse, such as APPLY. The second half of a double click would hit that, so for a
    /// moment none of these clicks counts. The moment starts once everything is drawn, however long that takes.
    /// </summary>
    /// <param name="ignored">Runs for a click that doesn't count, for a tick box that shows it already.</param>
    internal void Once(Action change, Action? ignored = null)
    {
        if (Time.realtimeSinceStartup < _free) { ignored?.Invoke(); return; }
        try { change(); }
        finally { _free = Time.realtimeSinceStartup + Pause; }
    }

    // Recommendations, worked out once until something changes

    internal List<Advice> Recommended => _advice ??= TrainingAdvice.All();

    /// <summary>Works everything out again, for example after APPLY ALL.</summary>
    internal void Forget() => _advice = null;

    /// <summary>Works out one player again. The others can't have changed.</summary>
    internal void Forget(DataPlayer player)
    {
        if (_advice == null) return;
        _advice.RemoveAll(a => a.Player?.Id == player.Id && a.Absence == null);
        _advice.AddRange(TrainingAdvice.Of(player));
    }

    /// <summary>Everyone who can train, in the order they are shown.</summary>
    internal static (List<DataPlayer> Starters, List<DataPlayer> Bench, List<DataPlayer> Academy) Squad()
    {
        static List<DataPlayer> Known(IEnumerable<DataPlayer> players) => players.Where(p => p?.Attributes != null).GroupBy(p => p.Id).Select(g => g.First()).ToList();
        if (GlobalValues.DataTeam is not { } team) return (new(), new(), new());
        var starters = Known(team.GetMainSquadPlayers().Snapshot());
        var bench = Known(team.GetAllPlayers().Snapshot()).Where(p => starters.All(s => s.Id != p.Id)).ToList();
        var academy = Known(team.GetAllPlayersAndAcademy().Snapshot()).Where(p => starters.Concat(bench).All(s => s.Id != p.Id)).ToList();
        return (starters, bench, academy);
    }

    // Colours

    internal static readonly Color Good = Hex(0x21dc3c), Mid = Hex(0xffc21a), Bad = Hex(0xff5a36), Orange = Hex(0xffa62b), Some = Hex(0xe0a94e), Ink = Hex(0xd0d3d9), Muted = Hex(0x9298a2),
        Off = Hex(0x7d838e), Small = Hex(0xa4a9b2), Slow = Hex(0x8cc096), Strip = new(1f, 1f, 1f, 0.06f), Dim = new(0.047f, 0.059f, 0.086f, 0.19f);

    internal static Color InkOf(double value) => value >= 15 ? Good : value >= 7 ? Mid : Bad;
    internal static Color InkOfChange(double change) => change >= 0.005 ? Good : change <= -0.005 ? Bad : Small;
    internal static string Tag(Color color) => $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>";

    // Words

    internal static bool InWords => TrainingAuto.Forecast.Value == ForecastStyle.Words;

    /// <summary>As the game's own pages write it.</summary>
    internal static string NameOf(AttributeType skill) => AttributesDictionary.GetName(skill);

    internal static string RoleOf(DataPlayer player) => RatingEngine.ResolveRole(player) switch
    {
        RatingEngine.EffectiveRole.IGL => T("IGL"), RatingEngine.EffectiveRole.AWPer => T("AWPer"), RatingEngine.EffectiveRole.Entry => T("Entry"), RatingEngine.EffectiveRole.Lurker => T("Lurker"),
        RatingEngine.EffectiveRole.Support => T("Support"), RatingEngine.EffectiveRole.SecondAWPer => T("Second AWPer"), RatingEngine.EffectiveRole.Rifler => T("Rifler"), _ => T("No role yet"),
    };

    /// <summary>The role after "for".</summary>
    private static string ForRole(DataPlayer player) => RatingEngine.ResolveRole(player) switch
    {
        RatingEngine.EffectiveRole.IGL => T("an IGL"), RatingEngine.EffectiveRole.AWPer => T("an AWPer"), RatingEngine.EffectiveRole.Entry => T("an entry player"), RatingEngine.EffectiveRole.Lurker => T("a lurker"),
        RatingEngine.EffectiveRole.Support => T("a support player"), RatingEngine.EffectiveRole.SecondAWPer => T("a second AWPer"), RatingEngine.EffectiveRole.Rifler => T("a rifler"), _ => T("this player"),
    };

    internal static string NameOf(StaffRole role) => role switch { StaffRole.Coach => T("Coach"), StaffRole.Psychologist => T("Psychologist"), _ => T("Physiotherapist") };

    /// <summary>What this trainer works on, as a title.</summary>
    internal static string KindOf(StaffRole role) => role switch { StaffRole.Coach => T("Technical"), StaffRole.Psychologist => T("Mental"), _ => T("Physical") };

    /// <summary>The same inside a sentence.</summary>
    internal static string InSentence(StaffRole role) => role switch { StaffRole.Coach => T("technical"), StaffRole.Psychologist => T("mental"), _ => T("physical") };

    internal static string NameOf(TrainingGoal goal) => goal switch { TrainingGoal.AllRound => T("All-round"), TrainingGoal.LongCareer => T("Long career"), TrainingGoal.Hold => T("Hold"), _ => T("Best for role") };

    internal static string NameOf(TrainerRule rule) => rule switch { TrainerRule.Weakest => T("Weakest skills"), TrainerRule.BestForRole => T("Best for the role"), _ => T("Fill empty plans") };

    /// <summary>What a rule does to plans the player made. Shown over the list of rules.</summary>
    internal static string EffectOf(TrainerRule rule) => rule switch
    {
        TrainerRule.Weakest => T("Always the three weakest skills, also in your own plans."), TrainerRule.BestForRole => T("Always what is best for the role or the goal, also in your own plans."),
        _ => T("Fills empty places, also in your own plans. The skills you chose stay."),
    };

    internal static string NameOf(MapRule rule) => rule switch { MapRule.MyPicks => T("For my picks"), MapRule.Lowest => T("Lowest maps"), _ => T("Selected maps") };

    /// <summary>Someone's full name, or what they are called instead.</summary>
    internal static string FullName(DataUser person) => $"{person.Name} {person.Surname}".Trim() is { Length: > 0 } name ? name : person.Nick ?? "";

    /// <summary>For example "Injured until 16 Feb".</summary>
    internal static string About(Absence absence) => (absence.Reason, absence.Until) switch
    {
        (AbsenceReason.Injured, { } until) => T($"Injured until {until:d MMM}"),
        (AbsenceReason.Sick, { } until) => T($"Ill until {until:d MMM}"),
        (AbsenceReason.Vacation, { } until) => T($"On vacation until {until:d MMM}"),
        (AbsenceReason.Event, { } until) => T($"At an event until {until:d MMM}"),
        (AbsenceReason.Injured, _) => T("Injured"),
        (AbsenceReason.Sick, _) => T("Ill"),
        (AbsenceReason.Vacation, _) => T("On vacation"),
        (AbsenceReason.Event, _) => T("At an event"),
        _ => T("Morale too low"),
    };

    private static string Both(IReadOnlyList<AttributeType> skills)
    {
        var names = skills.Select(s => NameOf(s)).ToList();
        if (names.Count == 0) return "";
        return names.Count == 1 ? names[0] : T($"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}");
    }

    private static string Strong(string text) => $"<b><color=#ffffff>{text}</color></b>";

    /// <summary>One recommendation in a sentence. It never says more than the player wants to know about the hidden numbers.</summary>
    /// <param name="isOpen">The words for the plan of a player who is open, without naming what comes and goes again.</param>
    internal static string Sentence(Advice advice, bool isOpen = false)
    {
        if (advice.Absence is { } absence)
        {
            var (lead, days) = (About(absence), absence.Until is { } until ? Math.Max(1, (until.Date - Home.Today.Date).Days) : 0);
            if (advice.Trainer is { } away)
            {
                var kind = InSentence(away);
                return days == 0 ? T($"{lead}: {kind} plans rest.") : T(days, $"{lead}: {kind} plans rest for 1 day.", $"{lead}: {kind} plans rest for {days} days.");
            }
            return days == 0 ? T($"{lead}: every plan rests.") : T(days, $"{lead}: every plan rests for 1 day.", $"{lead}: every plan rests for {days} days.");
        }

        var (player, role) = (advice.Player!, advice.Trainer!.Value);
        var (come, leave, count) = (Strong(Both(advice.In)), Both(advice.Out), advice.In.Count);
        var (what, forRole, goal) = (InSentence(role), ForRole(player), TrainingAdvice.GoalOf(player));
        // Whole sentences with one reason each. The number is that of the skills the verb is about.
        switch (advice.Kind)
        {
            case AdviceKind.NoPlan:
                return T(count, $"No {what} plan yet: {come} fits best.", $"No {what} plan yet: {come} fit best.");
            case AdviceKind.EmptySlot:
                return T(count, $"Empty {what} slot: {come} fits best.", $"Empty {what} slots: {come} fit best.");
            case AdviceKind.NewRole:
                return isOpen ? T("The plan is from before the new role.") : T($"New role, old plan: {come} instead of {leave}.");
        }

        if (advice.Protects)
        {
            var (spared, many) = (Both(advice.About), advice.About.Count);
            return isOpen ? T(many, $"{spared} declines more slowly then.", $"{spared} decline more slowly then.") : T(many, $"{come}: {spared} declines more slowly then.", $"{come}: {spared} decline more slowly then.");
        }
        if (advice.Kind == AdviceKind.SkillIsFull)
        {
            var skills = advice.Out.Where(s => player.Attributes.GetValue(s) >= TrainingAdvice.Full).ToList();
            var full = Both(skills);
            return isOpen ? T(skills.Count, $"{full} is full at 20.", $"{full} are full at 20.") : T(skills.Count, $"{come}: {full} is full at 20.", $"{come}: {full} are full at 20.");
        }
        if (goal != TrainingGoal.BestForRole)
        {
            var name = NameOf(goal);
            return isOpen ? T(count, $"It fits the goal {name} better.", $"They fit the goal {name} better.") : T(count, $"{come} fits the goal {name} better than {leave}.", $"{come} fit the goal {name} better than {leave}.");
        }
        var most = Training.Roles.SelectMany(r => Training.SkillsFor(r)).Max(s => Training.WeightFor(player, s));
        var (gained, lost) = (advice.In.Average(s => Training.WeightFor(player, s)), advice.Out.Average(s => Training.WeightFor(player, s)));
        if (count == 1 && gained >= most) return isOpen ? T($"It counts most for {forRole}.") : T($"{come} instead of {leave}: it counts most for {forRole}.");
        if (gained > lost) return isOpen ? T(count, $"It counts more for {forRole}.", $"They count more for {forRole}.") : T(count, $"{come} counts more for {forRole} than {leave}.", $"{come} count more for {forRole} than {leave}.");
        if (advice.In.Contains(AttributeType.Productivity))
        {
            var productivity = NameOf(AttributeType.Productivity);
            return isOpen ? T($"{productivity} speeds up all training.") : T($"{come} instead of {leave}: {productivity} speeds up all training.");
        }
        return isOpen ? T("Better over the next half year.") : T($"{come} instead of {leave}: better over the next half year.");
    }

    /// <summary>What a trainer's automatic did last, or when it starts.</summary>
    internal static (string Text, Color Ink) LastChange(TrainingAuto.Trainer auto)
    {
        if (DataStaffs.GetMyStaffByRole(auto.Role) is not { } trainer) return (T("nobody"), Off);
        if (Training.AbsenceOf(trainer) is { } absence) return (absence.Until is { } until ? T($"away until {until:d MMM}") : T("away"), Bad);
        return LastChange(auto.On.Value, TrainingAuto.NoteOf(auto.Role), maps: false);
    }

    internal static (string Text, Color Ink) LastChange(bool on, AutoNote note, bool maps)
    {
        if (on && note.Ran == null) return (T("from tomorrow"), Ink);
        if (note.Changed is not { } day) return ("-", Off);
        return (maps ? T(note.Count, $"{day:d MMM}, 1 map", $"{day:d MMM}, {note.Count} maps") : T(note.Count, $"{day:d MMM}, 1 plan", $"{day:d MMM}, {note.Count} plans"), Ink);
    }

    // Parts that several tabs have

    /// <summary>A table of the game's for rows with parts of our own, and where its columns are. One column can have no width and gets what is left.</summary>
    internal sealed class RowTable
    {
        private readonly float[] _starts, _widths;

        internal RowTable(Transform into, float x, float y, float width, float title, float row, int framed, params (string Title, float Width, bool Centred)[] columns)
        {
            Table = NativeUi.Table(into, width, columns.Select(c => new Column(c.Title, c.Width, Right: c.Centred)).ToArray(), new TableOptions { TitleHeight = title, RowHeight = row, FramedRows = framed }).Place(x, y);
            var free = width - 20f - columns.Sum(c => c.Width);
            (_starts, _widths) = (new float[columns.Length], columns.Select(c => c.Width > 0f ? c.Width : free).ToArray());
            for (var (i, at) = (0, 10f); i < columns.Length; at += _widths[i++]) _starts[i] = at;
            for (var i = 0; i < columns.Length; i++)
            {
                if (Table.Title(i) is not { } part) continue;
                // In a long language the letters of a title get smaller, but stay readable.
                var words = part.Rect.GetComponent<TMP_Text>();
                var wide = words.GetPreferredValues(words.text.ToUpperInvariant(), 10000f, 0f).x;
                (words.enableAutoSizing, words.overflowMode) = (false, TextOverflowModes.Ellipsis);
                if (wide > _widths[i]) words.fontSize = Mathf.Max(Least, Mathf.Floor(words.fontSize * _widths[i] / wide));
            }
        }

        internal NativeTable Table { get; }
        internal float X(int column) => _starts[column];
        internal float Width(int column) => _widths[column];
    }

    /// <summary>Words that wrap, get smaller down to 13 if they have to, and stand in the middle of their height.</summary>
    internal static NativeText Lines(Transform into, string text, float size, Color color, float x, float y, float width, float height)
    {
        var part = Label(into, text, size, color);
        var words = Tmp(part);
        while (words.fontSize > Least && HeightOf(part, width) > height) words.fontSize = Mathf.Max(Least, words.fontSize - 1f);
        words.alignment = TextAlignmentOptions.MidlineLeft;
        return part.Place(x, y, width, height);
    }

    /// <summary>What a box on the right says while there is nothing else in it, in the place of its first row.</summary>
    internal static void OnlyRow(Transform box, string text)
    {
        const float row = 40f, pad = 14f;
        Fill(box, Dim, 1f, 1f, RightWide - 2f, row);
        Lines(box, text, 16f, Ink, pad, 1f, RightWide - 2f * pad, row);
    }

    /// <summary>The game's heading with its arrows, and grey words at the other end.</summary>
    /// <returns>Where the heading ends.</returns>
    internal static float Title(Transform into, string text, float x, float y, float width, string end = "")
    {
        var heading = NativeUi.Heading(into, text).Place(x, y);
        var words = heading.Rect.GetComponentsInChildren<TMP_Text>(true).Last();
        var used = 36f + Mathf.Ceil(words.GetPreferredValues(text, 10000f, 0f).x);
        if (end != "") OneLine(into, end, 15f, Muted, x + used + 16f, y, width - used - 16f, 36f, TextAlignmentOptions.MidlineRight, least: Least);
        return x + used;
    }

    /// <summary>How much a skill counts for the role, from 0 to 1, as a thin bar. A dash if it doesn't count.</summary>
    /// <param name="x">Its middle.</param>
    internal static void Bar(Transform into, float share, float x, float y, float height)
    {
        const float width = 84f, thick = 4f;
        if (share <= 0.001f) { Write(into, "-", 16f, Off, x - width / 2f, y, width, height, TextAlignmentOptions.Midline); return; }
        var top = y + (height - thick) / 2f;
        Fill(into, Hex(0x50555f), x - width / 2f, top, width, thick);
        Fill(into, Hex(0xc9cdd4), x - width / 2f, top, width * Mathf.Clamp01(share), thick);
    }

    /// <summary>How much each skill counts for a player, compared with the one that counts most.</summary>
    internal static Func<AttributeType, float> SharesOf(DataPlayer player)
    {
        var most = Training.Roles.SelectMany(role => Training.SkillsFor(role)).Select(s => Training.WeightFor(player, s)).DefaultIfEmpty().Max();
        return skill => most <= 0f ? 0f : Training.WeightFor(player, skill) / most;
    }

    /// <summary>A change in a month, in words or as a number. The words of a column all start at the same edge.</summary>
    /// <param name="below">Small words below it, such as "3 skills".</param>
    /// <param name="plain">In white, for what would only happen if the player ticks something.</param>
    internal static void Month(Transform into, double change, float x, float y, float width, float height, string below = "", bool plain = false)
    {
        var line = below == "" ? height : height / 2f + 3f;
        var tall = below == "" ? 0f : 14f;
        if (InWords)
        {
            var pace = TrainingAdvice.PaceOf(change);
            var room = Mathf.Min(PaceWidth(into), width - 6f);
            var left = x + (width - room) / 2f;
            var ink = pace switch { Pace.Fast or Pace.Steady => Good, Pace.Slow => Slow, Pace.Holds => Small, _ => Bad };
            var word = OneLine(into, TrainingAdvice.NameOf(pace), 16f, plain && pace < Pace.Falls ? Ink : ink, left, y, room, line, bold: pace is Pace.Fast or Pace.FallsFast, least: Least);
            if (below == "") word.Tooltip(Limits(pace));
            else OneLine(into, below, 14f, Small, left, y + line - 4f, width - (left - x), tall + 6f, least: Least);
            return;
        }
        var text = Math.Abs(change) < 0.005 ? T("holds") : T($"{change:+0.00;-0.00}");
        OneLine(into, text, 16f, plain ? Ink : InkOfChange(change), x, y, width, line, TextAlignmentOptions.Midline, least: Least);
        if (below != "") OneLine(into, below, 14f, Small, x, y + line - 4f, width, tall + 6f, TextAlignmentOptions.Midline, least: Least);
    }

    private static string Limits(Pace pace) => pace switch
    {
        Pace.Fast => T($"Fast: {0.2:+0.00} or more in a month"), Pace.Steady => T($"Steady: from {0.1:+0.00} in a month"), Pace.Slow => T($"Slow: from {0.02:+0.00} in a month"),
        Pace.Holds => T("Holds: hardly any change in a month"), Pace.Falls => T("Declines: it loses more in a month than it gains"), _ => T($"Declines fast: {-0.025:0.000} or worse in a month"),
    };

    private static (string Language, float Width) _pace;

    /// <summary>As wide as the longest of the words in the player's language.</summary>
    private static float PaceWidth(Transform into)
    {
        if (_pace.Width > 0f && _pace.Language == Translations.Language) return _pace.Width;
        var wide = Enum.GetValues<Pace>().Max(pace =>
        {
            var word = Label(into, TrainingAdvice.NameOf(pace), 16f, Ink, bold: true);
            var width = WidthOf(word);
            word.Remove();
            return width;
        });
        return (_pace = (Translations.Language, wide)).Width;
    }

    /// <summary>
    /// The skills that come and go with a recommendation, with what they are worth and what a month brings before and after. If there are more
    /// than fit, the last line says so.
    /// </summary>
    internal static void DrawSwap(Transform into, string title, Advice advice, float width, float head, float room, float usual)
    {
        const int most = 3;
        const float value = 66f, bar = 96f, now = 100f, after = 102f, pad = 14f;
        var name = width - value - bar - now - after;
        DrawTitles(into, head, (title, pad, name - pad, false), (T("Value"), name, value, true), (T("For the role"), name + value, bar, true), (T("Now"), name + value + bar, now, true),
            (T("After"), name + value + bar + now, after, true));
        var (player, role) = (advice.Player!, advice.Trainer!.Value);
        var trainer = DataStaffs.GetMyStaffByRole(role);
        var before = trainer == null ? Array.Empty<AttributeType>() : Training.PlanFor(player, trainer);
        var rows = advice.In.Select(s => (Skill: s, Word: T("in"), Ink: Good)).Concat(advice.Out.Select(s => (s, T("out"), Off))).ToList();
        if (advice.Protects) rows.AddRange(advice.About.Where(s => !advice.In.Contains(s) && !advice.Out.Contains(s)).Select(s => (s, T("protected"), Off)));
        var (shown, more) = (rows.Count > most ? most - 1 : rows.Count, rows.Count > most ? rows.Count - most + 1 : 0);
        var height = Mathf.Min(usual, room / Math.Max(1, shown + (more > 0 ? 1 : 0)));
        var share = SharesOf(player);
        for (var i = 0; i < shown; i++)
        {
            var (skill, word, ink) = rows[i];
            var y = head + i * height;
            if (i % 2 == 0) Fill(into, Dim, 1f, y, width - 2f, height);
            OneLine(into, $"{Strong(NameOf(skill))} {Tag(ink)}{word}</color>", 16f, Ink, pad, y, name - pad, height, least: Least);
            var has = player.Attributes.GetValue(skill);
            OneLine(into, T($"{has:0.00}"), 16f, InkOf(has), name, y, value, height, TextAlignmentOptions.Midline);
            Bar(into, share(skill), name + value + bar / 2f, y, height);
            Month(into, Training.Forecast(player, skill, before).PerMonth, name + value + bar, y, now, height);
            Month(into, Training.Forecast(player, skill, advice.Plan).PerMonth, name + value + bar + now, y, after, height);
        }
        if (more > 0) OneLine(into, T(more, "and 1 more skill", $"and {more} more skills"), 15f, Muted, pad, head + shown * height, width - 2f * pad, height, least: Least);
    }

    /// <summary>The light strip with titles in the game's boxes on the right.</summary>
    internal static void DrawTitles(Transform into, float height, params (string Text, float X, float Width, bool Centred)[] titles)
    {
        Fill(into, Strip, 1f, 1f, titles.Max(t => t.X + t.Width) - 2f, height - 1f);
        foreach (var (text, x, width, centred) in titles)
            if (text != "") OneLine(into, text.ToUpperInvariant(), 14f, Hex(0xdcdfe4), x, 0f, width, height, centred ? TextAlignmentOptions.Midline : TextAlignmentOptions.MidlineLeft, least: Least);
    }

    /// <summary>The photo, name, role and two facts at the top right, as in the Hall of fame, with one button if it does something.</summary>
    internal static NativeButton? DrawWho(Transform into, DataUser person, string role, string first, string second, string button, Action? onClick)
    {
        const float x = Right + 201f, width = RightWide - 201f;
        var tile = Fill(into, Hex(0x0d1117, 0.65f), Right + 4f, Top, 170f, 170f);
        tile.Rect.gameObject.AddComponent<RectMask2D>();
        NativeUi.Portrait(tile.Rect, person).PlaceInMiddle(-6f, 2f, 182f, 182f);
        if (!string.IsNullOrEmpty(person.Country)) NativeUi.Flag(tile.Rect, person.Country).PlaceInMiddle(8f, 8f, 30f, 19f);

        var name = person.TryCast<DataPlayer>() is { } player && !string.IsNullOrEmpty(player.Nick) ? player.Nick : FullName(person);
        var nick = OneLine(into, name, 23f, White, x, 48f, width, 32f, bold: true, least: 15f);
        var used = Mathf.Min(width, WidthOf(nick));
        nick.Place(x, nick.Rect.anchoredPosition.y * -1f, used);
        nick.Clickable(() => { if (person.TryCast<DataStaff>() is { } staff) GamePages.OpenStaff(staff); else if (person.TryCast<DataPlayer>() is { } someone) GamePages.OpenPlayer(someone); });
        if (width - used > 40f) OneLine(into, role, 19f, Hex(0xb8bdc5), x + used + 10f, 48f, width - used - 10f, 32f, least: Least);
        var age = person.BirthDate.Year <= 1 ? FullName(person) : T($"{FullName(person)}, age {person.Age}");
        OneLine(into, age, 16f, Hex(0xc3c7ce), x, 80f, width, 26f, least: Least);
        OneLine(into, first, 16f, Hex(0xc3c7ce), x, 106f, width, 26f, least: Least);
        OneLine(into, second, 16f, Hex(0xc3c7ce), x, 132f, width, 26f, least: Least);
        return onClick == null ? null : SmallButton(into, button, onClick, ButtonColor.Cyan, Right + 200f, 184f, 32f, 16f);
    }

    internal static NativeButton SmallButton(Transform into, string caption, Action onClick, ButtonColor color, float x, float y, float height = 30f, float size = 14f, float? width = null)
    {
        var button = NativeUi.Button(into, caption, onClick, color);
        var words = button.Rect.GetComponentInChildren<TMP_Text>(true);
        words.fontSize = size;
        words.enableAutoSizing = false;
        var needed = Mathf.Ceil(words.GetPreferredValues(caption.ToUpperInvariant(), 1000f, 0f).x) + 28f;
        if (width is { } most && needed > most) words.fontSize = Mathf.Clamp(Mathf.Floor(size * (most - 14f) / (needed - 28f)), Mathf.Min(Least, size), size); // The margins shrink before the letters.
        return button.Place(x, y, width ?? needed, height);
    }

    /// <summary>A small cross that puts something away.</summary>
    internal static NativeText Cross(Transform into, Action onClick, float x, float y, float width, float height)
    {
        var cross = Write(into, "<b>X</b>", 16f, Hex(0xc3c7ce), x, y, width, height, TextAlignmentOptions.Midline);
        cross.Rect.name = "Cross";
        return cross.Clickable(onClick);
    }

    /// <summary>The game's list box in the size of a row.</summary>
    internal static NativeControl<int> SmallList(Transform into, IReadOnlyList<string> choices, int selected, Action<int> onChanged, float x, float y, float width, float height)
    {
        var list = NativeUi.Dropdown(into, choices, selected, onChanged).Place(x, y, width, height);
        if (list.Rect.GetComponent<TMP_Dropdown>() is { } box && box != null && box.captionText != null)
        {
            var words = box.captionText;
            (words.fontSizeMin, words.fontSizeMax, words.enableAutoSizing) = (Least, 15f, true);
            (words.textWrappingMode, words.overflowMode) = (TextWrappingModes.NoWrap, TextOverflowModes.Ellipsis);
        }
        return list;
    }

    /// <summary>Still readable, for a rule that waits until its tick box is on.</summary>
    internal static void Fade(NativePart part, bool isOff) => (part.Rect.GetComponent<CanvasGroup>() ?? part.Rect.gameObject.AddComponent<CanvasGroup>()).alpha = isOff ? 0.6f : 1f;

    // The automatic training, which Overview and Players both show

    internal static IReadOnlyList<string> TrainerRules => Enum.GetValues<TrainerRule>().Select(r => NameOf(r)).ToList();
    internal static IReadOnlyList<string> MapRules => Enum.GetValues<MapRule>().Select(r => NameOf(r)).ToList();

    internal void SetOn(TrainingAuto.Trainer trainer, bool on)
    {
        Change(() => TrainingAuto.SetOn(trainer, on));
        Forget();
    }

    internal void SetRule(TrainingAuto.Trainer trainer, int rule)
    {
        Change(() => trainer.Rule.Value = (TrainerRule)rule);
        Forget();
    }

    /// <summary>The heading of the maps, with the tick box Auto, its rule, and what that rule does. Overview and Maps both have it.</summary>
    /// <param name="width">How far to the right the average is.</param>
    /// <param name="withGain">Also says what a day of practice brings.</param>
    /// <param name="changed">Draws what depends on the maps again.</param>
    internal void DrawMapsTitle(Transform into, float y, float width, bool withGain, Action changed)
    {
        const float large = 28f;
        var (isAuto, rule, canChange) = (TrainingAuto.MapsAreAuto, TrainingAuto.RuleForMaps, MapPractice.CanChange);
        var x = Title(into, T("Maps"), 0f, y, 300f) + 18f;
        var tick = NativeUi.Tick(into, isAuto, v => { SetMaps(v); changed(); }, large, framed: true).Place(x, y + (36f - large) / 2f);
        tick.Rect.name = "Maps Auto";
        x += large + 10f;
        var auto = OneLine(into, T("Auto"), 18f, White, x, y, 100f, 36f, bold: true);
        x += Mathf.Min(100f, WidthOf(auto)) + 14f;
        var list = SmallList(into, MapRules, (int)rule, to => { SetMaps(to); changed(); }, x, y + 3f, 190f, 30f);
        if (canChange) Fade(list, !isAuto);
        else (tick.Enabled, list.Enabled) = (false, false);
        x += 204f;

        var end = DrawAverage(into, width, y);
        var gain = MapPractice.Gain.Total;
        string about;
        if (!canChange) about = T("your main team needs five players before maps can be practised");
        else if (!isAuto) about = withGain ? T($"tick up to three maps to practise; a practised map gains {gain:0.00} a day before its loss") : T("tick up to three maps to practise");
        else about = rule switch
        {
            MapRule.MyPicks => withGain ? T($"your picks first, then the lowest maps; a practised map gains {gain:0.00} a day before its loss") : T("your picks first, then the lowest maps"),
            MapRule.Lowest => withGain ? T($"the three lowest maps are practised each day; a practised map gains {gain:0.00} a day before its loss") : T("the three lowest maps are practised each day"),
            _ => withGain ? T($"tick any maps, the three lowest in the pool are practised each day; a practised map gains {gain:0.00} a day before its loss") : T("tick any maps, the three lowest in the pool are practised each day"),
        };
        Lines(into, about, 15f, Muted, x, y, end - x - 20f, 36f);
    }

    /// <summary>What the white mark on a bar stands for, at the right end of a heading.</summary>
    /// <param name="right">Where it ends.</param>
    /// <returns>Where it starts.</returns>
    internal static float DrawAverage(Transform into, float right, float y)
    {
        var words = OneLine(into, T($"<b><color=#ffffff>|</color></b> your average, {MapPractice.Average:0}%"), 15f, Muted, right - 240f, y, 240f, 36f, TextAlignmentOptions.MidlineRight, least: Least);
        return right - Mathf.Min(240f, WidthOf(words));
    }

    /// <summary>The PICK or BAN of a map, in colour if it is set.</summary>
    /// <param name="width">Null for as wide as the words.</param>
    /// <param name="most">The widest it can be then.</param>
    /// <param name="onClick">Null if it can't be changed.</param>
    /// <returns>Its width.</returns>
    internal static float DrawChoice(Transform into, string text, string name, bool isSet, bool isBan, float x, float y, float? width, float most, float height, float size, Action? onClick)
    {
        var words = Label(into, text.ToUpperInvariant(), size, isSet ? White : Hex(0x8d939d), bold: true);
        var wide = width ?? Mathf.Min(WidthOf(words) + 16f, most);
        if (WidthOf(words) + 8f is var needed && needed > wide) Tmp(words).fontSize = Mathf.Max(Least, Mathf.Floor(size * wide / needed));
        var box = Fill(into, !isSet ? new Color(1f, 1f, 1f, 0.07f) : isBan ? Hex(0xc01822) : Hex(0x168a35), x, y, wide, height);
        box.Rect.name = name;
        words.Rect.SetAsLastSibling();
        (Tmp(words).alignment, Tmp(words).textWrappingMode) = (TextAlignmentOptions.Midline, TextWrappingModes.NoWrap);
        words.Place(x, y, wide, height);
        if (onClick != null) LightUp(box.Clickable(onClick), Fill(box.Rect, Color.white, 0f, 0f, wide, height));
        return wide;
    }

    internal void SetMaps(bool on) =>Change(() => TrainingAuto.SetMapsAuto(on));
    internal void SetMaps(int rule) => Change(() => TrainingAuto.SetMapsRule((MapRule)rule));
}
