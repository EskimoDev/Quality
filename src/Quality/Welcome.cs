using System.IO;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>Tells a new player once what Quality does, and that it answers nothing until they choose so.</summary>
internal sealed class Welcome
{
    private readonly ConfigEntry<bool> _answered;
    private readonly Options _options;
    private MenuPage? _page; // Skip day, where the answers are.
    private readonly MenuPage _window =ModMenu.Window(Plugin.Id, Mark("Welcome to Quality")).Choices(520f, close: false);

    internal Welcome(ConfigEntry<bool> answered, Options options)
    {
        (_answered, _options) = (answered, options);
        // Until one of its buttons was pressed. Someone who closed it, or whose game crashed, may not have read it.
        GameEvents.CareerOpened += () => { if (!_answered.Value) GamePages.WhenFree("home", () => { if (!_answered.Value && !GlobalValues.IsTutorial) Show(); }); };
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
        page.Button(T("Answer the simplest prompts for me"), T("Quick setup"), Show).Resets(_answered);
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
                T("Changes nothing. You still get every prompt, and can choose answers later."));
        ModMenu.Open(_window);

        void Answer(System.Action then)
        {
            _answered.Value = true;
            then();
        }
    }
}
