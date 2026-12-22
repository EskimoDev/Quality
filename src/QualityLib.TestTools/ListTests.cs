using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Mail and Talk have to look exactly the same with and without the shortcut.</summary>
internal static class ListTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.Register("speed: Mail looks the same", Mod, Mail, fresh: true);
        Tests.Register("speed: Talk looks the same", Mod, Talk, fresh: true);
        TestCommands.Register("clicks", "clicks <count>: opens that many emails and conversations one after another, and says how long a click takes with and without the shortcut.", a => Clicks(int.Parse(a[0])));
    }

    /// <summary>Everything a player can see on a page: words, pictures, colours, and which buttons work. Pictures fade in, so not how far they are.</summary>
    private static string Look(Component page)
    {
        var words = page.GetComponentsInChildren<TMP_Text>().Select(t => $"{t.name}={t.text}|{t.color}");
        var pictures = page.GetComponentsInChildren<Image>().Select(i => $"{i.name}:{(i.sprite == null ? "" : i.sprite.name)}|{(Vector3)(Vector4)i.color}|{i.enabled}");
        var buttons = page.GetComponentsInChildren<Button>().Select(b => $"{b.name}>{b.interactable}");
        return string.Join("\n", words.Concat(pictures).Concat(buttons));
    }

    /// <summary>Waits until colours have stopped fading.</summary>
    private static IEnumerable<Wait> Settled(Component page)
    {
        var look = "";
        for (var i = 0; i < 40 && look != (look = Look(page)); i++) yield return Wait.Pause(0.12f);
    }

    private static void SameLook(string expected, string actual, string what)
    {
        if (expected == actual) return;
        var (before, after) = (expected.Split('\n'), actual.Split('\n'));
        var at = Enumerable.Range(0, Math.Max(before.Length, after.Length)).First(i => before.ElementAtOrDefault(i) != after.ElementAtOrDefault(i));
        throw new TestFailed($"{what} looks different: {after.ElementAtOrDefault(at) ?? "nothing"} instead of {before.ElementAtOrDefault(at) ?? "nothing"}");
    }

    private static IEnumerable<Wait> Mail()
    {
        for (var i = 0; i < 3; i++) LawsuitEventEngine.Instance.SendLawsuit(); // These have buttons.
        GamePages.Open("inbox");
        yield return PageReady("inbox", 0.5f);
        var emails = DataEmails.Emails.Snapshot().AsEnumerable().Reverse().Take(6).ToList();
        Check(emails.Count >= 4, "too few emails to compare");

        var looks = new List<string>();
        foreach (var on in new[] { false, true })
        {
            Set(Mod, "FasterMessages", on);
            foreach (var email in emails) email.IsRead = false;
            DataEmails.OnChanged?.Invoke();
            Row(emails[^1]).OnClick(); // Both start from the same open email.
            var kept = FasterLists.Kept;
            var step = 0;
            foreach (var i in new[] { 0, 1, 0, 2, 2, 3, 1 })
            {
                Row(emails[i]).OnClick();
                foreach (var wait in Settled(Page())) yield return wait;
                Same(emails[i].Pointer, Page().GetComponentInChildren<EmailView>().GetEmail().Pointer, "the open email");
                Compare(looks, on, step++, "Mail after opening an email");
            }
            Check(on == FasterLists.Kept > kept, on ? "the shortcut was never used" : "the shortcut was used while off");
        }

        // A new email has to appear at once, and the next click must not bring the old list back.
        LawsuitEventEngine.Instance.SendLawsuit();
        yield return Wait.Pause(0.1f);
        var newest = DataEmails.Emails.Snapshot()[^1];
        Check(Active<EmailRow>().Any(r => r._email.Pointer == newest.Pointer), "a new email isn't in the list");
        Row(emails[0]).OnClick();
        Check(Active<EmailRow>().Any(r => r._email.Pointer == newest.Pointer), "a click removed the new email");
        GamePages.Open("home");

        static InboxWindow Page() => Active<InboxWindow>()[0];
        static EmailRow Row(DataEmail email) => Active<EmailRow>().First(r => r._email.Pointer == email.Pointer);
        static void Compare(List<string> looks, bool on, int step, string what)
        {
            if (!on) looks.Add(Look(Page()));
            else SameLook(looks[step], Look(Page()), what);
        }
    }

    private static IEnumerable<Wait> Talk()
    {
        Chat(DialogSubject.five_star_hotel, StaffRole.EventManager);
        TalkEventEngine.Instance.CreateDialogBySubject(DialogSubject.vacation, DataStaffs.GetMyStaffByRole(StaffRole.Coach), "");
        TalkEventEngine.Instance.CreateDialogBySubject(DialogSubject.bench_sitting, GlobalValues.DataTeam.GetMainSquadPlayers()[0], "");
        GamePages.Open("talk");
        yield return PageReady("talk", 0.5f);
        yield return Wait.Pause(2f); // The first conversation opens with an animation.
        var talks = Active<TalkRow>().Select(r => r._talk).ToList();
        SkipIf(talks.Count < 2, "too few conversations to compare");

        // Reading them all first, because reading can't be undone.
        foreach (var talk in talks) { Row(talk).OnClick(); yield return Wait.Pause(1.5f); }
        var looks = new List<string>();
        foreach (var on in new[] { false, true })
        {
            Set(Mod, "FasterMessages", on);
            Row(talks[^1]).OnClick();
            yield return Wait.Pause(0.3f);
            var kept = FasterLists.Kept;
            for (var i = 0; i < talks.Count; i++)
            {
                Row(talks[i]).OnClick();
                foreach (var wait in Settled(Active<TalkWindow>()[0])) yield return wait;
                Same(talks[i].Pointer, Active<TalkContent>()[0]._dialog.Pointer, "the open conversation");
                var look = Look(Active<TalkWindow>()[0]);
                if (!on) looks.Add(look);
                else SameLook(looks[i], look, "Talk after opening a conversation");
            }
            if (talks.Count > 2) Check(on == FasterLists.Kept > kept, on ? "the shortcut was never used" : "the shortcut was used while off");
        }
        GamePages.Open("home");

        static TalkRow Row(DataTalk talk) => Active<TalkRow>().First(r => r._talk.Pointer == talk.Pointer);
    }

    private static IEnumerable<Wait> Clicks(int count)
    {
        foreach (var on in new[] { false, true })
        {
            Set(Mod, "FasterMessages", on);
            GamePages.Open("inbox");
            yield return PageReady("inbox", 0.5f);
            var watch = new System.Diagnostics.Stopwatch();
            for (var i = 0; i < count; i++)
            {
                var rows = Active<EmailRow>();
                if (rows.Length == 0) break;
                watch.Start();
                rows[i % Math.Min(rows.Length, 10)].OnClick();
                watch.Stop();
                yield return Wait.Pause(0f);
            }
            TestCommands.Print($"Mail with the shortcut {(on ? "on" : "off")}: {watch.Elapsed.TotalMilliseconds / count:0.0} ms a click, {DataEmails.Emails.Count} emails");

            GamePages.Open("talk");
            yield return PageReady("talk", 0.5f);
            watch.Reset();
            for (var i = 0; i < count; i++)
            {
                var rows = Active<TalkRow>();
                if (rows.Length == 0) break;
                watch.Start();
                rows[i % rows.Length].OnClick();
                watch.Stop();
                yield return Wait.Pause(0f);
            }
            TestCommands.Print($"Talk with the shortcut {(on ? "on" : "off")}: {watch.Elapsed.TotalMilliseconds / count:0.0} ms a click, {DataTalks.Talks.Count} conversations");
        }
        GamePages.Open("home");
    }
}
