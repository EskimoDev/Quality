---
title: Correct a translation
nav_order: 2.5
---

# Correct a translation

Quality follows the language you picked in the game's settings. The translations were made by a machine and most of them haven't been read by anyone who speaks the language, so there will be mistakes. Corrections are very welcome, also a single word.

## The files

Each language has two text files on GitHub, one for each part of the mod:

- [Quality](https://github.com/EskimoDev/Quality/tree/main/src/Quality/translations): its options, pages, windows and emails
- [QualityLib](https://github.com/EskimoDev/Quality/tree/main/src/QualityLib/translations): the menu itself, dates and messages of the library

`de.po` is German, `ru.po` Russian, `zh-Hans.po` Simplified Chinese, and so on. A text looks like this:

```
#. Option in the menu
#: StopSkip.cs
msgid "A contract is about to end"
msgstr "Ein Vertrag endet bald"
```

`msgid` is the English text. `msgstr` is the translation, and the only line to change.

## Send a correction

1. Open the file on GitHub and click the pencil. You need a free GitHub account.
2. Press Ctrl+F and search for the text you saw in the game.
3. Change the words between the quotes after `msgstr`.
4. Click **Commit changes**, then **Propose changes**, and create the pull request.

Or [open an issue](https://github.com/EskimoDev/Quality/issues/new) with the text you saw and what it should be. That is just as good.

## What to keep

- **`{0}`, `{1}`:** the game puts a name, a number or a date there. The line above says which. They may move to another place in the sentence, but none may go missing.
- **`\n`:** a new line. A quotation mark inside a text is written `\"`.
- **The length:** notes such as "at most 10 letters" are there because the column or button isn't wider.
- **The game's words:** use the same word as the game for things like roster, morale or tier.

Some texts depend on a number and have a line for each form your language has:

```
msgid "1 day"
msgid_plural "{0} days"
msgstr[0] "{0} день"
msgstr[1] "{0} дня"
msgstr[2] "{0} дней"
```

The `Plural-Forms` line at the top of the file says which numbers use which form.

## Try it in the game first

The same files are in `BepInEx/plugins/Quality/translations` and `BepInEx/plugins/QualityLib/translations` in your game folder. Change one with a text editor, save it and start the game again. If a line can't be read, for example because a quote is missing, that text stays English and the log says which line it is. An update of Quality replaces these files, so send your correction as well.

A text without a translation is shown in English.
