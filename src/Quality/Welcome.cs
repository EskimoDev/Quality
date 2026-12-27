using System.IO;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>Tells a new player once what Quality does, and that it answers nothing until they choose so.</summary>
internal sealed class Welcome
{
    private readonly ConfigEntry<bool> _answered, _plusSeen;
    private readonly Options _options;
    private MenuPage? _page; // Skip day, where the answers are.
    private readonly MenuPage _window =ModMenu.Window(Plugin.Id, Mark("Welcome to Quality")).Choices(640f, close: false);

    internal Welcome(ConfigEntry<bool> answered, ConfigEntry<bool> plusSeen, Options options)
    {
        (_answered, _plusSeen, _options) = (answered, plusSeen, options);
        // Until one of its buttons was pressed. Someone who closed it, or whose game crashed, may not have read it.
        GameEvents.CareerOpened += () =>
        {
            if (_answered.Value && _plusSeen.Value) return;
            GamePages.WhenFree("home", () =>
            {
                if (GlobalValues.IsTutorial) return;
                if (!_answered.Value) Show();
                else if (!_plusSeen.Value) ShowPlus();
            });
        };
    }

    /// <summary>
    /// Whether someone knows about Quality Plus. New players read about it in the message for them. Seen is the default, so that "Reset page" doesn't
    /// bring it back, and a file without the setting is from before Quality Plus.
    /// </summary>
    internal static ConfigEntry<bool> BindPlusSeen(ConfigFile file)
    {
        const string key = "QualityPlusSeen";
        var isKnown = File.Exists(file.ConfigFilePath) && File.ReadAllText(file.ConfigFilePath).Contains(key);
        var seen = file.Bind("Start", key, true, "Whether the message about Quality Plus was shown, or the one for new players was answered.");
        if (!isKnown) seen.Value = false;
        return seen;
    }

    /// <summary>
    /// Has to be the first setting, because that one creates the file. Answered is the default, so that it stays away from everyone who updates,
    /// and "Reset page" doesn't bring it back.
    /// </summary>
    internal static ConfigEntry<bool> BindAnswered(ConfigFile file)
    {
        var isNew = !File.Exists(file.ConfigFilePath);
        var answered = file.Bind("Start", "WelcomeAnswered", true, "Whether a button of the message for new players was pressed. It comes back with each career until then.");
        if (isNew) answered.Value = false;
        return answered;
    }

    /// <summary>Opens the message again, for someone who wants the quick setup after all.</summary>
    internal void AddRow(MenuPage page)
    {
        _page = page;
        page.Button(T("Answer the simplest prompts for me"), T("Quick setup"), Show).Resets(_answered, _plusSeen);
    }

    /// <summary>For players who had Quality before Quality Plus. It comes once, so it counts as seen as soon as it is there.</summary>
    private void ShowPlus()
    {
        _plusSeen.Value = true;
        ModMenu.Open(ModMenu.Window(Plugin.Id, T("New: Quality Plus")).Choices(380f)
            .Note(T("Quality now has a second mod inside it. Quality Plus changes how the game plays, starting with contracts: release clauses, bonuses, promised places and loans with an option to buy. Players can also have a character of their own."))
            .Note(T("It is off, and your career is unchanged. You find it under Settings, Quality, Quality Plus."))
            .WindowAction(T("Show me"), QualityPlus.Show, () => true).LastButton(T("Not now"), () => ModMenu.Close()));
    }

    private void Show()
    {
        _window.Clear()
            .Note(T("Quality can answer routine prompts for you when you press Continue or skip, and it adds ratings, statistics and new pages. It answers nothing until you choose it. You find everything under Settings, then Quality."))
            .Button(T("Answer the simplest prompts for me"), T("Quick setup"), () => { _options.QuickSetup(); Answer(ModMenu.Close); },
                T("Sets three answers. Income and sponsor emails: Confirm. Sponsor goal rewards: Claim. Sick or injured: Acknowledge. They cost nothing, and everything else stays on \"Ask me\"."))
            .Button(T("Pick each answer myself"), T("Choose myself"), () => Answer(() => ModMenu.Open(_page)),
                T("Opens Quality's options."))
            .Button(T("Leave it as it is"), T("Keep asking me"), () => Answer(ModMenu.Close),
                T("Changes nothing. You still get every prompt, and can choose answers later."))
            .Button(T("Want the game itself to change?"), T("Show me"), () => Answer(QualityPlus.Show),
                T("Quality Plus is a second mod inside Quality. It adds release clauses, bonuses, promises and options to buy to contracts, and can give each player a character. It is off until you switch it on, under Settings, Quality, Quality Plus."));
        ModMenu.Open(_window);

        void Answer(System.Action then)
        {
            _answered.Value = _plusSeen.Value = true;
            then();
        }
    }
}
