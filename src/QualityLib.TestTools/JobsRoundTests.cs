using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

internal static class JobsRoundTests
{
    internal static void Register()
    {
        Tests.BuiltIn("clubs page top three and pale clubs", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(Posters), fresh: true);
        Tests.BuiltIn("clubs page resign at zero", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(Resign), fresh: true);
    }

    private static double Standing(int place) => Math.Max(0, 100 * (1 - Math.Log(place) / Math.Log(200)));

    internal static void CheckRound(string[] ids, double score)
    {
        var places = ids.Select(id => AnalystEventEngine.WorldPlace(DataTeams.Get(id))).ToArray();
        Same(7, ids.Length, "openings");
        Same(ids.Length, ids.Distinct().Count(), "different openings");
        Check(places.All(p => p > 0 && score - Standing(p) >= -10), "unreachable job");
        Check(score <= 10 || places.All(p => p <= 200), "club beyond 200 for an established manager");
        var eligible = JobsTests.OfferClubs().Where(t => DataStaffs.GetByRoleAndTeam(StaffRole.CEO, t.Id) != null)
            .Select(t => AnalystEventEngine.WorldPlace(t)).Where(p => p > 0).OrderBy(p => p).ToArray();
        var best = eligible.Where(p => score - Standing(p) >= 5).Take(3);
        Check(best.All(p => places.Contains(p)), "missing one of the best clubs well within reach");
        var nearby = eligible.Count(p => score - Standing(p) is >= -10 and <= 25);
        Check(places.Count(p => score - Standing(p) <= 25) >= Math.Min(4, nearby), "too few openings near your reputation");
    }

    private static void Start(double score)
    {
        ModMenu.Close();
        JobsTests.Enable();
        var book = Ask("Jobs", "get_Book")!;
        book.GetType().GetField("Reputation")!.SetValue(book, score);
    }

    // The best three clubs within reach can all be playing today. Put a free club just inside that range.
    internal static void StartWithQuietChoice()
    {
        var club = JobsTests.OfferClubs().FirstOrDefault(t => AnalystEventEngine.WorldPlace(t) is >= 2 and < 200
            && DataStaffs.GetByRoleAndTeam(StaffRole.CEO, t.Id) != null && ClubMove.IsQuietDay(t));
        Check(club != null, "no quiet club ranked 2 to 199 for today's move");
        Start(Standing(AnalystEventEngine.WorldPlace(club!)) + 5.01);
    }

    private static IEnumerable<Wait> Resign()
    {
        Ask("Jobs", "Resign");
        yield return Wait.Pause(0.1f);
        Check(!Active<Button>().Any(b => b.name == "Choose job"), "choice with Switch clubs off");
        Start(0);
        Ask("Jobs", "Resign");
        yield return JobsPageTests.Ready();
        Check(Active<Button>().Any(b => b.name == "Choose job" && b.IsInteractable()), "can't choose a club");
        Same(2, Active<Button>().Count(b => b.name.StartsWith("Pick job ")), "other clubs after resigning");
    }

    private static IEnumerable<Wait> Posters()
    {
        var before = DataEmails.Emails.Count;
        Ask("Jobs", "Round");
        Same(before, DataEmails.Emails.Count, "mail with Switch clubs off");
        Start(Standing(3));
        Ask("Jobs", "Round");
        var ids = JobsTests.Ids("Open");
        for (var i = 0; i < 3; i++)
        {
            var club = DataTeams.Get(ids[i]);
            club.LogoKey = "";
            club.HexColor = i == 2 ? "#bfdcff" : "#ffffff";
        }
        Ask("JobsPage", "OpenTab", false, ids[0]);
        yield return JobsPageTests.Ready();
        yield return Wait.Pause(0.2f);
        const string pick = "Pick job ";
        var cards = Active<Button>().Where(b => b.name.StartsWith(pick)).ToDictionary(b => b.name[pick.Length..]);
        var main = Active<RectTransform>().Single(r => r.name == "Jobs " + ids[0]);
        CheckRound(cards.Keys.Append(ids[0]).ToArray(), Standing(3));

        var file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".png");
        var shot = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            foreach (var wait in Capture(file)) yield return wait;
            Check(ImageConversion.LoadImage(shot, File.ReadAllBytes(file)), "couldn't read the Jobs screenshot");
            Check(Pixel(main, 0.98f, 0.02f).maxColorComponent < 0.55f, "pale large poster");
            for (var i = 1; i <= 2; i++)
            {
                var rect = cards[ids[i]].GetComponent<RectTransform>();
                var top = Pixel(rect, 0.85f, 0.06f);
                var foot = Pixel(rect, 0.03f, 0.68f);
                Check(foot.maxColorComponent < 0.22f && top.b > foot.b + 0.15f, "missing dark foot");
                Check(i == 1 ? top.b - top.r < 0.15f : top.b - top.r > 0.25f, "expected slate and deep blue");
            }
        }
        finally
        {
            UnityEngine.Object.Destroy(shot);
            File.Delete(file);
        }

        Color Pixel(RectTransform rect, float across, float down)
        {
            var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var point = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.min +
                Vector2.Scale(rect.rect.size, new Vector2(across, 1f - down))));
            return shot.GetPixel(Mathf.RoundToInt(point.x), Mathf.RoundToInt(point.y));
        }
    }
}
