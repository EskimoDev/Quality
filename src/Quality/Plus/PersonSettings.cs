using BepInEx.Configuration;
using QualityLib;

namespace Quality;

internal static class PersonSettings
{
    internal static ConfigEntry<bool> Firm = null!, Texts = null!, Pairs = null!, Academy = null!, Rivals = null!;
    internal static ConfigEntry<AfterBreak> Broken = null!;

    internal static void Load(ConfigFile file, MenuPage menu, ConfigEntry<bool> plus)
    {
        Broken = file.Bind("Quality Plus", "PersonBroken", AfterBreak.NeverAgain, "What someone does whose agreement about the IGL role you broke.");
        PersonCharacter.Load(file, plus);
        Firm = file.Bind("Quality Plus", "PersonFirm", true, "Allow a final refusal instead of eight weeks.");
        Texts = file.Bind("Quality Plus", "PersonTexts", true, "Show what is known about players in this career.");
        Pairs = file.Bind("Quality Plus", "PersonPairs", true, "Include the starting pairs supplied with Quality.");
        Academy = file.Bind("Quality Plus", "PersonAcademyChances", true, "Let an academy player ask for a start after a poor run in the first team.");
        Rivals = file.Bind("Quality Plus", "PersonRivals", true, "Let players become rivals after defeats, over one place or in big finals.");
        var who = PersonCharacter.NewOnly;
        QualityPlus.Switch(menu.SubPage(T("QP Personality")), T("Players have a character"), PersonCharacter.Enabled)
            .Note(T("Quality Plus has to be on too. QP Contracts can stay off."))
            .Note(T("Attributes on a player's page shows what you know. Contract shows the roles of your players from 29."))
            .Choice(T("Who has one"), new[] { T("Everybody"), T("Only players the game creates after you switch this on") },
                () => who.Value ? 1 : 0, i => who.Value = i == 1).Resets(who)
            .Toggle(T("Some can't be won back"), Firm, T("Off: nobody rules out a new contract for good."))
            .Choice(T("After a broken agreement"), new[] { T("Never signs again"), T("12 months"), T("Off") }, () => (int)Broken.Value, i => Broken.Value = (AfterBreak)i,
                T("How long somebody who looks out for the team refuses to sign with you after you break a date.")).Resets(Broken)
            .Toggle(T("Show texts about players"), Texts)
            .Toggle(T("Starting pairs"), Pairs, T("Three publicly known duos are best friends from the start."))
            .Toggle(T("Academy chances"), Academy, T("An academy player can ask for a start after a poor run in the first team."))
            .Toggle(T("Rivalries"), Rivals, T("Players can become rivals after defeats, over one place or in big finals."));
        PersonPage.Attach();
    }

    internal static string Notice(bool on) => on
        ? T("QP Personality keeps the same characters in this career. Players can ask for different terms.")
        : T("QP Personality will rest. The characters and what you have learned stay in this career.");
}
