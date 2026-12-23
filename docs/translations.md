---
title: Other languages
nav_order: 4.7
---

# Other languages

QualityLib shows your mod in the language the player picked in the game. You write English in your code, and the other languages are text files next to your DLL. A text that isn't in the file stays English, and without any file nothing changes.

```csharp
private static readonly Translations Words = Translations.Of(Id);

Messages.Show(Words.Text($"{player.Nick} is player of the match."));
```

The game has English and 20 other languages: `de`, `es`, `fr`, `hr`, `hu`, `it`, `ja`, `kk`, `ko`, `nl`, `pl`, `pt-BR`, `ro`, `ru`, `sk`, `sl`, `sv`, `tr`, `uk` and `zh-Hans`. Only the file of the language in use is read, and only once a text is needed.

## Set it up

Copy [`Words.cs`](https://github.com/EskimoDev/Quality/blob/main/src/Quality/Words.cs) into your mod and change the namespace in its two places. Then `T` works in every file:

```csharp
ModMenu.Page(Id, "My mod")
    .Toggle(T("Cheer wins"), cheer, T("Shows a message when the main team wins."));

Messages.Show(T($"We won! That makes {wins}."));
panel.Note(T(days, "1 day left", $"{days} days left"));
```

- **Wrap every text the player sees**, and give `T` the text itself. `T(won ? "Won" : "Lost")` can't be collected; write `won ? T("Won") : T("Lost")`.
- **Whole sentences.** Don't glue parts together, because other languages use another order. The parts in braces can move, but they are put in as they are.
- **Numbers:** `T(number, "1 day", $"{number} days")`. Russian has three forms and Slovenian four. They all get the braces of the second text.
- **Numbers and dates with a format** go through `T` too: `T($"{amount:N0}")`, `T($"{date:d MMM yyyy}")`. Numbers then look like the game's, and dates get the player's months and order.
- **Not for** log lines, names of settings, or anything you save or compare. If a name has to stay English in your code but is shown in the menu, use `Mark("...")`.

## When the language is known

The game picks its language after the mods have loaded, and the player can change it at any time.

- What you ask for while your mod loads is English. Menu rows, page names, panel titles and buttons are looked up again each time they are shown, so they need nothing more.
- Don't keep a translated text in a `static readonly` field. Make it a property instead: `static string[] Tabs => new[] { T("Rating"), T("Matches") };`
- `Translations.Changed` tells you about a new language. You only need it for a text you keep on screen yourself.
- An email stays in the language it was sent in.

`Translations.Language` is the game's code, such as `de-DE`. `Translations.Culture` writes numbers and months the way the game does, and `Translations.Country("Germany")` gives the game's own name for a country.

## Make the files

The tool in the Quality repository collects your texts. It needs only the .NET SDK:

```
dotnet run --project tools/texts -- "D:\My mod" --new de ru
```

That writes `translations/de.po` and `translations/ru.po` in your source folder, with every text and a note on where it is used. Fill in the lines after `msgstr` with any text editor or a free program such as Poedit. Run it again without `--new` after you change your code: it adds new texts, removes old ones and keeps the rest. If you change the English of a text, its translation is dropped, because it may not fit any more.

It also checks the files, and ends with an error if something is wrong: a missing `{0}`, too few forms, another number of new lines, or text put together before it reached `T`. `--check` changes nothing.

Ship the `translations` folder next to your DLL, so `BepInEx/plugins/MyMod/MyMod.dll` and `BepInEx/plugins/MyMod/translations/de.po`. Give your mod a folder of its own. In your `.csproj`:

```xml
<ItemGroup><None Include="translations/*.po" CopyToOutputDirectory="PreserveNewest" /></ItemGroup>
```

A text that isn't in your files is looked up in QualityLib's, which has common ones such as "Close", "Always" and the names of the game's pages.

## Try it

With [the test tools](test-tools):

| Command | What it does |
|---|---|
| `language ru` | Shows the game in another language until it closes. Your own game's setting isn't touched. |
| `shots em26` | Takes a picture of every page and warns about text that doesn't fit and letters the font doesn't have. |
| `language pretend`, then `shots em26` | Puts every translated text in brackets and lists the ones you forgot. |
