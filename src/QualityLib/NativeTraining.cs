using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace QualityLib;

// The parts of the game's Training page, and small ones for rows in a table.
public static partial class NativeUi
{
    /// <summary>The game's tick box without a caption, for a row in a table. While it is empty it has a thin edge, so that it is seen as a box.</summary>
    /// <param name="side">How large it is.</param>
    /// <param name="framed">Keeps the edge while it is ticked, for a box that stands alone.</param>
    public static NativeControl<bool> Tick(Transform into, bool on, Action<bool> onChanged, float side = 24f, bool framed = false)
    {
        Ready();
        const float usual = 30f, seen = 0.66f; // What can be seen of the game's box is only about two thirds of its size.
        var holder = Ui.Empty(into, "Tick");
        Native.Size(holder, side, side);
        var size = new Vector2(usual, usual);
        var box = Native.Take("Tick", holder, () =>
        {
            var source = Native.Page<SettingsWindow>()?._fullScreen;
            if (source != null && source.GetComponent<RectTransform>().rect.size is var original && original.x > 1f && original.y > 1f) size = original;
            return source;
        }, model =>
        {
            var original = model.GetComponent<Toggle>();
            (original.onValueChanged, original.group) = (new Toggle.ToggleEvent(), null);
            Native.Size(model, size.x, size.y);
        });
        var native = box != null;
        if (box == null)
        {
            Native.Size(box = Ui.Framed(holder, "Box", Ui.Kind.Field), usual, usual);
            var mark = Ui.Text(box, "<b>X</b>", 20f, Look.Accent, TextAlignmentOptions.Center);
            Ui.Fill(mark.rectTransform, 0f);
            box.gameObject.AddComponent<Toggle>().graphic = mark;
        }
        var full = box.sizeDelta;
        var scale = side / Mathf.Max(full.x, full.y) / (native ? seen : 1f);
        box.localScale = new Vector3(scale, scale, 1f);
        box.anchoredPosition = new Vector2(side - full.x * scale, full.y * scale - side) / 2f; // In the middle, as it is scaled from its corner.
        var edge = Look.IsGame ? Ui.Layer(holder, "Edge", Look.TickEdge, Color.white with { a = 0.35f }).gameObject : null; // The drawn box of the other style has one.
        var toggle = box.GetComponent<Toggle>();
        Set(on);
        toggle.onValueChanged.AddListener((UnityAction<bool>)(Action<bool>)(v => Ui.Safely("a tick box", () =>
        {
            ShowEdge(v);
            onChanged(v);
        })));
        return new(holder, native, () => toggle.isOn, Set);

        void Set(bool value)
        {
            toggle.SetIsOnWithoutNotify(value);
            ShowEdge(value);
        }

        void ShowEdge(bool ticked)
        {
            if (edge != null) edge.SetActive(framed || !ticked);
        }
    }

    /// <summary>The teal mark with a yellow edge that the game puts behind a skill in a plan. Give it the height of the row, and put the words on top of it.</summary>
    public static NativePart SkillMark(Transform into)
    {
        Ready();
        var rect = Ui.Empty(into, "SkillMark");
        Native.Size(rect, 236f, 38f);
        var stripe = Look.IsGame ? Stripe() : null;
        var face = Ui.Layer(rect, "Face", stripe?.Picture ?? Look.FadeRight, stripe?.Color ?? Look.C(0x1B7486)).GetComponent<Image>();
        (face.type, face.preserveAspect) = (Image.Type.Simple, false);
        if (stripe?.Material is { } material && material != null) face.material = material;
        var edge = Ui.Layer(rect, "Edge", null!, Look.C(0xFFE11A));
        (edge.anchorMin, edge.anchorMax, edge.offsetMin, edge.offsetMax) = (Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(4f, 0f));
        return new(rect, stripe != null);
    }

    private static (Sprite Picture, Color Color, Material? Material)? _stripe;

    /// <summary>
    /// The picture and colour of the stripe in the game's Change window. The game only lays that window out when it opens, so the sizes of its
    /// parts say nothing before that. The shape of the picture tells the stripe from the tick and its box, which are about as wide as high.
    /// </summary>
    private static (Sprite Picture, Color Color, Material? Material)? Stripe()
    {
        if (_stripe is { } known && known.Picture != null) return known;
        _stripe = null;
        Ui.Safely("the mark of a skill", () =>
        {
            var lines = PopupCreator._instance is { } popups && popups != null && popups._trainingPopup != null ? popups._trainingPopup._attributes : null;
            if (lines is not { Count: > 0 } || lines[0] == null || lines[0]._bg == null) return;
            var found = lines[0]._bg.GetComponentsInChildren<Image>(true)
                .Where(i => i.enabled && i.sprite != null && i.color.a > 0.01f && i.sprite.rect.width > i.sprite.rect.height * 2f)
                .OrderByDescending(i => i.sprite.rect.width * i.sprite.rect.height).FirstOrDefault();
            if (found == null) return;
            _stripe = (found.sprite, found.color, found.material);
            Plugin.Logger.LogDebug($"The mark of a skill uses the picture {found.sprite.name}.");
        });
        return _stripe;
    }

    private static Sprite? _lock;
    private static float _nextLockSearch;

    /// <summary>The small lock the game shows on a talk that isn't open yet. 14 by 16, without a click of its own.</summary>
    public static NativePart Lock(Transform into)
    {
        Ready();
        const float width = 14f, height = 16f;
        if (_lock == null && Look.IsGame && Time.unscaledTime >= _nextLockSearch)
        {
            _nextLockSearch = Time.unscaledTime + 60f; // It looks through everything, and may not be there yet.
            var owner = Native.Find<TalkButtonLocker>();
            if (owner != null && owner._lockImg != null && owner._lockImg.GetComponentInChildren<Image>(true) is { } picture && picture != null) _lock = picture.sprite;
        }
        var rect = Ui.Empty(into, "Lock");
        Native.Size(rect, width, height);
        if (_lock != null && Look.IsGame)
        {
            Ui.Layer(rect, "Picture", _lock, Color.white).GetComponent<Image>().preserveAspect = true;
            return new(rect, true);
        }
        foreach (var (x, y, w, h) in new[] { (1f, 7f, 12f, 9f), (3f, 1f, 2f, 6f), (9f, 1f, 2f, 6f), (3f, 0f, 8f, 2f) }) Ui.Place(Ui.Layer(rect, "Piece", null!, Look.Soft), x, y, w, h);
        return new(rect, false);
    }

    /// <summary>
    /// The face of a player or member of staff in a square, for a row in a table. The photo of a player or coach is enlarged, as it shows them down
    /// to the waist. That of other staff is shown whole, as it often shows only the head. A right-click opens the game's menu on this person. A left
    /// click still goes to the row.
    /// </summary>
    /// <param name="width">How far to the right the right-click works, such as over the name beside it.</param>
    public static NativePart Face(Transform into, DataUser person, float side, float width = 0f)
    {
        var staff = person.TryCast<DataStaff>();
        var kind = staff != null ? ImageLoaderType.STAFF : ImageLoaderType.PLAYER;
        var rect = Ui.Empty(into, "Face");
        Native.Size(rect, Mathf.Max(side, width), side);
        var frame = Ui.Empty(rect, "Picture");
        Ui.Place(frame, 0f, 0f, side, side);
        frame.gameObject.AddComponent<RectMask2D>();
        var photo = Ui.Empty(frame, "Photo");
        // A coach's photo shows the jersey down to the waist, like a player's.
        var zoom = staff == null || staff.Role == StaffRole.Coach ? 2.2f : 1f;
        Ui.Place(photo, side * (1f - zoom) / 2f, 0f, side * zoom, side * zoom);
        Show(photo.gameObject.AddComponent<Image>(), kind, person.Id, null); // It keeps the photo's shape.
        // The game's menu looks for a picture of someone below the mouse. This one is the same, but see-through.
        var catcher = Ui.Empty(rect, "Person");
        Ui.Fill(catcher, 0f);
        var image = catcher.gameObject.AddComponent<Image>();
        Show(image, kind, person.Id, null);
        (image.color, image.preserveAspect, image.raycastTarget) = (Color.clear, false, true);
        return new(rect, true);
    }

    /// <summary>The photo of a player or member of staff in full. A right-click opens the game's menu on this person.</summary>
    public static NativePart Portrait(Transform into, DataUser person)
    {
        var part = Picture(into, person.TryCast<DataStaff>() != null ? ImageLoaderType.STAFF : ImageLoaderType.PLAYER, person.Id, null);
        part.Rect.GetComponent<Image>().raycastTarget = true;
        return part;
    }

    // A map in the pool and one outside it are in different colours, and the pool changes.
    private static readonly Dictionary<(MapType Map, bool InPool), Material> GreyMaps = new();
    private static readonly Dictionary<(MapType Map, int Percent), Sprite> CutMaps = new();

    /// <summary>
    /// The picture of a map from the game's map practice, with its name on it in the game's letters: at the top with the small wings below, or
    /// alone in the middle of a low picture. The name of a map outside the pool is red. Give the size here, <see cref="Place{T}"/> only moves it.
    /// </summary>
    /// <param name="inColour">In colour as for a map that is practised, or in grey.</param>
    /// <param name="height">Below 100 there is only room for the name. A picture of another shape than the game's is cut off, and not pressed together.</param>
    public static NativePart MapPicture(Transform into, MapType map, bool inColour, float width = 171f, float height = 152f)
    {
        Ready();
        var rect = Ui.Empty(into, $"Map {map}");
        Native.Size(rect, width, height);
        var image = rect.gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        var (rows, inPool) = (Rows(), MapPractice.IsInPool(map));
        // Some pictures are nearly white at the top. On a low one the name is in the middle, so there it reaches down to the edge.
        var isLow = height < 100f;
        Ui.Place(Ui.Layer(rect, "Shade", Look.FadeDown, Color.black with { a = isLow ? 0.8f : 0.7f }), 0f, 0f, width, isLow ? height : height / 2f);
        WriteMapName(rect, rows, map, inPool, width, height);
        if (rows.Find(r => r._map == map) is not { } row || row.mapImg == null || row.mapImg.sprite == null)
        {
            image.color = Look.Tile;
            return new(rect, false);
        }
        image.sprite = Cut(map, row.mapImg.sprite, height / width * 171f / 152f);
        // The game's row has a material that takes the colour out while the map isn't practised, and keeps changing it. So this keeps one that is grey.
        if (!inColour)
        {
            if (!GreyMaps.TryGetValue((map, inPool), out var grey) || grey == null)
            {
                // The rows get their materials when the game fills them for the first time, which is what its own tab does.
                if (row._ownMaterial == null || row.isActiveInPool != inPool) Ui.Safely("the pictures of the maps", () => Practice()?.Renew());
                var model = !row.picked && row.isActiveInPool == inPool ? row : rows.Find(r => !r.picked && r.isActiveInPool == inPool && r._ownMaterial != null);
                if (model != null && model._ownMaterial != null) GreyMaps[(map, inPool)] = grey = new Material(model._ownMaterial) { hideFlags = HideFlags.HideAndDontSave };
            }
            if (grey != null) image.material = grey;
            else image.color = new Color(0.45f, 0.47f, 0.5f, 1f);
        }
        return new(rect, true);
    }

    /// <summary>The name as the game's own page writes it, which has pictures 150 wide.</summary>
    private static void WriteMapName(RectTransform rect, List<OneMapTrainRow> rows, MapType map, bool inPool, float width, float height)
    {
        const float line = 60f;
        var scale = width / 150f;
        var hasWings = height >= 100f;
        var middle = hasWings ? 27f * scale : height / 2f;
        var part = Native.Take("MapName", rect, () => rows.Find(r => r._nameText != null)?._nameText, model =>
        {
            foreach (var layout in model.GetComponents<LayoutElement>()) UnityEngine.Object.DestroyImmediate(layout);
            foreach (var fitter in model.GetComponents<ContentSizeFitter>()) UnityEngine.Object.DestroyImmediate(fitter);
            for (var i = model.childCount - 1; i >= 0; i--) Native.Drop(model.GetChild(i));
            var words = model.GetComponent<TMP_Text>();
            var size = words.fontSize * model.localScale.y;
            (words.enableAutoSizing, words.fontSize, words.margin, words.raycastTarget) = (false, size, Vector4.zero, false);
            (words.alignment, words.textWrappingMode, words.overflowMode) = (TextAlignmentOptions.Capline, TextWrappingModes.NoWrap, TextOverflowModes.Overflow);
            model.localScale = Vector3.one;
        });
        TMP_Text text;
        if (part != null) text = part.GetComponent<TMP_Text>();
        else
        {
            text = Ui.Text(rect, "", 28f, Look.Text, TextAlignmentOptions.Capline);
            (text.name, text.fontStyle, text.textWrappingMode) = ("MapName", FontStyles.Bold, TextWrappingModes.NoWrap);
        }
        (text.text, text.color) = ($"{map}".ToUpperInvariant(), inPool ? Color.white : OneMapTrainRow.OutOfPoolNameColor);
        text.fontSize *= scale;
        var (wide, room) = (text.GetPreferredValues(text.text, 10000f, 0f).x, width - 10f);
        if (wide > room) text.fontSize *= room / wide;
        Ui.Place(text.rectTransform, 0f, middle - line / 2f, width, line);

        // The game only shows the wings for maps in the pool.
        if (!hasWings || !inPool || rows.Find(r => r.active_ic != null && r.active_ic.sprite != null)?.active_ic is not { } art) return;
        var wings = Ui.Empty(rect, "MapWings");
        var picture = wings.gameObject.AddComponent<Image>();
        Ui.CopyImage(art, picture);
        (picture.preserveAspect, picture.raycastTarget) = (true, false);
        var own = art.rectTransform.rect.size;
        var shape = (own is { x: > 10f and < 90f, y: > 3f and < 40f } ? own : new Vector2(36f, 12f)) * scale;
        Ui.Place(wings, (width - shape.x) / 2f, 60f * scale - shape.y / 2f, shape.x, shape.y);
    }

    /// <summary>The middle of a map's picture, for one of another shape. A mask wouldn't do, as the game's grey material may not follow it.</summary>
    /// <param name="share">How much of its height is needed. Above 1 the sides are cut off instead.</param>
    private static Sprite Cut(MapType map, Sprite whole, float share)
    {
        if (share is > 0.98f and < 1.02f) return whole;
        var key = (map, Mathf.RoundToInt(share * 100f));
        if (CutMaps.TryGetValue(key, out var known) && known != null) return known;
        CutMaps[key] = whole; // If it can't be cut, the whole one is shown.
        Ui.Safely("a cut picture of a map", () =>
        {
            var area = whole.textureRect;
            var (wide, high) = share < 1f ? (area.width, area.height * share) : (area.width / share, area.height);
            var part = Sprite.Create(whole.texture, new Rect(area.x + (area.width - wide) / 2f, area.y + (area.height - high) / 2f, wide, high), new Vector2(0.5f, 0.5f));
            part.hideFlags = HideFlags.HideAndDontSave;
            CutMaps[key] = part;
        });
        return CutMaps[key];
    }

    private static MapTrainingView? Practice() =>
        MainWindows._instance is { } windows && windows != null && windows._training != null && windows._training.TryCast<TrainingWindow>() is { } page && page._mapTraining != null ? page._mapTraining : null;

    private static List<OneMapTrainRow> Rows() => (Practice()?._rows).Snapshot().Where(r => r != null).ToList();
}
