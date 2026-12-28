using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class PlusLogoTests
{
    internal static void Register()
    {
        TestCommands.Register("plussettings", "Open Quality Plus on Settings for a picture.", _ => ModMenu.Open(ModMenu.Pages.Single(p => p.ModId == Plus)));
        Tests.BuiltIn("plus: logo and settings", Mod, SettingsPage);
    }

    private static IEnumerable<Wait> SettingsPage()
    {
        var style = Look.Style;
        try
        {
            foreach (var look in new[] { MenuStyle.EM26, MenuStyle.System })
            {
                Look.Style = look;
                foreach (var wait in TestCommands.Run("plussettings")) yield return wait;
                yield return Wait.Pause(0f);
                Same("Settings", MenuWindow.Current?.Page.Title, "the Quality Plus page");
                var button = Overlay.Root.GetComponentsInChildren<Button>().Single(b => b.name == "Quality Plus");
                var content = button.GetComponentInParent<ScrollRect>().content;
                var logo = content.GetComponentsInChildren<Image>().Single(i => i.name == "Picture" && i.enabled && i.sprite != null);
                Same(new Vector2(414f, 288f), logo.sprite.rect.size, "the player's logo");
                Check(logo.preserveAspect && !logo.raycastTarget && logo.color == Color.white, "the logo is stretched, clickable or tinted");
                Check(logo.rectTransform.anchoredPosition == Vector2.zero && logo.rectTransform.rect.height is >= 80f and <= 110f
                    && -button.transform.parent.GetComponent<RectTransform>().anchoredPosition.y > logo.rectTransform.rect.height,
                    "the logo isn't above the settings");

                Same(0, Visible("In this career"), "career switches with Quality Plus off");
                ModesTests.Click("Quality Plus");
                Same(1, Visible("In this career"), "career switches after switching on");
                ModesTests.Click("Reset");
                Same(0, Visible("In this career"), "career switches after Reset page");
                ModMenu.Close();
            }
        }
        finally
        {
            ModMenu.Close();
            Look.Style = style;
        }
    }
}
