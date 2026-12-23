using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class TeamNavigationTests
{
    private const string Mod = "eskimodev.quality", Overview = Mod + ".team";

    internal static void Register() =>
        BuiltIn("team page: Squad opens Overview for the displayed team", Mod, SquadOverview);

    private static SquadWindow? Squad(DataTeam team)
    {
        var page = MainWindows._instance._currentWindow?.TryCast<SquadWindow>();
        return page != null && page.gameObject.activeInHierarchy && page._team?.Id == team.Id ? page : null;
    }

    private static Button? Details(SquadWindow? squad) => squad?._moreInfoButtonText?.GetComponentInParent<Button>();

    internal static OrganizationWindow? Organization(DataTeam team)
    {
        var page = MainWindows._instance._currentWindow?.TryCast<OrganizationWindow>();
        return page != null && page.gameObject.activeInHierarchy && page._team?.Id == team.Id ? page : null;
    }

    internal static IEnumerable<Wait> OpenOrganization(DataTeam team)
    {
        foreach (var wait in OpenSquad(team)) yield return wait;
        Details(Squad(team))!.onClick.Invoke();
        yield return Wait.Until(() => Organization(team) != null, "Organization for the selected team", 10f);
    }

    private static IEnumerable<Wait> OpenSquad(DataTeam team)
    {
        GamePages.OpenTeam(team);
        yield return Wait.Until(() => Details(Squad(team)) is { } button && button.gameObject.activeInHierarchy
            && button.IsInteractable(), "Details on the selected team's Squad", 10f);
    }

    internal static IEnumerable<Wait> FollowSquadLink(string page, DataTeam team)
    {
        Button? Link() => GamePages.Current == page ? Active<Button>()
            .FirstOrDefault(b => b.name == "Team Squad" && b.GetComponentInParent<TacticWindow>()?.name == page) : null;
        yield return Wait.Until(() => Link() != null, "the Team Squad link", 5f);
        Link()!.onClick.Invoke();
        yield return Wait.Until(() => Squad(team) != null, "the Squad opened by Team Squad", 5f);
    }

    private static IEnumerable<Wait> SquadOverview()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        var team = DataTeams.ERSTable().Snapshot().First(t => t.Id != GlobalValues.TeamId);
        Set(Mod, "TeamPage", false);
        foreach (var wait in OpenSquad(team)) yield return wait;
        var squad = Squad(team)!;
        var details = Details(squad)!.GetComponent<RectTransform>();
        var size = details.rect.size;
        var position = details.anchoredPosition;
        Check(Button() == null, "Squad shows Overview with the option off");

        Set(Mod, "TeamPage", true);
        yield return Wait.Until(() => Button() != null, "Overview on Squad", 5f);
        var overview = Button()!.GetComponent<RectTransform>();
        var physical = squad._physicalValue.rectTransform;
        Same(size, details.rect.size, "the Details size with Overview shown");
        Same(position, details.anchoredPosition, "the Details position with Overview shown");
        var caption = overview.GetComponentInChildren<TMP_Text>();
        caption.ForceMeshUpdate(false, false);
        Check(!caption.isTextTruncated && caption.textBounds.size.x + 4f <= overview.rect.width, "Overview's caption doesn't fit its button");
        Check(Edge(details, details.rect.xMax) < Edge(overview, overview.rect.xMin), "Overview overlaps Details");
        foreach (var part in new[] { physical, squad._physicalBar.rectTransform, squad._moraleBar.rectTransform, squad._cohesionBar.rectTransform })
            Check(Edge(overview, overview.rect.xMax) < Edge(part, part.rect.xMin) || Edge(overview, overview.rect.xMin) > Edge(part, part.rect.xMax),
                "Overview overlaps a squad status bar");

        Button()!.onClick.Invoke();
        yield return Wait.Until(() => GamePages.Current == Overview && MainWindows._instance._nameWindow.text.Contains(team.Name), "Overview for the selected team", 5f);
        MainWindows._instance.GoBack();
        yield return Wait.Until(() => Squad(team) != null && Button() != null, "the same Squad after going back", 5f);

        Button()!.onClick.Invoke();
        foreach (var wait in FollowSquadLink(Overview, team)) yield return wait;
        Set(Mod, "TeamPage", false);
        yield return Wait.Pause(0f);
        Check(Button() == null, "Overview stayed on Squad after it was turned off");
        details = Details(Squad(team))!.GetComponent<RectTransform>();
        Same(size, details.rect.size, "the restored Details size");
        Same(position, details.anchoredPosition, "the restored Details position");
        GamePages.Open("home");

        Button? Button() => Squad(team)?.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == "Overview");
        float Edge(RectTransform rect, float x) => details.parent.InverseTransformPoint(rect.TransformPoint(new Vector3(x, 0f))).x;
    }
}
