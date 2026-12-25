using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>Settings that make the game itself faster.</summary>
internal sealed class Faster
{
    private readonly ConfigEntry<bool> _market, _messages, _pictures, _trophies, _scouting, _intro, _autosaves, _matchSaves, _fixes;
    private readonly ConfigEntry<int> _pause;

    internal Faster(ConfigFile file)
    {
        const string s = "Speed";
        _pause = file.Bind(s, "PauseBetweenDays", 200, "Milliseconds the game waits after each day. Its own pause is 1000.");
        _market = file.Bind(s, "FasterTransferMarket", true, "Remembers how strong players are while other clubs do their transfers. Results stay the same.");
        _messages = file.Bind(s, "FasterMessages", true, "Draws only what changed when you open an email or a conversation.");
        _pictures = file.Bind(s, "FasterPictures", true, "Remembers which portraits and logos have no custom picture.");
        _trophies = file.Bind(s, "FasterTrophies", true, "Remembers what trophy boards show of past years.");
        _scouting = file.Bind(s, "FasterScouting", true, "Ranks each team once when Scouting opens. Prices stay the same.");
        _intro = file.Bind(s, "SkipIntro", false, "Goes straight to the main menu when the game starts.");
        _autosaves = file.Bind(s, "FewerAutosaves", false, "Saves every three days on ordinary Continue. A crash or power cut can lose more progress.");
        _matchSaves = file.Bind(s, "OneSavePerMatch", false, "Omits an earlier match save when the game saves the result later in the same flow.");
        file.SettingChanged += (_, _) => Apply();
        Apply();
        _fixes = file.Bind(s, "GameFixes", true, "Puts right faults of the game, such as the money when an academy closes and contract emails that never come.");
        _fixes.SettingChanged += (_, _) => GameFixes.On = _fixes.Value;
        GameFixes.On = _fixes.Value;
    }

    private void Apply() => (Speed.PauseBetweenDays, Speed.FasterTransferMarket, Speed.FasterMessages, Speed.FasterPictures, Speed.FasterTrophies, Speed.FasterScouting, Speed.SkipIntro, Speed.FewerAutosaves, Speed.OneSavePerMatch) =
        (_pause.Value / 1000f, _market.Value, _messages.Value, _pictures.Value, _trophies.Value, _scouting.Value, _intro.Value, _autosaves.Value, _matchSaves.Value);

    internal void AddPage() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Speed"))
        .Note(T("Makes the game itself faster."))
        .Header(T("Skipping days"))
        .Slider(T("Pause between days"), _pause, 0, 1000, ms => ms == 1000 ? T("1 s (normal)") : ms == 0 ? T("None") : T($"{ms / 1000f:0.0#} s"), T("The game waits this long after every day, with nothing going on."))
        .Toggle(T("Faster transfer market"), _market, T("The other clubs' transfers take the longest. This stops the game working out the same players' strength again and again."))
        .Toggle(T("Fewer autosaves"), _autosaves, T("Saves every three days on ordinary Continue. Match saves, month changes and the end of a skip still save. A crash or power cut can lose more progress."))
        .Toggle(T("One save per match"), _matchSaves, T("Keeps the save with the result when the game saves twice for a match. Closing the game during a watched match takes you back to the last save before the match, as if it hadn't started."))
        .Header(T("Pages"))
        .Toggle(T("Faster Mail and Talk"), _messages, T("The game draws the whole list again each time you open a message. This draws only the ones that changed."))
        .Toggle(T("Faster portraits and logos"), _pictures, T("Stops the game looking on disk again and again for custom pictures that aren't there."))
        .Toggle(T("Faster trophy boards"), _trophies, T("A club's details and Statistics open every past season to show trophies. This remembers them after the first time."))
        .Toggle(T("Faster Scouting"), _scouting, T("For every price on the list the game ranks that player's whole team again. This ranks each team once. Prices stay the same."))
        .Header(T("Starting the game"))
        .Toggle(T("Skip the intro"), _intro, T("Goes straight to the main menu, without the opening video. Counts from the next start."))
        .Header(T("Faults of the game"))
        .Toggle(T("Fixes for the game"), _fixes, T("Puts right the money when an academy closes, the sponsor goal for a tournament MVP, contract dates after a loan, and notices the game leaves out."));
}
