using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;

namespace Quality;

/// <summary>The curve of the last twelve months on the Fans page, with a mark for what moved the fans.</summary>
internal sealed class FanCurve
{
    private const float Left = 50f, Right = 947f, Top = 90f, Bottom = 254f, Ground = 292f;
    private const float Around = 14f; // How far the picture goes beyond the first and the last month.
    private const int PictureTop = 60;

    private static Sprite? _picture; // The curve is the same until the next count, so it is made once.
    private static string _drawn = "";

    private readonly FanSight _sight;
    private readonly List<Vector2> _points;
    private readonly List<Rect> _taken = new();

    private FanCurve(FanSight sight)
    {
        _sight = sight;
        var (least, most) = (sight.Months.Min(m => m.All), sight.Months.Max(m => m.All));
        var range = Math.Max(1, Math.Max(most - least, most * 0.02)); // A few fans more are no mountain.
        var last = MonthsIn(sight.Months[^1].Month);
        _points = sight.Months.Select(m => new Vector2(At(MonthsIn(m.Month), last), Bottom - (float)((m.All - least) / range) * (Bottom - Top))).ToList();
    }

    private int MonthsIn(DateTime month) => (month.Year - _sight.Months[0].Month.Year) * 12 + month.Month - _sight.Months[0].Month.Month;
    private static float At(int month, int last) => Left + (Right - Left) * month / last;

    /// <param name="sight">With two months at least.</param>
    internal static void Draw(Transform into, FanSight sight, Color ink) => new FanCurve(sight).Draw(into, ink);

    private void Draw(Transform into, Color ink)
    {
        SquadCards.Draw(into, Picture(), ink, Left - Around, PictureTop, Right - Left + 2f * Around, Ground - PictureTop);
        var last = MonthsIn(_sight.Months[^1].Month);
        for (var i = 0; i <= last; i++)
            OneLine(into, T($"{_sight.Months[0].Month.AddMonths(i):MMM}"), 15f, Hex(0xa9a78f), At(i, last) - 34f, 296f, 68f, 22f, TextAlignmentOptions.Midline, least: Least);

        var (first, now) = (_points[0], _points[^1]);
        Place(24f, 130f, 26f, isAbove: true, out var start);
        OneLine(into, T($"{_sight.Months[0].All:N0}"), 16f, SponsorLook.Pale, start.x, start.y, start.width, start.height, least: Least);
        Place(841f, 130f, 28f, isAbove: true, out var end);
        OneLine(into, T($"{_sight.Months[^1].All:N0}"), 20f, White, end.x, end.y, end.width, end.height, TextAlignmentOptions.MidlineRight, bold: true, least: Least);

        foreach (var mark in _sight.Marks)
        {
            var point = _points[_sight.Months.FindIndex(m => m.Month == mark.Month)];
            var color = mark.Kind switch { FanReason.Signs => SponsorLook.Bar, _ => mark.Change > 0 ? TrainingPage.Good : SponsorLook.Warm };
            var (words, change) = (WordsFor(mark), mark.Change > 0 ? T($"+{mark.Change:N0}") : T($"{mark.Change:N0}"));
            Dot(into, point, color).Tooltip($"{words}: {change}");
            const float width = 180f, height = 48f;
            var (room, fits) = (default(Rect), false);
            // In the middle if it can be, or else beside the dot. The last one is left of the number at the end of the curve.
            foreach (var aside in new[] { -width / 2f, 20f, -width - 20f, -width - 110f })
                foreach (var isAbove in new[] { mark.Change > 0, mark.Change <= 0 })
                    if (!fits) fits = Place(Mathf.Clamp(point.x + aside, 20f, 977f - width), width, height, isAbove, out room);
            if (!fits) continue; // The words are in the tooltip.
            var note = Fill(into, Color.clear, room.x, room.y, width, height).Rect;
            note.name = "Fans mark";
            OneLine(note, words, 17f, White, 0f, 0f, width, 24f, TextAlignmentOptions.Midline, bold: true, least: Least);
            OneLine(note, change, 19f, color, 0f, 23f, width, 25f, TextAlignmentOptions.Midline, bold: true, least: Least);
        }
        if (_sight.Marks.All(m => m.Month != _sight.Months[^1].Month)) Dot(into, now, White);
        if (_sight.Marks.Count == 0) Dot(into, first, White);
    }

    private static string WordsFor(FanMark mark) => mark.Kind switch
    {
        FanReason.Title => T($"{mark.Name} won"),
        FanReason.Signs => T($"{mark.Name} signs"),
        FanReason.Leaves => T($"{mark.Name} leaves"),
        _ => T("Fewer viewers")
    };

    /// <summary>Finds room for words above or below the curve, where they touch neither it nor other words.</summary>
    private bool Place(float x, float width, float height, bool isAbove, out Rect room)
    {
        const float gap = 14f;
        var (highest, lowest) = (float.MaxValue, 0f);
        for (var at = Mathf.Clamp(x, Left, Right); at <= Mathf.Min(x + width, Right); at += 6f)
        {
            var y = HeightAt(at, out _);
            (highest, lowest) = (Mathf.Min(highest, y), Mathf.Max(lowest, y));
        }
        var place = room = new Rect(x, isAbove ? highest - gap - height : lowest + gap, width, height);
        if (place.yMin < 6f || place.yMax > Ground || _taken.Exists(t => t.Overlaps(place))) return false;
        _taken.Add(place);
        return true;
    }

    private static NativePart Dot(Transform into, Vector2 at, Color color)
    {
        const float side = 24f;
        var dot = Fill(into, Color.clear, at.x - side / 2f, at.y - side / 2f, side, side);
        dot.Rect.name = "Fans dot";
        var round = SquadCards.Soft("fans dot", 48, 48, (x, y) => (0.5f - Mathf.Sqrt((x - 0.5f) * (x - 0.5f) + (y - 0.5f) * (y - 0.5f))) * 48f);
        SquadCards.Draw(dot.Rect, round, Hex(0x15130a), 0f, 0f, side, side);
        SquadCards.Draw(dot.Rect, round, color, 4f, 4f, side - 8f, side - 8f);
        return dot;
    }

    /// <summary>The curve between two months is flat at both, so it never goes beyond them.</summary>
    private float HeightAt(float x, out float slope)
    {
        var to = Math.Clamp(_points.FindIndex(p => p.x >= x), 1, _points.Count - 1);
        if (x >= _points[^1].x) to = _points.Count - 1;
        var (a, b) = (_points[to - 1], _points[to]);
        var part = Mathf.Clamp01((x - a.x) / (b.x - a.x));
        slope = 6f * part * (1f - part) * (b.y - a.y) / (b.x - a.x);
        return a.y + (b.y - a.y) * part * part * (3f - 2f * part);
    }

    private Sprite Picture()
    {
        var key = string.Join("|", _points.Select(p => $"{p.x:0.0},{p.y:0.0}"));
        if (_picture != null && _drawn == key) return _picture;
        if (_picture != null)
        {
            UnityEngine.Object.Destroy(_picture.texture);
            UnityEngine.Object.Destroy(_picture);
        }
        var (width, height) = ((int)(Right - Left + 2f * Around), (int)Ground - PictureTop);
        var pixels = new Color32[width * height];
        for (var column = 0; column < width; column++)
        {
            var x = Left - Around + column + 0.5f;
            var y = HeightAt(x, out var slope);
            var beyond = Mathf.Max(0f, Mathf.Max(Left - x, x - Right));
            var steep = 1f / Mathf.Sqrt(1f + slope * slope);
            for (var row = 0; row < height; row++)
            {
                var below = PictureTop + row + 0.5f - y;
                var far = beyond > 0f ? Mathf.Sqrt(beyond * beyond + below * below) : Mathf.Abs(below) * steep;
                var line = 3f - far;
                var glow = far < 13f ? 0.12f * (1f - far / 13f) : 0f;
                var area = beyond == 0f && below > 0f ? 0.3f * (1f - below / (Ground - y)) : 0f;
                var alpha = Mathf.Clamp01(Mathf.Max(line, glow + area));
                // Pictures of the engine begin at the bottom.
                pixels[(height - 1 - row) * width + column] = new Color32 { r = 255, g = 255, b = 255, a = (byte)(alpha * 255f) };
            }
        }
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        texture.SetPixels32(pixels);
        texture.Apply();
        _picture = Sprite.Create(texture, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        _picture.hideFlags = HideFlags.HideAndDontSave;
        _drawn = key;
        return _picture;
    }
}
