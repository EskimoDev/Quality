using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.PersonNumbers;

namespace Quality;

internal static partial class PersonCharacter
{
    private const string WordName = "Words";
    private const string WordCard = "person-words";

    private enum Preference { None, Builder, Competitor, Planner, Explorer, Guide, Specialist }

    // Keep each finding, including who made it. A later report can qualify an older one without replacing it.
    private sealed class Finding : Unread
    {
        public Preference Word { get; set; } = (Preference)(-1);
        public string By { get; set; } = "";
        public int Day { get; set; }
    }

    private sealed class Study : Unread
    {
        public long Progress { get; set; }
        public bool Faster { get; set; }
        public List<Finding> Found { get; set; } = new();

        internal bool Valid(int day) => Progress is >= 0 and < FullWord && Found != null && Found.Count <= WordLimit
            && Found.All(f => f != null && Enum.IsDefined(f.Word) && !string.IsNullOrWhiteSpace(f.By) && f.Day > 0 && f.Day <= day)
            && (Found.Count < 2 || Found[0].Day < Found[1].Day && Found[0].Word != Found[1].Word && Found.All(f => f.Word != Preference.None));
    }

    private sealed class WordSection : Section
    {
        public Dictionary<string, Dictionary<string, Study>> Clubs { get; set; } = new();

        protected override bool Fits(int today) => Day > 0 && !string.IsNullOrWhiteSpace(Club) && Clubs != null
            && Clubs.All(c => !string.IsNullOrWhiteSpace(c.Key) && c.Value != null
                && c.Value.All(p => !string.IsNullOrWhiteSpace(p.Key) && p.Value?.Valid(Day) == true));
    }

    // Trait already knows which leans were blocked. The first four scores are signed hundredths.
    // OrderByDescending keeps Aim before Roots before Voice on ties. Word concerns missed dates only.
    private static Preference? NextWord(string id, int[] scores, List<Finding> found)
    {
        if (found.Count >= WordLimit || found.Any(f => f.Word == Preference.None)) return null;
        foreach (var trait in new[] { PersonTrait.Aim, PersonTrait.Roots, PersonTrait.Voice }.OrderByDescending(t => Math.Abs(scores[(int)t])))
        {
            var word = (trait, Trait(id, trait)) switch
            {
                (PersonTrait.Aim, -1) => Preference.Builder,
                (PersonTrait.Aim, 1) => Preference.Competitor,
                (PersonTrait.Roots, 1) => Preference.Planner,
                (PersonTrait.Roots, -1) => Preference.Explorer,
                (PersonTrait.Voice, 1) => Preference.Guide,
                (PersonTrait.Voice, -1) => Preference.Specialist,
                _ => Preference.None
            };
            if (word != Preference.None && !found.Exists(f => f.Word == word)) return word;
        }
        return found.Count == 0 ? Preference.None : null;
    }

    // Resume has already skipped pauses, changes of club and days played in an older Quality.
    private static void CountWords(Book book)
    {
        if (book.Sections?.Words is not { } words || words.Day != Today - 1) return;
        words.Day = Today;
        try
        {
            if (!words.Clubs.TryGetValue(words.Club, out var people)) words.Clubs.Add(words.Club, people = new());
            var here = GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot()
                .Where(p => p is { Retired: false } && DataTeam.IsOwnedByUser(p.TeamId ?? "")).Select(p => p.Id).ToHashSet();
            foreach (var (id, study) in people)
                if (!here.Contains(id)) study.Faster = true;

            if (DataStaffs.GetMyStaffByRole(StaffRole.Psychologist, true) is not { } staff) return;
            var name = TrainingPage.FullName(staff);
            if (string.IsNullOrWhiteSpace(name)) name = staff.Id;
            var level = Math.Clamp(staff.GetAttributeLevel(AttributeType.Psychology), 0, HighestLevel);
            var work = FullWord / (WordDays - DaysPerLevel * level);
            var report = false;
            foreach (var id in here)
            {
                if (Row(id) is not { } scores || book.Neutral.Contains(id)) continue;
                if (!people.TryGetValue(id, out var study)) people.Add(id, study = new());
                // "No strong preference" from before a change no longer stands in the way. It stays on the page until the next word replaces it.
                var found = study.Found.Where(f => f.Word != Preference.None || !IsOutdated(id, f)).ToList();
                if (found.Count > 0 && level < SecondLevel) continue;
                if (NextWord(id, scores, found) is not { } word) continue;
                study.Progress += study.Faster ? ReturnSpeed * work : work;
                if (study.Progress < FullWord) continue;
                (study.Progress, study.Faster) = (0, false);
                found.Add(new() { Word = word, By = name, Day = Today });
                study.Found = found;
                report |= Visible(id);
            }
            if (!report) return;
            GameParts.Refresh();
            TellFriendNews(book);
            var subject = T("Player preferences");
            // The inbox can be one save ahead of the characters.
            if (DataEmails.Emails.Snapshot().Any(e => e != null && e.Subject == subject && e.Date.Date.Ticks == Date(Today).Ticks && e.Author.AuthorId == staff.Id)) return;
            EmailCards.Send(Plugin.Id, WordCard, words.Club, subject,
                T("The latest findings are on the players' Attributes pages."), EmailAuthorFactory.Create(staff));
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not finish today's psychologist report. {e}"); }
    }

    private static string WordText(Preference word) => word switch
    {
        Preference.Builder => T("Builder"),
        Preference.Competitor => T("Competitor"),
        Preference.Planner => T("Planner"),
        Preference.Explorer => T("Explorer"),
        Preference.Guide => T("Guide"),
        Preference.Specialist => T("Specialist"),
        _ => T("No strong preference found")
    };

    private static bool ShowWords(string id) => Visible(id) && Has(id) && !Neutral(id);

    private static PersonTrait? WordTrait(Preference word) => word switch
    {
        Preference.Builder or Preference.Competitor => PersonTrait.Aim,
        Preference.Planner or Preference.Explorer => PersonTrait.Roots,
        Preference.Guide or Preference.Specialist => PersonTrait.Voice,
        _ => null
    };

    // A finding of no preference belongs to no trait, so a change of any of the three can have overtaken it.
    private static bool IsOutdated(string id, Finding finding) => WordTrait(finding.Word) is { } trait ? IsOutdated(id, trait, finding.Day)
        : new[] { PersonTrait.Aim, PersonTrait.Roots, PersonTrait.Voice }.Any(t => IsOutdated(id, t, finding.Day));

    private static Study? StudyHere(string id) => Current?.Sections?.Words?.Clubs.GetValueOrDefault(GlobalValues.TeamId)?.GetValueOrDefault(id);

    internal static bool TraitShown(string id, PersonTrait trait)
    {
        lock (Gate) return ShowWords(id) && (Known(id, trait) != null && !IsOutdated(id, trait)
            || StudyHere(id)?.Found.Exists(f => WordTrait(f.Word) == trait && !IsOutdated(id, trait, f.Day)) == true);
    }

    internal static List<(string What, string When)> WordLines(DataPlayer player)
    {
        lock (Gate)
        {
            var rows = new List<(string What, string When)>();
            if (!ShowWords(player.Id) || StudyHere(player.Id) is not { } study) return rows;
            var here = DataTeam.IsOwnedByUser(player.TeamId ?? "");
            foreach (var f in study.Found)
            {
                rows.Add((WordText(f.Word), here ? T($"{f.By}, {Date(f.Day):d MMM yyyy}") : T($"{f.By}, as of {Date(f.Day):d MMM yyyy}")));
                if (IsOutdated(player.Id, f)) rows.Add(("", T("may have changed")));
            }
            return rows;
        }
    }

    /// <summary>The findings for the top of the Personality page: the words, what they mean and who said the latest. Null without one.</summary>
    internal static (string Words, string Meaning, string By)? TypeOf(DataPlayer player)
    {
        lock (Gate)
        {
            var rows = WordLines(player);
            if (rows.Count == 0) return null;
            var found = StudyHere(player.Id)!.Found;
            var by = rows.Last(r => r.What != "").When;
            if (found.Exists(f => IsOutdated(player.Id, f))) by += " · " + T("may have changed");
            return (string.Join(" · ", found.Select(f => WordText(f.Word))), string.Join(" ", found.Select(f => WordMeaning(f.Word))), by);
        }
    }

    private const float WordRow = 64f;

    // A face, the name, the word and what it means for a contract or a role.
    private static void DrawWordRows(RectTransform box, List<(DataPlayer Player, Preference Word, bool More)> rows)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            var (player, word, _) = rows[i];
            var y = i * WordRow;
            if (i % 2 == 0) CardParts.Fill(box, CardParts.Hex(0x0C1018, .45f), 0f, y, box.rect.width, WordRow);
            NativeUi.RoundFace(box, player, 48f).Place(12f, y + 8f);
            var name = NativeUi.Text(box, Emails.Link(player), 17f).Place(76f, y + 20f, 150f, 24f);
            CardParts.OpenLinks(name);
            IglWindow.Words(box, $"<b>{WordText(word)}</b>", 17f, 236f, y, 250f, WordRow, TextAlignmentOptions.MidlineLeft);
            IglWindow.Words(box, WordMeaning(word), 16f, 500f, y, box.rect.width - 512f, WordRow, TextAlignmentOptions.MidlineLeft, Tone.Soft);
        }
    }

    private static string WordMeaning(Preference word) => word switch
    {
        Preference.Builder => T("Asks who else plays, and for a release clause."),
        Preference.Competitor => T("Wants the starting place in writing."),
        Preference.Planner => T("Prefers 24 months or more."),
        Preference.Explorer => T("Prefers 18 months or less."),
        Preference.Guide => T("Takes on roles for others: IGL, academy."),
        Preference.Specialist => T("Keeps to their own role. Leads for 90 days at most."),
        _ => T("The ordinary rules apply.")
    };

    // Only the card names players, so Hide and neutral also work on yesterday's mail.
    private static void DrawWordLetter(Panel panel, EmailCard card)
    {
        lock (Gate)
        {
            if (Current?.Sections?.Words?.Clubs.GetValueOrDefault(card.Data) is not { } people) return;
            var day = card.Email.Date.Date.Ticks;
            if (FriendNews((int)(day / TimeSpan.TicksPerDay)) is { Length: > 0 } friends) panel.Note(friends);
            var rows = new List<(DataPlayer Player, Preference Word, bool More)>();
            foreach (var (id, study) in people)
                if (study.Found.Find(f => Date(f.Day).Ticks == day) is { } finding && ShowWords(id) && DataPlayers.Get(id) is { } player)
                    rows.Add((player, finding.Word, study.Found.Count < WordLimit && finding.Word != Preference.None));
            if (rows.Count > 0) panel.Box(rows.Count * WordRow, box => DrawWordRows(box, rows));

            if (day != Date(Today).Ticks || DataStaffs.GetMyStaffByRole(StaffRole.Psychologist, true) is not { } staff
                || staff.Id != card.Email.Author.AuthorId) return;
            var level = Math.Clamp(staff.GetAttributeLevel(AttributeType.Psychology), 0, HighestLevel);
            if (rows.Exists(r => r.More))
                panel.Note(level < SecondLevel ? T($"A second word needs a psychologist of level {SecondLevel}.")
                    : T($"A second word takes until around {Date(Today + WordDays - DaysPerLevel * level):d MMMM yyyy}."));
            if (level < HintLevel) return;
            foreach (var id in people.Keys)
                if (ShowWords(id) && AboutToChange(id) is { } hint) panel.Note(hint);
        }
    }
}
