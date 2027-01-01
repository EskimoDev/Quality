using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;
using static QualityLib.TestTools.WorldCupTests;

namespace QualityLib.TestTools;

/// <summary>Run only the Cup on another clock. The game and the player's club stay on their real date.</summary>
internal static class CupScreens
{
    private static readonly Harmony Clock = new(Plugin.Id + ".cupclock");
    private static Action? _restore;
    private static int _career;
    private static string _event = "WorldCup"; // The one that is staged.
    internal static DateTime Date;
    internal static object Book => Ask("WorldCup", "get_Book")!;
    internal static object Cup => Field(Book, "Current");
    internal static MenuPage CupSettings => ModMenu.Pages.Single(p => p.ModId == PlusTests.Plus).SubPages.Single(p => p.Title == "QP CSWC");
    internal static MenuPage Cheats => ModMenu.Pages.Single(p => p.ModId == PlusTests.Mod).SubPages.Single(p => p.Title == "Cheats");
    internal static RectTransform[] Named(string name) => Active<RectTransform>().Where(r => r.name == name).ToArray();
    internal static DataEmail[] Letters => DataEmails.Emails.Snapshot().Where(e => e?.Author.AuthorId?.StartsWith(PlusTests.Plus + LetterKey) == true).ToArray();
    private static string LetterKey => _event switch { "Masters" => ".masters.2027.", "JanuaryCup" => ".january.2027.", "MayCup" => ".may.2027.", _ => ".cup.2028." };
    internal static DataEmail Letter(int day) => Letters.Single(e => e.Author.AuthorId.EndsWith("." + day));
    internal static string CupPath => Path.Combine(Path.GetDirectoryName(PlusTests.PathHere)!, PlusTests.Plus + ".worldcup.json");

    // Sticky Cup messages outlive the test career. Close just those before a later test counts messages.
    internal static void CloseMessages()
    {
        if (!Overlay.HasFont()) return;
        Messages.Tick();
        if (Messages.Count == 0) return;
        foreach (var button in Overlay.Root.GetComponentsInChildren<UnityEngine.UI.Button>())
        {
            if (button.name != "Message") continue;
            var text = button.GetComponentInChildren<TMPro.TMP_Text>()?.text;
            if (text?.Contains("CSWC") == true || text?.Contains("Nations Masters") == true || text?.Contains("January Cup") == true || text?.Contains("May Cup") == true || text?.StartsWith("The match can't start now.") == true
                || text?.StartsWith("Something went wrong with today's national match.") == true || text?.Contains("national team") == true || text?.Contains("for practice until") == true || text?.StartsWith("You skip practice until") == true) button.onClick.Invoke();
        }
    }

    internal static void Register() => TestCommands.Register("cswcshow", "cswcshow intl-job|intl-offer|intl-none [events|ranking|history] or [masters|january|may] offer|matchday|duty|leave|summary|news|cancel|settings|cheats|pick|real, and after an event's name also locked|overview|bracket|champions|road|squad|events|ranking|history|calendar: pictures. Don't save.", Command);

    private static bool Today(ref DateTime __result)
    {
        if (GameEvents.Career != _career) return true;
        __result = Date;
        return false;
    }

    internal static void Restore()
    {
        if (_restore == null) return;
        GameEvents.CareerOpened -= Restore;
        Ask("CupLive", "EndPreview");
        Ask("CupPopup", "Hide");
        Ask("CupPopup", "Forget");
        Clock.UnpatchSelf();
        _restore();
        _restore = null;
        Ask("CupDuty", "Refresh");
        Ask("CupPage", "Refresh");
        EmailCards.QueueRefresh();
    }

    private static bool IsSmall => _event is "JanuaryCup" or "MayCup";
    private static DateTime FirstDay => IsSmall ? SmallFirst(_event) : _event == "Masters" ? MastersFirst : January.AddDays(1);
    private static DateTime LockDay => _event == "Masters" ? MastersFirst.AddDays(-1) : FirstDay;

    /// <param name="small">JanuaryCup or MayCup, or null for one of the two large events.</param>
    internal static void StageCup(bool locked, bool masters = false, string? small = null)
    {
        CupPageTests.SwitchOn();
        if (masters) Set(PlusTests.Mod, "QPMasters", true);
        if (small != null) Set(PlusTests.Mod, "QPCups", true);
        _event = small ?? (masters ? "Masters" : "WorldCup");
        var book = small != null ? StartSmall(small) : masters ? StartMasters() : Start();
        var schedule = small != null ? "Cups" : "Playing";
        Date = small != null ? SmallOpens(small) : masters ? November : December;
        // So that our first match is on the first day, in the qualifier.
        if (locked && _event == "WorldCup") OfferTo(Field(book, "Current"), 17);
        if (locked)
        {
            Check(Call(Field(book, "Current"), "Answer", true, Date) is true, "no job to take");
            Advance(book, LockDay.AddDays(-1), schedule: schedule);
            Date = LockDay;
            Advance(book, Date, schedule: schedule);
        }
        var data = AccessTools.Field(Of("WorldCup"), "Data").GetValue(null)!;
        var file = Read<object>(data, "Value");
        var field = AccessTools.Field(file.GetType(), "Book");
        var old = field.GetValue(file);
        var recovery = Read<object>(AccessTools.Field(Of("WorldCup"), "Recovery").GetValue(null)!, "Value");
        var previous = field.GetValue(recovery);
        _career = GameEvents.Career;
        GameEvents.CareerOpened += Restore;
        _restore = () =>
        {
            field.SetValue(file, old);
            field.SetValue(recovery, previous);
        };
        field.SetValue(recovery, book);
        field.SetValue(file, book);
        Clock.Patch(AccessTools.PropertyGetter(Of("WorldCup"), "Today"), prefix: new HarmonyMethod(typeof(CupScreens), nameof(Today)));
        Same(Date, (DateTime)Ask("WorldCup", "get_Today")!, "the date on the page");
        Ask("CupPage", "Refresh");
    }

    internal static void Pass(DayAdvancing? leaving = null) => Ask("WorldCup", "Advance", (object?)leaving);

    /// <summary>Ends the day with its matches calculated, as the player's choice to do so does. A plain Continue stops for our match.</summary>
    internal static void PlayDay() => Ask("WorldCup", "Run", new DayAdvancing(), false);

    // Some test clubs have nobody in the first sixteen. Give one starter a place in the staged book alone.
    internal static DataPlayer Starter()
    {
        var players = Rows(Cup, "Field").Cast<object>().SelectMany(t => Rows(t, "Players").Cast<object>())
            .Where(p => Field(p, "Cut").ToString() == "Selected").ToList();
        var squad = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot();
        var first = squad.FirstOrDefault(p => players.Any(s => Field(s, "Id").Equals(p.Id)));
        if (first != null) return first;
        // Not one who is already there as a substitute.
        var there = Rows(Cup, "Field").Cast<object>().SelectMany(t => Rows(t, "Players").Cast<object>()).Where(p => Field(p, "Cut").ToString() == "Substitute").Select(p => (string)Field(p, "Id")).ToHashSet();
        var chosen = squad.FirstOrDefault(p => !there.Contains(p.Id)) ?? squad[0];
        var slot = players[0];
        AccessTools.Field(slot.GetType(), "Id").SetValue(slot, chosen.Id);
        AccessTools.Field(slot.GetType(), "Club").SetValue(slot, GlobalValues.TeamId);
        return chosen;
    }

    internal static IEnumerable<Wait> OpenLetter(int day)
    {
        var mail = Letter(day);
        Emails.Open(mail);
        yield return Wait.Until(() => Active<EmailView>().Any(v => v.GetEmail()?.Pointer == mail.Pointer), "the CSWC letter", 10f);
        yield return Wait.Pause(.6f);
    }

    internal static void Cancel()
    {
        Call(Cup, "Cancel", Enum.Parse(Of("CupEnd"), "Clash"));
        Date = LockDay;
        Pass();
    }

    /// <summary>Plays the staged Nations Masters to its end, a day at a time.</summary>
    internal static void PlayMasters()
    {
        for (var day = 0; day < 3; day++)
        {
            Date = MastersFirst.AddDays(day);
            PlayDay();
        }
    }

    // Play past events in the staged book only, so both pictures have ranking points and a previous winner.
    internal static void International(string screen)
    {
        Set(PlusTests.Mod, "QPMasters", true);
        StageCup(false);
        Check(Call(Cup, "Answer", true, Date) is true, "no job in 2028");
        Advance(Book, January);
        Advance(Book, OnDay(-2));
        Advance(Book, OnDay(8), true);
        if (screen == "intl-none")
        {
            Date = new DateTime(2029, 10, 1);
        }
        else
        {
            SetMasters(Book, true);
            Advance(Book, new DateTime(2029, 11, 1));
            Advance(Book, new DateTime(2029, 11, 28));
            Advance(Book, new DateTime(2029, 11, 29));
            Advance(Book, new DateTime(2029, 12, 2), true);
            Date = new DateTime(2029, 12, 10);
            Advance(Book, Date);
            if (screen == "intl-job")
            {
                Check(Call(Cup, "Answer", true, Date) is true, "no job in 2030");
                Advance(Book, new DateTime(2030, 1, 1));
                Date = new DateTime(2030, 1, 2);
                Advance(Book, Date);
            }
        }
        Ask("CupPage", "Refresh");
    }

    /// <summary>Plays the staged January Cup or May Cup to its end, a day at a time.</summary>
    internal static void PlaySmall()
    {
        for (var day = 0; day < 2; day++)
        {
            Date = FirstDay.AddDays(day);
            PlayDay();
        }
    }

    private static IEnumerable<Wait> Command(string[] words)
    {
        Check(InCareer, "open a test career first");
        var masters = words.FirstOrDefault() == "masters";
        var small = words.FirstOrDefault() switch { "january" => "JanuaryCup", "may" => "MayCup", _ => null };
        var screen = words.Skip(masters || small != null ? 1 : 0).FirstOrDefault() ?? "";
        ModMenu.Close();
        Restore();
        if (screen == "real") yield break;
        if (screen is "intl-job" or "intl-offer" or "intl-none")
        {
            International(screen);
            AccessTools.Field(Book.GetType(), "Cups").SetValue(Book, true); // As every day of a career does. Without it a May Cup ignores the January Cup.
            Ask("CupPage", "Refresh");
            foreach (var wait in CupPageTests.OpenInternational(words.ElementAtOrDefault(1) switch { "events" => "Events", "ranking" => "Ranking", "history" => "History", _ => "Overview" })) yield return wait;
            yield return Wait.Pause(1f);
            yield break;
        }
        StageCup(screen is "matchday" or "duty" or "leave" or "summary" or "news" or "locked" or "bracket" or "champions" or "ranking" or "history", masters, small);
        switch (screen)
        {
            case "events" when masters || small != null:
                foreach (var wait in CupPageTests.OpenInternational("Events")) yield return wait;
                break;
            case "overview" or "road" or "squad" or "locked" or "bracket" or "champions" or "ranking" or "history" or "calendar" when masters || small != null:
                if (screen == "champions") Starter(); // For the players who are due back.
                if (screen is "champions" or "ranking" or "history")
                {
                    if (masters) PlayMasters();
                    else PlaySmall();
                }
                if (screen == "bracket")
                {
                    Date = FirstDay;
                    PlayDay();
                }
                if (screen is "ranking" or "history")
                {
                    foreach (var wait in CupPageTests.OpenInternational(screen == "ranking" ? "Ranking" : "History")) yield return wait;
                    break;
                }
                if (screen == "champions") Ask("CupPage", "ShowYear", Choice("CupEvent", _event), 2027);
                else Ask("CupPage", "ShowEvent", Choice("CupEvent", _event));
                foreach (var wait in CupPageTests.Open(screen switch { "road" => "Road to the Cup", "squad" or "locked" => "Squad","calendar" => "Calendar", _ => "Overview" })) yield return wait;
                break;
            case "leave":
                Date = FirstDay;
                Starter();
                Ask("CupDuty", "Refresh");
                Ask("CupLeave", "Open");
                yield return Wait.Until(() => Named("Cup away").Length > 0, "the page National duty", 10f);
                break;
            case "settings": ModMenu.Open(CupSettings); break;
            case "cheats":
            case "pick":
                Set(PlusTests.Mod, "Cheats:Enabled", true);
                if (screen == "cheats") ModMenu.Open(Cheats);
                else Ask("Cheats", "ChooseCountry");
                break;
            case "offer":
                Pass();
                foreach (var wait in OpenLetter(1)) yield return wait;
                break;
            case "matchday":
                foreach (var wait in CupPageTests.Open("Match day")) yield return wait;
                break;
            case "duty":
                if (masters) Date = MastersFirst;
                Starter();
                GamePages.Open("squad");
                yield return PageReady("squad", .5f);
                Ask("CupDuty", "Refresh");
                yield return Wait.Until(() => Named("Cup duty").Length > 0, "national duty", 10f);
                break;
            case "summary":
            case "news":
            case "cancel":
                if (screen == "cancel") Cancel();
                else
                {
                    if (screen == "summary") Starter();
                    Date = small != null ? FirstDay.AddDays(screen == "summary" ? 0 : 1) : masters ? MastersFirst.AddDays(screen == "summary" ? 0 : 2) : OnDay(screen == "summary" ? 4 : 8);
                    PlayDay();
                }
                foreach (var wait in OpenLetter(screen == "summary" ? small != null ? 7 : masters ? 6 : 4 : 0)) yield return wait;
                break;
            default: Restore(); throw new TestFailed("unknown CSWC picture");
        }
        yield return Wait.Pause(1f);
    }
}
