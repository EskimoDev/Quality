using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Unity.IL2CPP;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The command that takes a picture of every page.</summary>
internal static class ShotsTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.Register("shots: every page of the menu", Mod, EveryPage);
        Tests.BuiltIn("shots: windows change nothing", Mod, Windows,
            applies: () => SkipIf(OtherMods.Setting("com.gri.emskin", "GameplayChanges") == "true", "the Realism Pack's invitations hold up the day"));
        Tests.Register("shots: warnings", Mod, Warnings);
    }

    /// <summary>Every setting of every mod, the settings file of Quality, the look, the career and what is open.</summary>
    private static string State()
    {
        var settings = IL2CPPChainloader.Instance.Plugins.Values.Where(p => p.Instance is BasePlugin).SelectMany(p =>
        {
            var config = ((BasePlugin)p.Instance).Config;
            return config.Keys.Select(k => $"{p.Metadata.GUID} {k}={config[k].GetSerializedValue()}").Append($"{p.Metadata.GUID} saves {config.SaveOnConfigSet}");
        }).OrderBy(line => line, StringComparer.Ordinal);
        var file = ConfigOf(Mod).ConfigFilePath;
        return string.Join("\n", settings.Append(File.Exists(file) ? File.ReadAllText(file) : "").Append($"{Look.Style}, {GamePages.Current}, menu {ModMenu.IsOpen}, covered {GamePages.IsCovered()}")
            .Append($"match {GlobalValues.CurrentMatch?.Id}, skip {Skips.Last?.From}, career {Bench.Fingerprint()}"));
    }

    private static void SameState(string before)
    {
        var (old, now) = (before.Split('\n'), State().Split('\n'));
        Check(old.SequenceEqual(now), $"this changed: {string.Join("; ", now.Except(old).Concat(old.Except(now)).Take(5))}");
    }

    private static IEnumerable<Wait> OnHome()
    {
        GamePages.Open("home");
        yield return BuiltInCommands.PageReady("home", 0.5f);
    }

    private static void CheckFiles()
    {
        foreach (var picture in Shots.Taken) Check(File.Exists(picture.File) && new FileInfo(picture.File).Length > 0,$"there is no picture of {picture.Page}");
        Same(Shots.Taken.Count, Directory.GetFiles(Shots.Folder, "*.png").Length, "pictures in the folder");
    }

    private static IEnumerable<Wait> EveryPage()
    {
        foreach (var wait in OnHome()) yield return wait;
        var before = State();
        foreach (var wait in TestCommands.Run("shots system menu:")) yield return wait;
        SameState(before);
        CheckFiles();
        // A page without rows of its own opens its first sub-page, so it has no picture itself.
        var pages = ModMenu.Pages.SelectMany(p => p.SubPages.Prepend(p)).Where(p => p.Rows.Count > 0 || p.SubPages.Count == 0).Select(Shots.NameOf).ToList();
        Check(pages.Count > 5, $"the menu has only {pages.Count} pages, so this proves nothing");
        var missing = pages.Except(Shots.Taken.Select(p => p.Page)).ToList();
        Check(missing.Count == 0, $"no picture of {string.Join("; ", missing)}");
    }

    private static IEnumerable<Wait> Windows()
    {
        foreach (var wait in StatsTests.Played(_ => { })) yield return wait; // The match report needs a tournament.
        Situation.Clear();
        foreach (var wait in OnHome()) yield return wait;
        var before = State();
        foreach (var wait in TestCommands.Run("shots window")) yield return wait;
        SameState(before);
        CheckFiles();
        foreach (var name in new[] { "Window: Contracts", "Window: Your skip", "Window: Match report", "Game: Window before a match" })
            Check(Shots.Taken.Any(p => p.Page == name), $"no picture of {name}");
    }

    /// <summary>One page with every mistake, and one that is long but fine.</summary>
    private static IEnumerable<Wait> Warnings()
    {
        const string cut = "A name that is much too long for a column this small";
        var drawnIn = new HashSet<MenuStyle>();
        var page = ModMenu.Page("test.shots", "Picture test").Panel(panel =>
        {
            drawnIn.Add(Look.Style);
            panel.Table(new("Name", 80f), new("")).Row(new Cell[] { cut, "" }).Space(-30f).Row(new Cell[] { "Too high", "" });
            throw new InvalidOperationException("on purpose");
        });
        var fine = page.SubPage("Long");
        for (var i = 1; i <= 40; i++) fine.Note($"Line {i}");
        try
        {
            foreach (var wait in OnHome()) yield return wait;
            var before = State();
            foreach (var wait in TestCommands.Run("shots both picture test")) yield return wait;
            SameState(before);
            CheckFiles();
            Same(2, drawnIn.Count, "styles the page was drawn in");

            var bad = Shots.Taken.Where(p => p.Page == Shots.NameOf(page)).ToList();
            Same(2, bad.Count, "pictures of the short page in two styles");
            foreach (var picture in bad)
                foreach (var part in new[] { $"is cut off: \"{cut}", "rows overlap", "error in the log" })
                    Check(picture.Warnings.Any(w => w.Contains(part)), $"no warning with '{part}', but: {string.Join("; ", picture.Warnings)}");

            var good = Shots.Taken.Where(p => p.Page == Shots.NameOf(fine)).ToList();
            Check(good.Count >= 4, $"the long page has only {good.Count} pictures in two styles, so it wasn't scrolled");
            Same("", string.Join("; ", good.SelectMany(p => p.Warnings)), "warnings about a page without mistakes");
        }
        finally { ModMenu.Pages.Remove(page); }
    }
}
