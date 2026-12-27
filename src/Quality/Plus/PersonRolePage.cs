using QualityLib;
using UnityEngine;
using static Quality.PersonCharacter;

namespace Quality;

/// <summary>Roles, below Wage history on the Contract tab, for your own players from 29. Drawing it changes nothing.</summary>
internal static class PersonRolePage
{
    private const float Wide = 455f, Right = 473f, Narrow = 440f, First = 41f, Second = 135f, High = 82f;
    private const float Pad = 14f, Dot = 10f, ButtonWide = 134f, ButtonHigh = 34f;

    internal static void Attach() => GameParts.Fill(Plugin.Id, GamePart.PlayerContract, () => Active && PersonSettings.Texts.Value, Draw);

    private static void Draw(FilledPart part, Panel panel)
    {
        if (part.Player is not { } player || !HasRoles(player)) return;
        panel.Box(part.Height, area =>
        {
            NativeUi.Heading(area, T("Roles"));
            Add(area, part, IglRole(player), 0f, First, Wide, T("IGL in matches"));
            Add(area, part, LeadRole(player), Right, First, Narrow, T("Lead the academy team"));
            if (StepRole(player) is { } step) Add(area, part, step, 0f, Second, Wide, step.Title);
        });
    }

    private static void Add(RectTransform area, FilledPart part, Role role, float x, float y, float width, string title = "")
    {
        NativeUi.Panel(area).Place(x, y, width, High);
        CardParts.Diamond(area, role.Color switch
        {
            ButtonColor.Green => TrainingPage.Good,
            ButtonColor.Yellow => TrainingPage.Mid,
            ButtonColor.Red => TrainingPage.Bad,
            _ => TrainingPage.Muted,
        }, x + Pad, y + (High - Dot) / 2f, Dot);
        var left = x + 2f * Pad + Dot;
        var end = x + width - Pad;
        if (role.Click is { } click)
        {
            end -= ButtonWide;
            TrainingPage.SmallButton(area, role.Button, () =>
            {
                click();
                part.Refresh();
            }, ButtonColor.Cyan, end, y + (High - ButtonHigh) / 2f, ButtonHigh, 16f, ButtonWide);
            end -= Pad;
        }
        // An answer still says which role it is about.
        var text = title == "" || role.Text == title ? role.Text : $"<color=#A9B1BE>{title}</color>\n{role.Text}";
        TrainingPage.Lines(area, text, text == role.Text ? 17f : 15f, CardParts.White, left, y + 4f, end - left, High - 8f);
    }
}
