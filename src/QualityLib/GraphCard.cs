using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace QualityLib;

// Everything that places and shows GraphPoint.Card is in this file. Once the graph shows it itself, delete the file and its line in FramePatch.
public sealed partial class Panel
{
    /// <summary>The same for a list, whose points can also have a <see cref="GraphPoint.Card"/>.</summary>
    public Panel Graph(List<GraphPoint> points, Func<double, string>? format = null, bool lowIsBest = false, float height = 60f, IEnumerable<(string Team, IReadOnlyList<double> Values)>? others = null, string? team = null)
    {
        Graph((IReadOnlyList<GraphPoint>)points, format, lowIsBest, height, others, team);
        if (points.Count > 1 && points.Any(p => p.Card != null)) GraphCard.Watch(_box.GetChild(_box.childCount - 1), points);
        return this;
    }
}

/// <summary>Shows the card of the point under the mouse. There is only one, made when it is first needed.</summary>
internal static class GraphCard
{
    private const float Width = 528f, Away = 14f, Edge = 8f;

    private sealed record Watched(RectTransform Area, List<(CanvasRenderer Dot, Action<Panel> Draw)> Points);

    private static readonly List<Watched> Graphs = new();
    private static Watched? _of;
    private static int _at;
    private static RectTransform? _canvas;
    private static NativePart? _card;

    internal static void Watch(Transform area, List<GraphPoint> points)
    {
        var parts = Enumerable.Range(0, area.childCount).Select(i => area.GetChild(i)).ToList();
        var (dots, tips) = (parts.Where(p => p.name == "Point").ToList(), parts.Where(p => p.name == "Value").ToList());
        // Points close together only react to the mouse if they have a text.
        var drawn = dots.Count == points.Count ? points : points.Where(p => p.Tip != null).ToList();
        if (dots.Count != drawn.Count || tips.Count != drawn.Count) return;

        var watched = new List<(CanvasRenderer, Action<Panel>)>();
        for (var i = 0; i < drawn.Count; i++)
        {
            if (drawn[i].Card is not { } draw) continue;
            tips[i].gameObject.SetActive(false); // The card is there instead.
            watched.Add((dots[i].GetComponent<CanvasRenderer>(), draw));
        }
        if (watched.Count > 0) Graphs.Add(new(area.GetComponent<RectTransform>(), watched));
    }

    internal static void Tick()
    {
        if (Graphs.Count == 0) return;
        Graphs.RemoveAll(g => g.Area == null);
        if (_of != null && (!Graphs.Contains(_of) || !IsOpen(_of))) Remove();
        foreach (var graph in Graphs)
        {
            if (!IsOpen(graph)) continue;
            // The graph lights the dot of the point under the mouse.
            var at = graph.Points.FindIndex(p => p.Dot.GetColor().a > 0f);
            if (at < 0) continue;
            Show(graph, at);
            return;
        }
        if (_card is { Exists: true }) _card.Visible = false;
    }

    // The game parks some pages outside the view instead of closing them.
    private static bool IsOpen(Watched graph) => graph.Area.gameObject.activeInHierarchy && graph.Area.GetComponentInParent<Windows>() is not { IsShown: false };

    private static void Show(Watched graph, int at)
    {
        if (_of != graph || _at != at || _canvas == null)
        {
            Remove();
            var canvas = graph.Area.GetComponentInParent<Canvas>();
            if (canvas == null) return;
            // Outside the scroll area, which would cut it off.
            _canvas = canvas.rootCanvas.GetComponent<RectTransform>();
            (_of, _at) = (graph, at);
            var drawn = false;
            _card = NativeUi.Bubble(_canvas, Width, panel => Ui.Safely("the card of a graph", () => { graph.Points[at].Draw(panel); drawn = panel.ContentHeight > 0f; }));
            _card.Rect.name = "GraphCard";
            if (!drawn) { _card.Remove(); _card = null; }
        }
        if (_card is not { Exists: true }) return;
        _card.Visible = true;

        var screen = _canvas.rect;
        var dot = _canvas.InverseTransformPoint(graph.Points[at].Dot.transform.position);
        var (x, y) = (dot.x - screen.xMin, screen.yMax - dot.y);
        var (wide, deep) = (_card.Rect.sizeDelta.x, _card.Rect.sizeDelta.y);
        var top = y - deep - Away;
        if (top < Edge) top = Math.Min(y + Away, screen.height - deep - Edge);
        Ui.Place(_card.Rect, Mathf.Clamp(x - wide / 2f, Edge, screen.width - wide - Edge), top, wide, deep);
    }

    private static void Remove()
    {
        if (_card is { Exists: true }) _card.Remove();
        (_of, _canvas, _card) = (null, null, null);
    }
}
