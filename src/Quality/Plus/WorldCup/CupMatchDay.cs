using System;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.CupPage;
using static Quality.TrainingPage;

namespace Quality;

internal static class CupMatchDay
{
    // Only the first unplayed round has known opponents. In particular, don't use a half-played table to predict the quarters.
    internal static (int Day, CupTeam Us, CupTeam Them)? Next(CupEdition cup)
    {
        if (cup.Coach == "" || cup.Open || cup.End != CupEnd.Playing) return null;
        for (var day = cup.FirstDay; day <= 8; day++)
        {
            if (day == 5 || cup.Results.Exists(m => m.Day == day)) continue;
            foreach (var (one, two) in cup.Games(day))
            {
                if (one.Country == cup.Coach) return (day, one, two);
                if (two.Country == cup.Coach) return (day, two, one);
            }
            break;
        }
        return null;
    }

    internal static string Fixture(CupEdition cup, int day, CupTeam us)
    {
        var date = cup.DateOf(day);
        var stage = CupOverview.StageOf(cup, new CupSeries { Day = day, One = us.Country });
        var length = day <= 4 ? T("One map") : T("Best of three");
        return T($"{stage}     /     {date:d MMMM yyyy}     /     {length}");
    }

    internal static void ReplyButtons(Transform into, CupEdition cup, float x, float y, float width, float gap)
    {
        var country = cup.Offer;
        NativeUi.Button(into, T("Accept"), () => Reply(true), ButtonColor.Green).Place(x, y, width).Rect.name = "Cup accept";
        NativeUi.Button(into, T("Decline"), () => Reply(false), ButtonColor.Red).Place(x + width + gap, y, width).Rect.name = "Cup decline";

        void Reply(bool yes)
        {
            if (WorldCup.Current == cup && cup.Offer == country && WorldCup.Answer(yes))
                Messages.Show(yes ? T($"You coach {NameOf(cup.Coach)}") : T("Offer declined."));
        }
    }

    internal static void MatchButtons(Transform into, CupEdition cup, DateTime date, float x, float y, float gap)
    {
        if (CupLive.Ready)
        {
            var watch = NativeUi.Button(into, T("Watch and coach"), () => CupLive.Watch(cup, date, cup.Coach), ButtonColor.Green).Place(x, y, 300f);
            watch.Rect.name = "Cup watch";
            watch.Enabled = date == WorldCup.Today && cup.Live == null;
        }
        var calculate = NativeUi.Button(into, T("Calculate the result"), () => WorldCup.Calculate(cup, date), ButtonColor.Blue)
            .Place(x + 300f + gap, y, 300f);
        calculate.Rect.name = "Cup calculate";
        calculate.Enabled = date == WorldCup.Today;
    }

    internal static string Waiting(CupEdition? cup) => cup == null || cup.Coach == "" ? T("You have no national match coming up.")
        : cup.IsMasters ? cup.Open ? T($"You coach {NameOf(cup.Coach)}. The squads lock on {cup.Lock:d MMMM}.") : T("Your Nations Masters is over.")
        : cup.Open ? T($"You coach {NameOf(cup.Coach)}. The draw is on 2 January.") : T("Your World Cup is over.");

    internal static void Draw(Transform into, CupEdition? cup)
    {
        if (cup is { Open: true, Job: CupJob.Offered } && WorldCup.Today < cup.Lock)
        {
            var country = cup.Offer;
            Head(into, T("Match day"), T($"Target: {CupMail.Goal(cup.Goal)}."));
            OneLine(into, CupMail.Question(cup, NameOf(country)), 22f, White, 0f, 80f, PageWide, 60f);
            OneLine(into, CupMail.Terms(cup), 19f, Soft, 0f, 140f, PageWide, 50f);
            ReplyButtons(into, cup, 0f, 210f, 220f, 20f);
            return;
        }
        if (cup == null || Next(cup) is not { } game)
        {
            if (cup != null && CupLive.Ready && WorldCup.Unplayed(cup, WorldCup.Today))
            {
                Others(into, cup, WorldCup.Today);
                return;
            }
            Head(into, T("Match day"), "");
            OneLine(into, Waiting(cup), 22f, Soft, 0f, 80f, PageWide, 60f);
            return;
        }

        var (day, us, them) = game;
        var date = cup.DateOf(day);
        Head(into, EventName(cup.Event), Fixture(cup, day, us));
        Five(us, 0f);
        Five(them, 780f);

        var pool = MapPractice.Pool.Distinct().ToList();
        var training = PanelAt(into, 0f, 356f, PageWide, 122f);
        ColumnAt(training, T("Map training at squad lock"), 18f, 302f, 34f);
        var width = (PageWide - 330f) / pool.Count;
        for (var i = 0; i < pool.Count; i++)
            ColumnAt(training, $"{pool[i]}", 320f + width * i, width, 34f, true);
        Levels(us, 0);
        Levels(them, 1);

        NativeUi.Heading(into, T("National team game plan")).Place(0f, 493f);
        OneLine(into, T("Your club's tactics stay as they are."), 18f, Soft, 650f, 488f, 890f, 48f, TextAlignmentOptions.MidlineRight);
        var captain = PanelAt(into, 0f, 542f, 422f, 204f, T("In-game leader"));
        var players = us.Five.ToList();
        var leader = Math.Max(0, players.FindIndex(p => p.Id == cup.Leader));
        if (DataPlayers.Get(players[leader].Id) is { } player) NativeUi.Portrait(captain, player).Place(12f, 48f, 152f, 152f);
        SmallList(captain, players.Select(p => NickOf(p.Id)).ToList(), leader, i => Change(() => cup.Leader = players[i].Id),
            176f, 76f, 226f, 40f).Rect.name = "Cup leader";
        NativeUi.Badge(captain, T("IGL"), ButtonColor.Cyan).Place(176f, 134f);
        var names = pool.Select(m => $"{m}").Prepend(T("Automatic")).ToList();
        var maps = new[] { cup.Ban, cup.Ban2, cup.Pick, cup.Pick2 };
        for (var side = 0; side < 2; side++)
        {
            var panel = PanelAt(into, 442f + 559f * side, 542f, 539f, 204f, side == 0 ? T("Map bans") : T("Map picks"));
            for (var j = 0; j < 2; j++)
            {
                var slot = side * 2 + j;
                var x = 14f + 261f * j;
                var index = maps[slot] is int map ? pool.IndexOf((MapType)map) : -1;
                if (index >= 0) NativeUi.MapPicture(panel, pool[index], side == 1, 250f, 96f).Place(x, 49f);
                SmallList(panel, names, index + 1, i => Change(() =>
                {
                    int? chosen = i == 0 ? null : (int)pool[i - 1];
                    var other = Array.IndexOf(maps, chosen);
                    if (chosen != null && other >= 0) maps[other] = maps[slot];
                    maps[slot] = chosen;
                    (cup.Ban, cup.Ban2, cup.Pick, cup.Pick2) = (maps[0], maps[1], maps[2], maps[3]);
                }), x, 152f, 250f, 38f).Rect.name = $"Cup map {slot}";
            }
        }
        OneLine(into, T("Style"), 19f, White, 0f, 780f, 110f, 44f);
        SmallList(into, new[] { T("Balanced"), T("Cautious"), T("Aggressive") }, (int)cup.Style,
            i => Change(() => cup.Style = (CupStyle)i), 116f, 780f, 286f, 44f).Rect.name = "Cup style";
        MatchButtons(into, cup, date, 453f, 780f, 34f);
        OneLine(into, T($"Target: {CupMail.Goal(cup.Goal)}."), 18f, Soft, 1100f, 780f, 440f, 44f, TextAlignmentOptions.MidlineRight, least: Least);

        void Change(Action apply)
        {
            if (CalendarController.Instance is { IsDayInProgress: true } || WorldCup.Book?.Current != cup || Next(cup)?.Day != day) return;
            apply();
            Refresh();
        }

        void Levels(CupTeam team, int row)
        {
            var line = RowAt(training, row, 38f + 40f * row, PageWide, 40f);
            CountryAt(line, team, 18f, 0f, 302f, 40f, team == us);
            for (var i = 0; i < pool.Count; i++)
                OneLine(line, T($"{team.Level(pool[i]):0.0}"), 19f, White, 320f + width * i, 0f, width, 40f,
                    TextAlignmentOptions.Midline).Rect.name = "Cup training";
        }

        void Five(CupTeam team, float x)
        {
            var panel = PanelAt(into, x, 76f, 760f, 270f);
            CountryAt(panel, team, 18f, 0f, 700f, 50f, team == us, 26f);
            var i = 0;
            foreach (var p in team.Five)
            {
                var line = RowAt(panel, i, 50f + 43f * i, 760f, 43f);
                line.name = "Cup starter";
                PlayerAt(line, p, 43f, 366f, 742f);
                i++;
            }
        }
    }

    /// <summary>Today's matches while the player has none of their own. They can watch one of them.</summary>
    private static void Others(Transform into, CupEdition cup, DateTime date)
    {
        var day = cup.DayOf(date);
        var length = day <= 4 ? T("One map") : T("Best of three");
        Head(into, T("Match day"), T($"{date:d MMMM yyyy}     /     {length}"));
        OneLine(into, T("Watch one match. The others are calculated when it ends."), 22f, Soft, 0f, 76f, PageWide, 50f);
        var i = 0;
        foreach (var (one, two) in cup.Games(day))
        {
            var row = RowAt(into, i, 140f + 72f * i, PageWide, 72f);
            row.name = "Cup today";
            OneLine(row, CupOverview.StageOf(cup, new CupSeries { Day = day, One = one.Country }), 19f, Soft, 20f, 0f, 240f, 72f, least: Least);
            CountryAt(row, one, 280f, 0f, 440f, 72f, size: 22f);
            CountryAt(row, two, 740f, 0f, 440f, 72f, size: 22f);
            var watch = NativeUi.Button(row, T("Watch"), () => CupLive.Watch(cup, date, one.Country), ButtonColor.Green).Place(1220f, 14f, 300f);
            watch.Rect.name = "Cup watch";
            watch.Enabled = cup.Live == null;
            i++;
        }
        NativeUi.Button(into, T("Calculate all results"), () => WorldCup.Calculate(cup, date), ButtonColor.Blue).Place(0f, 780f, 300f).Rect.name = "Cup calculate";
    }
}
