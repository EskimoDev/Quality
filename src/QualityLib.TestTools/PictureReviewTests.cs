using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class PictureReviewTests
{
    private const string Mod = "eskimodev.quality";
    private static string? _key;
    private static Sprite? _picture;

    internal static void Register()
    {
        // Stands in for another mod that adds pictures. It does nothing until a test gives it one.
        new Harmony(Plugin.Id + ".pictures").Patch(AccessTools.Method(typeof(CustomAssetOverride), nameof(CustomAssetOverride.TryLoadOverride)),
            prefix: new HarmonyMethod(typeof(PictureReviewTests), nameof(OtherMod)) { priority = Priority.First });
        Tests.Register("speed: pictures from another mod and many changes at once", Mod, Pictures, fresh: true);
    }

    private static bool OtherMod(string? key, ref Sprite? sprite, ref bool __result)
    {
        if (_picture == null || key != _key) return true;
        sprite = _picture;
        __result = true;
        return false;
    }

    private static IEnumerable<Wait> Pictures()
    {
        const ImageLoaderType type = ImageLoaderType.PLAYER;
        var id = GlobalValues.DataTeam.GetMainSquadPlayers()[0].Id;
        var root = Path.Combine(BepInEx.Paths.GameRootPath, "BepInEx", $"quality-pictures-{Guid.NewGuid():N}");
        var folder = Path.Combine(root, CustomAssetOverride.SubFolder(type));
        var originalRoot = CustomAssetOverride.Root;
        var texture = new Texture2D(13, 11);
        var picture = Sprite.Create(texture, new Rect(0f, 0f, 13f, 11f), new Vector2(0.5f, 0.5f));
        var rect = Ui.Empty(Overlay.Root, "Test portrait");
        rect.gameObject.SetActive(false);
        var image = rect.gameObject.AddComponent<Image>();
        var loader = rect.gameObject.AddComponent<ImageLoader>();

        try
        {
            Directory.CreateDirectory(folder);
            CustomAssetOverride.SetRootForTesting(root);
            foreach (var on in new[] { false, true })
            {
                Set(Mod, "FasterPictures", on);
                var kept = PictureMissPatch.Kept;
                Check(!Custom(), "the player already has the test picture");
                Check(!Custom(), "the player already has the test picture");
                Check(on == (PictureMissPatch.Kept > kept), on ? "no disk search was saved" : "a disk search was skipped with the option off");

                (_key, _picture) = (id, picture);
                Check(Custom(), $"another mod's picture was hidden with faster pictures {(on ? "on" : "off")}");
                _picture = null;
                Check(!Custom(), "the other mod's picture stayed");
            }

            // Far more than the file watcher can hold.
            for (var i = 0; i < 1000; i++) File.WriteAllText(Path.Combine(folder, $"{new string('x', 80)}{i}.txt"), "");
            yield return Wait.Pause(1f);
            var before = PictureMissPatch.Kept;
            yield return Wait.Until(() => !Custom() && PictureMissPatch.Kept > before, "faster pictures to go on after many changes", 3f);
        }
        finally
        {
            _picture = null;
            Ui.Remove(rect);
            CustomAssetOverride.SetRootForTesting(originalRoot);
            UnityEngine.Object.Destroy(picture);
            UnityEngine.Object.Destroy(texture);
            if (Directory.Exists(root)) Directory.Delete(root, true); // Made above, with a name of its own.
        }

        bool Custom()
        {
            loader.Init(id, type, true);
            var sprite = image.sprite;
            return sprite != null && sprite.rect.width == 13f && sprite.rect.height == 11f;
        }
    }
}
