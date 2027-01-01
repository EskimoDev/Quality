using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class JobsMailTests
{
    internal static void Register() =>
        Tests.BuiltIn("clubs jobs offer poster", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(Poster), fresh: true);

    private static IEnumerable<Wait> Poster()
    {
        var clubs = JobsTests.OfferClubs().ToList();
        var first = clubs.First(t => !string.IsNullOrWhiteSpace(t.Nick) && !string.Equals(t.Name, t.Nick, StringComparison.OrdinalIgnoreCase));
        var longest = clubs.Where(t => t.Id != first.Id).OrderByDescending(t => t.Name.Length).First();
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        foreach (var team in new[] { first, longest })
        {
            foreach (var wait in TestCommands.Run("clubjobs offer " + team.Id)) yield return wait;
            yield return Wait.Pause(0.4f);
            var card = Active<RectTransform>().Single(r => r.name == "QualityEmailCard");
            var lines = HallOfFameTests.Texts(card);
            var nick = string.IsNullOrWhiteSpace(team.Nick) ? team.Name : team.Nick;
            Check(lines.Contains(nick.ToUpperInvariant()), "missing short name behind the players");
            var place = AnalystEventEngine.WorldPlace(team);
            Check(lines.Contains($"{team.Name}, #{place} in the world"), "wrong club or place on the poster");
            Check(lines.Contains(place <= 8 ? "Major play-offs" : $"World top {(place + 4) / 5 * 5}"), "wrong goal on the poster");
            Check(lines.Contains("$" + ClubBudget.For(team).Transfer.ToString("N0", Translations.Culture)), "wrong transfer budget");
            Check(lines.Any(line => line.Contains(today.AddDays(6).ToString("d MMMM", Translations.Culture))), "wrong answer date");
            Check(lines.Contains(today.AddDays(7).ToString("d MMMM", Translations.Culture)), "wrong first day");
            foreach (var text in card.GetComponentsInChildren<TMP_Text>())
            {
                Check(Shots.Fits(text) && !text.isTextTruncated, $"'{text.text}' is cut off on the job offer");
                Check(TopPlayerEmailTests.Inside(text.rectTransform, card), $"'{text.text}' goes over the side of the job offer");
            }
        }

        Set(PlusTests.Mod, "SwitchClubs", false);
        yield return Wait.Pause(0.4f);
        Check(!Active<Button>().Any(b => b.name is "Accept job" or "Decline job" or "View job club"), "job buttons with Switch clubs off");
        Check(Active<EmailView>().Any(v => v._bodyBeforeContent.gameObject.activeInHierarchy && v._bodyBeforeContent.text.Contains(longest.Name)),
            "the ordinary letter did not return with Switch clubs off");
    }
}
