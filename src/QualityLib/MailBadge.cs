using System;
using System.Linq;
using HarmonyLib;

namespace QualityLib;

public enum MailBadge { ToAnswer, ToAnswerAndClub, AllUnread }

[HarmonyPatch(typeof(UnreadEmailIndicatorDefinition), nameof(UnreadEmailIndicatorDefinition.ShouldShow))]
internal static class MailBadgePatch
{
    internal static MailBadge Mode = MailBadge.AllUnread;

    internal static void Apply(MailBadge mode)
    {
        if (mode != MailBadge.AllUnread) Plugin.Need(Mark("the mail badge"), typeof(MailBadgePatch));
        Mode = mode;
        if (!GameEvents.IsCareerOpen) return;
        Ui.Safely("the mail badge", () =>
        {
            foreach (var indicator in UnityEngine.Resources.FindObjectsOfTypeAll<Indicator>())
                if (indicator.gameObject.scene.IsValid() && indicator._definition?.TryCast<UnreadEmailIndicatorDefinition>() != null)
                    indicator.Renew();
        });
    }

    private static void Postfix(UnreadEmailIndicatorDefinition __instance, ref bool __result)
    {
        try
        {
            if (Mode == MailBadge.AllUnread) return;
            var count = 0;
            var emails = DataEmails.Emails;
            var open = EmailCards.Unanswered().Select(e => e.Pointer).ToHashSet();
            for (var i = 0; i < emails.Count; i++)
            {
                var email = emails[i];
                if (email == null) continue;
                if (email.IsActive || open.Contains(email.Pointer) || Mode == MailBadge.ToAnswerAndClub && email.IsIncoming && !email.IsRead
                    && MailPage.GroupOf(email) is not (MailGroup.TransferNews or MailGroup.AwardsAndRankings)) count++;
            }
            __instance._count = count;
            __result = count > 0;
        }
        catch (Exception e) { MailFacts.Warn(e); }
    }
}
