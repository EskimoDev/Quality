using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class PictureTests
{
    private const string Mod = "eskimodev.quality";
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAA0AAAALAQAAAACMyTrMAAAALElEQVR4AQEhAN7/AKqoAKqoAKqoAKqoAKqoAKqoAKqoAKqoAKqoAKqoAKqo788Oh9SVezYAAAAASUVORK5CYII=";

    internal static void Register() => Tests.Register("speed: custom pictures appear and disappear", Mod, Pictures, fresh: true);

    private static IEnumerable<Wait> Pictures()
    {
        const ImageLoaderType type = ImageLoaderType.PLAYER;
        var id = GlobalValues.DataTeam.GetMainSquadPlayers()[0].Id;
        Check(!string.IsNullOrEmpty(id) && id.IndexOfAny(Path.GetInvalidFileNameChars()) < 0, "the player needs a valid picture key");
        var temporary = Path.Combine(BepInEx.Paths.GameRootPath, "BepInEx", $"quality-pictures-{Guid.NewGuid():N}");
        var root = Path.Combine(temporary, "local");
        var folder = Path.Combine(root, CustomAssetOverride.SubFolder(type));
        var file = Path.Combine(folder, id + ".png");
        var staged = Path.Combine(temporary, "picture.png");
        var originalRoot = CustomAssetOverride.Root;
        var originalPacks = CustomAssetOverride._extraRoots;
        var rect = Ui.Empty(Overlay.Root, "Test portrait");
        rect.gameObject.SetActive(false);
        var image = rect.gameObject.AddComponent<Image>();
        var loader = rect.gameObject.AddComponent<ImageLoader>();

        try
        {
            Directory.CreateDirectory(folder);
            CustomAssetOverride.SetRootForTesting(root);
            Set(Mod, "FasterPictures", false);
            var normal = Draw();
            Check(normal.Enabled && normal.Texture != IntPtr.Zero, "the player's normal portrait is missing");
            Check(!Custom(normal), "the normal portrait has the same dimensions as the test picture");

            foreach (var on in new[] { false, true })
            {
                Set(Mod, "FasterPictures", on);
                var kept = PictureMissPatch.Kept;
                Same(normal, Draw(), "the first portrait without a custom picture");
                Same(normal, Draw(), "the next portrait without a custom picture");
                Check(on == (PictureMissPatch.Kept > kept), on ? "no disk search was saved" : "a disk search was skipped with the option off");

                File.WriteAllBytes(staged, Convert.FromBase64String(Png));
                File.Move(staged, file);
                yield return Wait.Until(() => Custom(Draw()), $"the new portrait with faster pictures {(on ? "on" : "off")}", 3f);
                File.Delete(file);
                Same(normal, Draw(), "the portrait after deleting the custom picture");
                CustomAssetOverride.InvalidateCache(file);
                yield return Wait.Pause(0f);
            }
        }
        finally
        {
            Ui.Remove(rect);
            CustomAssetOverride.InvalidateCache(file);
            CustomAssetOverride.SetRootForTesting(originalRoot);
            CustomAssetOverride._extraRoots = originalPacks;
            if (File.Exists(staged)) File.Delete(staged);
            if (File.Exists(file)) File.Delete(file);
            if (Directory.Exists(folder)) Directory.Delete(folder);
            if (Directory.Exists(root)) Directory.Delete(root);
            if (Directory.Exists(temporary)) Directory.Delete(temporary);
        }

        (bool Enabled, IntPtr Texture, Rect Area) Draw()
        {
            loader.Init(id, type, true);
            var sprite = image.sprite;
            return (image.enabled, sprite == null ? IntPtr.Zero : sprite.texture.Pointer, sprite == null ? default : sprite.rect);
        }

        static bool Custom((bool Enabled, IntPtr Texture, Rect Area) picture) => picture.Enabled && picture.Area.width == 13 && picture.Area.height == 11;
    }
}
