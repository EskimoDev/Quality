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
    private static bool _masters; // Which of the two events is staged.
    internal static DateTime Date;
    internal static object Book => Ask("WorldCup", "get_Book")!;
    internal static object Cup => Field(Book, "Current");
    internal static MenuPage CupSettings => ModMenu.Pages.Single(p => p.ModId == PlusTests.Plus).SubPages.Single(p => p.Title == "QP World Cup");
    internal static MenuPage Cheats => ModMenu.Pages.Single(p => p.ModId == PlusTests.Mod).SubPages.Single(p => p.Title == "Cheats");
    internal static RectTransform[] Named(string name) => Active<RectTransform>().Where(r => r.name == name).ToArray();
    internal static DataEmail[] Letters => DataEmails.Emails.Snapshot().Where(e => e?.Author.AuthorId?.StartsWith(PlusTests.Plus + (_masters ? ".masters.2027." : ".cup.2028.")) == true).ToArray();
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
            if (text?.Contains("World Cup") == true || text?.Contains("Nations Masters") == true || text?.StartsWith("The match can't start now.") == true || text?.StartsWith("Something went wrong with today's national match.") == true) button.onClick.Invoke();
        }
    }

    internal static void Register() => TestCommands.Register("cswcshow", "cswcshow intl-job|intl-offer|intl-none or [masters] offer|matchday|duty|summary|news|cancel|settings|cheats|pick|real, and for the Masters also locked|overview|bracket|champions|road|squad|ranking: pictures. Don't save.", Command);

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

    private static DateTime LockDay => _masters ? MastersFirst.AddDays(-1) : January.AddDays(1);

    internal static void StageCup(bool locked, bool masters = false)
    {
        CupPageTests.SwitchOn();
        if (masters) Set(PlusTests.Mod, "QPMasters", true);
        _masters = masters;
        var book = masters ? StartMasters() : Start();
        Date = masters ? November : December;
        if (locked)
        {
            Check(Call(Field(book, "Current"), "Answer", true, Date) is true, "no job to take");
            Advance(book, LockDay.AddDays(-1));
            Date = LockDay;
            Advance(book, Date);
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
        var slot = players[0];
        AccessTools.Field(slot.GetType(), "Id").SetValue(slot, squad[0].Id);
        return squad[0];
    }

    internal static IEnumerable<Wait> OpenLetter(int day)
    {
        var mail = Letter(day);
        Emails.Open(mail);
        yield return Wait.Until(() => Active<EmailView>().Any(v => v.GetEmail()?.Pointer == mail.Pointer), "the World Cup letter", 10f);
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
        Advance(Book, January.AddDays(1));
        Advance(Book, January.AddDays(7), true);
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

    private static IEnumerable<Wait> Command(string[] words)
    {
        Check(InCareer, "open a test career first");
        var masters = words.FirstOrDefault() == "masters";
        var screen = words.Skip(masters ? 1 : 0).FirstOrDefault() ?? "";
        ModMenu.Close();
        Restore();
        if (screen == "real") yield break;
        if (screen is "intl-job" or "intl-offer" or "intl-none")
        {
            International(screen);
            Ask("International", "Open");
            yield return Wait.Until(() => Named("International winner").Length == 1, "International with a past winner", 15f);
            yield return Wait.Pause(1f);
            yield break;
        }
        StageCup(screen is "matchday" or "duty" or "summary" or "news" or "locked" or "bracket" or "champions" or "ranking", masters);
        switch (screen)
        {
            case "overview" or "road" or "squad" or "locked" or "bracket" or "champions" or "ranking" when masters:
                if (screen is "champions" or "ranking") PlayMasters();
                if (screen == "bracket")
                {
                    Date = MastersFirst;
                    PlayDay();
                }
                Ask("CupPage", "ShowEvent", Choice("CupEvent", "Masters"));
                foreach (var wait in CupPageTests.Open(screen switch { "road" => "Road to the Cup", "squad" or "locked" => "Squad", "ranking" => "Ranking and history", _ => "Overview" })) yield return wait;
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
                    Date = masters ? MastersFirst.AddDays(screen == "summary" ? 0 : 2) : January.AddDays(screen == "summary" ? 3 : 7);
                    PlayDay();
                }
                foreach (var wait in OpenLetter(screen == "summary" ? masters ? 6 : 4 : 0)) yield return wait;
                break;
            default: Restore(); throw new TestFailed("unknown World Cup picture");
        }
        yield return Wait.Pause(1f);
    }
}
