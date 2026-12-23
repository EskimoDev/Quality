using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx.Unity.IL2CPP;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The text for bug reports. Every name and folder in here is made up.</summary>
internal static class ProblemReportTests
{
    private const string Quality = "eskimodev.quality", Folder = @"D:\Games\Anna Maria\EM26";
    private static readonly string[] Names = { "Anna Maria", "Max", "TEST-PC-42", "Coach", "Carter", "Old Town Five" };

    internal static void Register()
    {
        Test("nothing private is left", NothingPrivate);
        Test("errors are counted", Counted);
        Test("versions and changed settings", Contents);
        Test("the clipboard has what was shown", Copied);
    }

    private static void Test(string name, Action run) => Tests.Register($"problem report: {name}", Quality, () =>
    {
        try { run(); }
        finally { ModMenu.Close(); }
        return Enumerable.Empty<Wait>();
    });

    // Put together here, so that a search of the source for real folders and ids finds nothing.
    private const string Drive = "C:", Home = @"\Us" + @"ers\", Data = @"\App" + @"Data\", SteamId = "76561" + "198012345678";

    private static string Report(params string[] log) => ProblemReport.Create(log, Names, Folder);

    private static bool HasWord(string text, string word) => Regex.IsMatch(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(word)}(?![\p{{L}}\p{{N}}])", RegexOptions.IgnoreCase);

    private static void NothingPrivate()
    {
        var report = Report(
            $"[Error  :   Unity] Could not find file '{Drive}{Home}Anna Maria{Data}LocalLow\\Some Game\\save 1.dat'.",
            @"[Error  :QualityLib] D:\Games\Anna Maria\EM26\BepInEx\config\some.cfg is damaged",
            $"[Error  :Some mod] {Drive}{Home}ANNAMA~1{Data}Local\\Temp\\x.tmp is gone, says ANNAMA~1",
            $"[Error  :Some mod] {{\"file\":\"{(Drive + Home).ToLowerInvariant().Replace(@"\", @"\\")}anna maria\\\\x.json\"}} from file:///{(Drive + Home).Replace('\\', '/')}Anna%20Maria/x.png and /home/annam/x.png",
            $@"[Error  :Some mod] the maximum is fine, said MAX on test-pc-42 with {SteamId} in \\nas-7\hoard\x.txt",
            @"[Fatal  :Some mod] Coach Carter can't open Old Town Five");
        var errors = report[report.IndexOf("Last errors", StringComparison.Ordinal)..];
        foreach (var word in new[] { "anna", "maria", "annam", "test-pc-42", SteamId, "users", "appdata", "home", "nas-7", "hoard", "carter", "old town" })
            Check(!errors.Contains(word, StringComparison.OrdinalIgnoreCase), $"\"{word}\" is still in: {errors}");
        Check(!HasWord(errors, "max"), $"the name that is a word is still in: {errors}");

        // What helps to find the problem must stay.
        foreach (var part in new[] { "Could not find file '...'.", @"[game folder]\BepInEx\config\some.cfg is damaged", "the maximum is fine", "is gone, says ..." })
            Check(errors.Contains(part), $"\"{part}\" is missing from: {errors}");
    }

    private static void Counted()
    {
        var report = Report("[Error  :Some mod] twice", "   at Some.Mod.Run()", "[Warning:Some mod] only a warning", "[Error  :Some mod] twice", "[Error  :Some mod] once");
        Check(report.Contains("2x [Error  :Some mod] twice") && report.Contains("1x [Error  :Some mod] once"), $"wrong counts in: {report}");
        Same(1, Regex.Matches(report, "twice").Count, "times the same error is listed");
        Check(!report.Contains("only a warning"), "a warning is listed as an error");

        report = Report(Enumerable.Range(1, 40).Select(n => $"[Error  :Some mod] number {n}.").ToArray());
        Check(!report.Contains("number 10.") && report.Contains("number 11.") && report.Contains("number 40."), $"these aren't the last 30 errors: {report}");
    }

    private static void Contents()
    {
        var report = Report();
        foreach (var version in new[] { $"Game {Application.version}", "Loader: BepInEx ", $"QualityLib {QualityLib.Plugin.Version}", $"Quality {QualityLib.Plugin.Version} ({Quality})" })
            Check(report.Contains(version), $"\"{version}\" is missing from: {report}");
        foreach (var id in IL2CPPChainloader.Instance.Plugins.Keys) Check(report.Contains($"({id})"), $"{id} is missing from: {report}");

        Check(!report.Contains("LegalCases"), "a setting on its default is listed");
        Set(Quality, "LegalCases", "PayFine");
        Check(Report().Contains("LegalCases: PayFine"), "a changed setting is missing");
    }

    // All in one frame, because games that test at the same time share the clipboard.
    private static void Copied()
    {
        static void Click(string name) =>
            (Overlay.Root.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name) ?? throw new TestFailed($"there is no button {name}")).onClick.Invoke();

        var before = GUIUtility.systemCopyBuffer;
        try
        {
            GUIUtility.systemCopyBuffer = "untouched";
            ModMenu.Open(ModMenu.Pages.Single(p => p.Title == "QualityLib"));
            Click("Copy a problem report");
            var shown = string.Join("\n\n", Overlay.Root.GetComponentsInChildren<TMP_Text>().Where(t => !t.richText && t.transform.parent.name == "Content").Select(t => t.text));
            Check(shown.Contains($"QualityLib {QualityLib.Plugin.Version}"), $"the window doesn't show the report but: {shown}");
            foreach (var name in ProblemReport.PrivateNames().Where(n => n.Any(char.IsLetterOrDigit))) Check(!HasWord(shown, name), "a real name is in the report");
            Same("untouched", GUIUtility.systemCopyBuffer, "the clipboard before a click on Copy");
            Click("Copy");
            Same(shown, GUIUtility.systemCopyBuffer.ReplaceLineEndings("\n"), "the clipboard");
        }
        finally { GUIUtility.systemCopyBuffer = before; }
    }
}
