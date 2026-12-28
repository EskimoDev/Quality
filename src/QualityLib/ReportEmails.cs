using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>What a card of your own gets from one of the game's report emails, beside what the report holds.</summary>
public sealed class ReportEmail
{
    internal ReportEmail(DataEmail email) => Email = email;

    /// <summary>Only read from it, as the game saves it.</summary>
    public DataEmail Email { get; }

    /// <summary>The colour of the line around the card. You can change it while you draw.</summary>
    public Color Frame { get; set; } = new Color32(79, 96, 114, 255);

    /// <summary>
    /// Set this if the letter ends with a heading for the game's own tables, such as "Participants:". With nothing below, it would lead nowhere,
    /// so it is left out on the screen.
    /// </summary>
    public bool HidesHeading { get; set; }

    /// <summary>
    /// Set this if the letter leads to the report, such as "Here is our summary:". Your card is then below it. Otherwise it is above.
    /// </summary>
    public bool IsBelowLetter { get; set; }

    /// <summary>
    /// The game's own view of the report, which is hidden while your card shows. Only look things up in it, such as what a click does there.
    /// </summary>
    public Transform? GameView { get; internal init; }

    /// <summary>
    /// True if a card from <see cref="EmailCards"/> takes the place of this email's letter, such as an article about the first deal in the
    /// transfer news. Yours is then below it, so it can leave out what the other one says.
    /// </summary>
    public bool IsBelowCard { get; internal init; }
}

/// <summary>
/// Cards in place of the game's own view in its report emails, such as the one about the end of a tournament. Each kind of report has a class
/// for what it holds, and one card can be drawn for each.
/// </summary>
public static class ReportEmails
{
    private const string What = "the card in a report email";

    private static readonly EmailCardHost Host = new("QualityReport");
    private static readonly Dictionary<Type, Func<EmailContent, Action<Panel, ReportEmail>?>> Drawings = new();
    private static readonly HashSet<Type> Failed = new();
    private static (EmailView View, DataEmail Email)? _open;
    private static bool _waiting, _replaced;

    /// <summary>
    /// Draws in place of the game's view of these reports, above the letter unless you set <see cref="ReportEmail.IsBelowLetter"/>. Give null to
    /// return to the game's own, which is also shown if yours fails or draws nothing. The email itself never changes.
    /// </summary>
    /// <typeparam name="T">What the report holds, such as <see cref="TournamentFinalContent"/>.</typeparam>
    public static void Draw<T>(Action<Panel, ReportEmail, T>? draw) where T : EmailContent
    {
        if (draw == null) Drawings.Remove(typeof(T));
        else
        {
            if (Drawings.Count == 0) Plugin.Need(Mark("the cards in the game's report emails"), typeof(ReportEmailPatch));
            Drawings[typeof(T)] = content => content.TryCast<T>() is { } own ? (panel, report) => draw(panel, report, own) : null;
        }
        Failed.Remove(typeof(T));
        if (_open is var (_, email) && email.Content?.TryCast<T>() != null) Refresh();
    }

    /// <summary>Draws the open email's card again, after an option changed.</summary>
    public static void Refresh() => Ui.Safely(What, Show);

    /// <summary>The map a club likes to pick first, or null if the report doesn't say.</summary>
    public static MapType? FirstPick(MapStatsReportData report) => MapIn(report, nameof(MapStatsReportData.FPMap));

    /// <summary>The map a club likes to ban first, or null if the report doesn't say.</summary>
    public static MapType? FirstBan(MapStatsReportData report) => MapIn(report, nameof(MapStatsReportData.FBMap));

    // An empty Nullable of the game can't be read as one: that throws. In its memory, whether it has a value comes first, and the value 4 bytes later.
    private static MapType? MapIn(MapStatsReportData report, string field)
    {
        var at = Address(report, field);
        return Marshal.ReadByte(at) == 0 ? null : (MapType)Marshal.ReadInt32(at + 4);
    }

    internal static IntPtr Address(MapStatsReportData report, string field)
    {
        var info = IL2CPP.GetIl2CppField(Il2CppClassPointerStore<MapStatsReportData>.NativeClassPtr, field);
        if (info == IntPtr.Zero) throw new MissingFieldException(nameof(MapStatsReportData), field);
        return report.Pointer + (int)IL2CPP.il2cpp_field_get_offset(info);
    }

    internal static void Shown(EmailView view, DataEmail? email) => Ui.Safely(What, () =>
    {
        Forget();
        if (email?.Content == null || !GameEvents.IsCareerOpen) return;
        _open = (view, email);
        Show();
    });

    /// <summary>The game fills in and turns on its own parts again for the next email.</summary>
    internal static void Forget()
    {
        Host.Forget();
        (_open, _waiting, _replaced) = (null, false, false);
    }

    /// <summary>The card in place of this email's letter was drawn or removed. Nothing happens while another email's report is still open here.</summary>
    internal static void CardChanged(DataEmail email)
    {
        if (_open is var (_, open) && open.Pointer == email.Pointer) Show();
    }

    /// <summary>Runs every frame.</summary>
    internal static void Tick()
    {
        if (_open != null && (_waiting || Host.HasChanged())) Show();
    }

    private static void Show()
    {
        if (_open is not var (view, email)) return;
        if (view == null) { Forget(); return; }
        Restore(view, email);
        var (kind, draw) = Drawings.Select(d => (d.Key, Draw: d.Value(email.Content))).FirstOrDefault(d => d.Draw != null);
        _waiting = draw != null && !view.gameObject.activeInHierarchy; // It has no width yet.
        if (_waiting || draw == null) return;
        try
        {
            Canvas.ForceUpdateCanvases();
            Ui.Font ??= view._subject.font;
            var block = view._contentBlock.transform;
            var parent = block.parent.GetComponent<RectTransform>();
            var margin = parent.GetComponent<LayoutGroup>()?.padding.horizontal ?? 0;
            var report = new ReportEmail(email) { IsBelowCard = EmailCards.ReplacesLetterOf(email), GameView = block };
            var at = report.IsBelowCard ? block.GetSiblingIndex() : Mathf.Min(IndexIn(parent, view._greeting), IndexIn(parent, view._bodyBeforeContent), block.GetSiblingIndex());
            var shown = Host.Show(parent, at, margin, 560f, panel =>
            {
                draw(panel, report);
                return report.Frame;
            });
            if (!shown) { Host.Remove(); return; }
            // The place of the game's own view is between the two parts of the letter.
            if (report.IsBelowLetter) Host.MoveTo(block.GetSiblingIndex());
            _replaced = true;
            view._contentBlock.gameObject.SetActive(false);
            if (report.HidesHeading && view._bodyBeforeContent != null) view._bodyBeforeContent.text = WithoutHeading(email.BodyBeforeContent);
        }
        catch (Exception e)
        {
            Restore(view, email);
            if (Failed.Add(kind)) Plugin.Logger.LogError($"Could not draw the card for {kind.Name}, so the game's own view is shown: {e}");
        }
    }

    private static void Restore(EmailView view, DataEmail email)
    {
        Host.Remove();
        if (!_replaced) return;
        _replaced = false;
        view._contentBlock.gameObject.SetActive(true);
        if (view._bodyBeforeContent != null) view._bodyBeforeContent.text = email.BodyBeforeContent;
    }

    /// <summary>Where a part of the letter is among the children of the email, also if it is inside one of them.</summary>
    private static int IndexIn(Transform parent, Component? part)
    {
        for (var at = part == null ? null : part.transform; at != null; at = at.parent)
            if (at.parent == parent) return at.GetSiblingIndex();
        return int.MaxValue;
    }

    private static string WithoutHeading(string? letter)
    {
        var text = (letter ?? "").TrimEnd();
        var at = text.LastIndexOf('\n');
        if (at < 0) return text;
        var last = Regex.Replace(text[(at + 1)..], "<[^>]+>", "").TrimEnd();
        return last.EndsWith(':') || last.EndsWith('：') ? text[..at].TrimEnd() : text;
    }
}

/// <summary>The same view shows every email, and nothing when none is chosen.</summary>
[HarmonyPatch(typeof(EmailView), nameof(EmailView.Init))]
internal static class ReportEmailPatch
{
    private static void Postfix(EmailView __instance, DataEmail? email) => ReportEmails.Shown(__instance, email);
}
