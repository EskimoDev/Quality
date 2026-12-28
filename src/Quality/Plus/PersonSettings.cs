using BepInEx.Configuration;
using QualityLib;

namespace Quality;

internal static class PersonSettings
{
    internal static ConfigEntry<bool> Firm = null!, Texts = null!;
    internal static ConfigEntry<AfterBreak> Broken = null!;

    internal static void Load(ConfigFile file, MenuPage menu, ConfigEntry<bool> plus)
    {
        Broken = file.Bind("Quality Plus", "PersonBroken", AfterBreak.NeverAgain, "What someone does whose agreement about the IGL role you broke.");
        PersonCharacter.Load(file, plus);
        Firm = file.Bind("Quality Plus", "PersonFirm", true, "Allow a final refusal instead of eight weeks.");
        Texts = file.Bind("Quality Plus", "PersonTexts", true, "Show what is known about players in this career.");
        var who = PersonCharacter.NewOnly;
        QualityPlus.Switch(menu.SubPage(T("QP Personality")), T("Players have a character"), PersonCharacter.Enabled)
            .Note(T("Quality Plus has to be on too. QP Contracts can stay off."))
            .Note(T("Attributes on a player's page shows what you know. Contract shows the roles of your players from 29."))
            .Choice(T("Who has one"), new[] { T("Everybody"), T("Only players the game creates after you switch this on") },
                () => who.Value ? 1 : 0, i => who.Value = i == 1).Resets(who)
            .Toggle(T("Some can't be won back"), Firm, T("Off: nobody rules out a new contract for good."))
            .Choice(T("After a broken agreement"), new[] { T("Never signs again"), T("12 months"), T("Off") }, () => (int)Broken.Value, i => Broken.Value = (AfterBreak)i,
                T("How long somebody who looks out for the team refuses to sign with you after you break a date.")).Resets(Broken)
            .Toggle(T("Show texts about players"), Texts);
        PersonPage.Attach();
    }

    internal static string Notice(bool on) => on
        ? T("QP Personality keeps the same characters in this career. Players can ask for different terms.")
        : T("QP Personality will rest. The characters and what you have learned stay in this career.");
}
