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
        foreach (var day in cup.Days)
        {
            if (cup.IsRest(day) || cup.IsDone(day)) continue;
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
        var length = cup.OneMap(day) ? T("One map") : T("Best of three");
        return T($"{stage}     /     {date:d MMMM yyyy}     /     {length}");
    }

    internal static void ReplyButtons(Transform into, CupEdition cup, float x, float y, float width, float gap)
    {
        var country = cup.Offer;
        NativeUi.Button(into, T("Accept"), () => Reply(true), ButtonColor.Green).Place(x, y, width).Rect.name = "Cup accept";
        NativeUi.Button(into, T("Decline"), () => Reply(false), ButtonColor.Red).Place(x + width + gap, y, width).Rect.name = "Cup decline";

        void Reply(bool yes)
        {
            if (WorldCup.Coming == cup && cup.Offer == country && WorldCup.Answer(yes))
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
        : cup.IsSmall ? cup.Open ? T($"You coach {NameOf(cup.Coach)}. The squads lock on {cup.Lock:d MMMM}.") : T($"Your {EventName(cup.Event)} is over.")
        : cup.IsMasters ? cup.Open ? T($"You coach {NameOf(cup.Coach)}. The squads lock on {cup.Lock:d MMMM}.") : T("Your Nations Masters is over.")
        : cup.Open ? cup.IsWide ? T($"You coach {NameOf(cup.Coach)}. The squads lock on {cup.Lock:d MMMM}.") : T($"You coach {NameOf(cup.Coach)}. The draw is on 2 January.")
        : cup.End == CupEnd.Playing && StillIn(cup) ? T("You are in the CSWC. Your next match is known after the matches of this stage.") : T("Your CSWC is over.");

    /// <summary>Whether the player's country waits for its next opponent in a World Cup with a qualifier: the first 16 until the groups are drawn, for one.</summary>
    internal static bool StillIn(CupEdition cup)
    {
        if (!cup.IsWide || cup.Field.Find(t => t.Country == cup.Coach) is not { } us) return false;
        if (!cup.IsGrouped) return cup.Status(us) != CupEdition.CupStatus.Out;
        if (us.Group < 0) return false;
        return !cup.IsDone(4) || cup.OurDay(5) && !cup.Results.Exists(m => m.Day >= 5 && m.Has(cup.Coach) && m.Winner != cup.Coach);
    }

    /// <summary>Which starters are injured or ill, and who plays for them. "" if all are fit.</summary>
    internal static string WhoPlays(CupEdition cup, CupTeam team)
    {
        if (!cup.HasSubstitutes || cup.Open) return "";
        var replaced = CupSquads.Replaced(cup, team);
        var words = replaced.Select(p => IsIll(p.Out) ? T($"{NickOf(p.Out.Id)} is ill, {NickOf(p.In.Id)} plays.") : T($"{NickOf(p.Out.Id)} is injured, {NickOf(p.In.Id)} plays."));
        var alone = team.Five.Where(p => !replaced.Exists(r => r.Out == p) && DataPlayers.Get(p.Id) is { } player && CupLeave.IsUnfit(player))
            .Select(p => IsIll(p) ? T($"{NickOf(p.Id)} is ill but plays. No substitute is fit.") : T($"{NickOf(p.Id)} is injured but plays. No substitute is fit."));
        return string.Join(" ", words.Concat(alone));

        static bool IsIll(CupPlayer p) => DataPlayers.Get(p.Id)?.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Sick;
    }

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
        var players = CupSquads.Playing(cup, us);
        var leader = Math.Max(0, players.FindIndex(p => p.Id == CupSeries.LeaderOf(cup, us)));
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
            if (CalendarController.Instance is { IsDayInProgress: true } || WorldCup.Current != cup || Next(cup)?.Day != day) return;
            apply();
            WorldCup.Edited();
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
            CountryAt(panel, team, 18f, 0f, 280f, 50f, team == us, 26f);
            var note = WhoPlays(cup, team);
            if (note != "") Lines(panel, note, 16f, Orange, 310f, 0f, team == us ? 290f : 432f, 50f).Rect.name = "Cup who plays";
            if (team == us) OneLine(panel, T("Open squad"), 17f, LinkBlue, 612f, 0f, 130f, 50f, TextAlignmentOptions.MidlineRight, least: Least)
                .Clickable(() => ShowSquad(team.Country)).Rect.name = "Cup to squad";
            var i = 0;
            foreach (var p in CupSquads.Playing(cup, team))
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
        var length = cup.OneMap(day) ? T("One map") : T("Best of three");
        Head(into, T("Match day"), T($"{date:d MMMM yyyy}     /     {length}"));
        OneLine(into, T("Watch one match. The others are calculated when it ends."), 22f, Soft, 0f, 76f, PageWide, 50f);
        var i = 0;
        var games = cup.Games(day).ToList();
        // A World Cup of 32 countries has up to 16 matches on a day.
        var list = CupRoad.ListIn(into, PageWide, 140f, 620f, games.Count * 72f);
        foreach (var (one, two) in games)
        {
            var row = RowAt(list, i, 72f * i, PageWide - 20f, 72f);
            row.name = "Cup today";
            OneLine(row, CupOverview.StageOf(cup, new CupSeries { Day = day, One = one.Country }), 19f, Soft, 20f, 0f, 240f, 72f, least: Least);
            CountryAt(row, one, 280f, 0f, 440f, 72f, size: 22f);
            CountryAt(row, two, 740f, 0f, 440f, 72f, size: 22f);
            var watch = NativeUi.Button(row, T("Watch"), () => CupLive.Watch(cup, date, one.Country), ButtonColor.Green).Place(1200f, 14f, 300f);
            watch.Rect.name = "Cup watch";
            watch.Enabled = cup.Live == null;
            i++;
        }
        NativeUi.Button(into, T("Calculate all results"), () => WorldCup.Calculate(cup, date), ButtonColor.Blue).Place(0f, 780f, 300f).Rect.name = "Cup calculate";
    }
}
