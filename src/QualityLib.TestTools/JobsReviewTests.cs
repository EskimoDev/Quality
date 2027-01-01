using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class JobsReviewTests
{
    private static bool InMenu() => Active<Button>().Any(b => b.name == PlusTests.Mod + ".jobs");

    internal static void Register()
    {
        Tests.BuiltIn("clubs change menu after reload", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(Reload), fresh: true);
        Tests.BuiltIn("clubs page vacancy poster", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(Vacancy), fresh: true);
    }

    private static IEnumerable<Wait> Reload()
    {
        ModMenu.Close();
        JobsTests.Enable();
        yield return Wait.Pause(0.1f);
        Check(InMenu(), "Jobs missing before reload");
        SaveNow();
        var slot = SlotController.CurrentSlot;
        var path = Path.Combine(BackupStorage.GetSlotPath(slot), "Mods", PlusTests.Mod + ".jobs.json");
        var original = File.ReadAllText(path);
        const string newer = "{\"Format\":42,\"Club\":{}}";
        foreach (var wait in Load(slot, () => File.WriteAllText(path, newer))) yield return wait;
        Check(!InMenu(), "Jobs opened a newer file before the switch changed");
        SaveNow();
        Same(newer, File.ReadAllText(path), "newer file after reload and save");

        JobsTests.Enable(false);
        foreach (var wait in Load(slot, () => File.WriteAllText(path, original))) yield return wait;
        Check(!InMenu(), "Jobs appeared with Switch clubs off");
        SaveNow();
        Same(original, File.ReadAllText(path), "jobs file with Switch clubs off");
        JobsTests.Enable();
        yield return Wait.Pause(0.1f);
        Check(InMenu(), "Jobs stayed hidden with a readable file");
    }

    private static IEnumerable<Wait> Vacancy()
    {
        ModMenu.Close();
        Check(!InMenu(), "Jobs appeared with Switch clubs off");
        JobsTests.Enable();
        foreach (var wait in TestCommands.Run("clubjobs round")) yield return wait;
        foreach (var wait in TestCommands.Run("jobspage open")) yield return wait;
        yield return Wait.Pause(0.1f);
        const string pick = "Pick job ";
        var cards = Active<Button>().Where(b => b.name.StartsWith(pick)).ToArray();
        foreach (var card in cards) Fits(card);
        var id = cards.First(b => Caption(b).Contains("chance")).name[pick.Length..];
        foreach (var wait in TestCommands.Run("jobspage open pick " + id)) yield return wait;
        yield return Wait.Pause(0.1f);
        var poster = Active<RectTransform>().Single(r => r.name == "Jobs " + id);
        var club = DataTeams.Get(id);
        var lines = HallOfFameTests.Texts(poster);
        Check(lines.Contains(club.Name.ToUpperInvariant()), "wrong club on the vacancy");
        Check(lines.Any(t => t.StartsWith($"#{AnalystEventEngine.WorldPlace(club)} in the world")), "wrong place on the vacancy");
        Check(lines.Contains("7 days after accepting"), "missing start time on the vacancy");
        Check(Active<Button>().Any(b => b.name == "Apply for job" && b.IsInteractable()), "can't apply for the vacancy");
        Fits(poster);
        foreach (var wait in TestCommands.Run("jobspage record")) yield return wait;
        foreach (var wait in TestCommands.Run("jobspage vacancy")) yield return wait;
        Check(Active<Button>().Any(b => b.name == "Apply for job" && b.IsInteractable()), "vacancy command didn't show Apply");

        static void Fits(Component card)
        {
            foreach (var text in card.GetComponentsInChildren<TMP_Text>())
                Check(Shots.Fits(text) && !text.isTextTruncated, $"'{text.text}' is cut off on a job poster");
        }
    }
}
