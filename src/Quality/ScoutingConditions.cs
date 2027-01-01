using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using QualityLib;
using Region = NationalityBarrier.ERegion;

namespace Quality;

/// <summary>One saved search, kept with the career. Only what the sentence, the search field and More conditions can ask for.</summary>
internal sealed class SavedSearch
{
    internal const float MostSkill = 20f;

    public bool Staff { get; set; }
    public string? Text { get; set; }
    public PlayerRoles Roles { get; set; }
    public StaffRole Job { get; set; }
    public int? AgeFrom { get; set; }
    public int? AgeTo { get; set; }
    public Region? Region { get; set; }
    public string? Country { get; set; }
    public bool? IsMale { get; set; }
    public int? PriceFrom { get; set; }
    public int? PriceTo { get; set; }
    public int? WageFrom { get; set; }
    public int? WageTo { get; set; }
    public ScoutingSituation Situation { get; set; }
    public bool StarredOnly { get; set; }
    public float? RatingStarsFrom { get; set; }
    public float? RatingStarsTo { get; set; }
    public float? PotentialStarsFrom { get; set; }
    public float? PotentialStarsTo { get; set; }
    public double? MatchRatingFrom { get; set; }
    public int? MapsFrom { get; set; }

    /// <summary>The least value of each skill.</summary>
    public Dictionary<AttributeType, float> Skills { get; set; } = new();
    /// <summary>The highest value, only of skills that have a limit there.</summary>
    public Dictionary<AttributeType, float> SkillsTo { get; set; } = new();

    internal static SavedSearch Of(ScoutingQuestion q) => new()
    {
        Staff = q.Staff, Text = q.Text, Roles = q.Roles, Job = q.Job, AgeFrom = q.AgeFrom, AgeTo = q.AgeTo, Region = q.Region, Country = q.Country, IsMale = q.IsMale,
        PriceFrom = q.PriceFrom, PriceTo = q.PriceTo, WageFrom = q.WageFrom, WageTo = q.WageTo, Situation = q.Situation, StarredOnly = q.StarredOnly,
        RatingStarsFrom = q.RatingStarsFrom, RatingStarsTo = q.RatingStarsTo, PotentialStarsFrom = q.PotentialStarsFrom, PotentialStarsTo = q.PotentialStarsTo,
        MatchRatingFrom = q.MatchRatingFrom, MapsFrom = q.MapsFrom,
        Skills = q.Skills.ToDictionary(s => s.Skill, s => s.From), SkillsTo = q.Skills.Where(s => s.To < MostSkill).ToDictionary(s => s.Skill, s => s.To),
    };

    internal ScoutingQuestion ToQuestion() => new()
    {
        Staff = Staff, Text = Text, Roles = Roles, Job = Job, AgeFrom = AgeFrom, AgeTo = AgeTo, Region = Region, Country = Country, IsMale = IsMale,
        PriceFrom = PriceFrom, PriceTo = PriceTo, WageFrom = WageFrom, WageTo = WageTo, Situation = Situation, StarredOnly = StarredOnly,
        RatingStarsFrom = RatingStarsFrom, RatingStarsTo = RatingStarsTo, PotentialStarsFrom = PotentialStarsFrom, PotentialStarsTo = PotentialStarsTo,
        MatchRatingFrom = MatchRatingFrom, MapsFrom = MapsFrom,
        Skills = Skills.Select(s => new SkillRange(s.Key, s.Value, SkillsTo.TryGetValue(s.Key, out var to) ? to : MostSkill)).ToList(),
    };
}

/// <summary>The windows More conditions and Saved searches of the Scouting page.</summary>
internal static class ScoutingConditions
{
    private const int MostSaved = 8;
    private static readonly double[] Stars = Enumerable.Range(4, 16).Select(quarters => quarters / 4d).ToArray(), Ratings = { 0.9, 0.95, 1, 1.05, 1.1, 1.15, 1.2 }, Maps = { 5, 10, 20, 30, 50 };

    /// <summary>How many conditions are set that the sentence has no word for.</summary>
    internal static int Count(ScoutingQuestion q) => q.Skills.Count + new[]
    {
        q.IsMale != null, q.RatingStarsFrom != null, q.RatingStarsTo != null, q.PotentialStarsFrom != null, q.PotentialStarsTo != null, q.MatchRatingFrom != null, q.MapsFrom != null,
    }.Count(isSet => isSet);

    // More conditions

    internal static void Open(ScoutingSentence sentence)
    {
        var staff = sentence.Question.Staff;
        var window = ModMenu.Window(Plugin.Id, T("More conditions"));
        window.Header(T("Own ranges")).Note(T("Leave a field empty for no limit. Amounts can be such as 50000, 200K or 1.5M."));
        Number(T("Age from"), false, q => q.AgeFrom, (q, v) => q with { AgeFrom = v });
        Number(T("Age to"), false, q => q.AgeTo, (q, v) => q with { AgeTo = v });
        Number(staff ? T("Buyout from") : T("Price from"), true, q => q.PriceFrom, (q, v) => q with { PriceFrom = v });
        Number(staff ? T("Buyout to") : T("Price to"), true, q => q.PriceTo, (q, v) => q with { PriceTo = v });
        Number(T("Wage from"), true, q => q.WageFrom, (q, v) => q with { WageFrom = v });
        Number(T("Wage to"), true, q => q.WageTo, (q, v) => q with { WageTo = v });

        window.Header(T("Person"));
        window.Choice(T("Gender"), new[] { T("Any"), T("Men"), T("Women") }, () => sentence.Question.IsMale switch { true => 1, false => 2, _ => 0 },
            at => sentence.Change(sentence.Question with { IsMale = at == 0 ? null : at == 1 }), quiet: 0);
        Limit(T("Skill from"), Stars, LeastStars, q => q.RatingStarsFrom, (q, v) => q with { RatingStarsFrom = (float?)v });
        Limit(T("Skill to"), Stars, MostStars, q => q.RatingStarsTo, (q, v) => q with { RatingStarsTo = (float?)v });
        if (!staff)
        {
            Limit(T("Potential from"), Stars, LeastStars, q => q.PotentialStarsFrom, (q, v) => q with { PotentialStarsFrom = (float?)v });
            Limit(T("Potential to"), Stars, MostStars, q => q.PotentialStarsTo, (q, v) => q with { PotentialStarsTo = (float?)v });
            window.Header(T("Matches in the chosen period"));
            Limit(T("Rating"), Ratings, v => T($"at least {Averages.Two(v)}"), q => q.MatchRatingFrom, (q, v) => q with { MatchRatingFrom = v });
            Limit(T("Maps"), Maps, v => T($"at least {v:0}"), q => q.MapsFrom, (q, v) => q with { MapsFrom = (int?)v });
        }

        var skills = SkillsOf(sentence.Question);
        if (skills.Count > 0)
            window.Header(T("Single skills")).Note(T("From 0 to 20. Type 12 for at least 12, 8-14 for a range or -10 for at most 10."))
                .Note(T("Whoever has a chosen skill that our scout can't see is left out."));
        foreach (var skill in skills)
            window.Text(TrainingPage.NameOf(skill), () => RangeText(sentence.Question.Skills.Where(s => s.Skill == skill).ToList()), typed =>
            {
                if (ReadRange(typed) is not { } range) return; // As above.
                var others = sentence.Question.Skills.Where(s => s.Skill != skill);
                var isLimit = range.From > 0f || range.To < SavedSearch.MostSkill;
                sentence.Change(sentence.Question with { Skills = (isLimit ? others.Append(new(skill, range.From, range.To)) : others).ToList() });
            });
        ModMenu.Open(window);

        static string LeastStars(double value) => T($"at least {value:0.##} stars");
        static string MostStars(double value) => T($"at most {value:0.##} stars");

        void Number(string label, bool isMoney, Func<ScoutingQuestion, int?> get, Func<ScoutingQuestion, int?, ScoutingQuestion> set) =>
            window.Text(label, () => get(sentence.Question) is { } value ? value.ToString(isMoney ? "N0" : "0", CultureInfo.InvariantCulture) : "", typed =>
            {
                // What can't be read changes nothing.
                if (string.IsNullOrWhiteSpace(typed)) sentence.Change(set(sentence.Question, null));
                else if (QualityLib.Conditions.Read(typed) is { } value) sentence.Change(set(sentence.Question, (int)Math.Min(value, int.MaxValue)));
            });

        void Limit(string label, double[] steps, Func<double, string> name, Func<ScoutingQuestion, double?> get, Func<ScoutingQuestion, double?, ScoutingQuestion> set) =>
            window.Choice(label, steps.Select(name).Prepend(T("Any")).ToList(), () => get(sentence.Question) is { } now ? Array.FindIndex(steps, s => Math.Abs(s - now) < 0.01) + 1 : 0,
                at => sentence.Change(set(sentence.Question, at == 0 ? null : steps[at - 1])), quiet: 0);
    }

    private static string RangeText(IReadOnlyList<SkillRange> ranges)
    {
        if (ranges.Count == 0) return "";
        var (from, to) = (ranges[0].From, ranges[0].To);
        return to >= SavedSearch.MostSkill ? $"{from:0}" : from > 0f ? $"{from:0}-{to:0}" : $"-{to:0}";
    }

    /// <returns>Everything for an empty field, and null for what can't be read.</returns>
    private static (float From, float To)? ReadRange(string typed)
    {
        const float most = SavedSearch.MostSkill;
        if (string.IsNullOrWhiteSpace(typed)) return (0f, most);
        var ends = typed.Split('-');
        if (ends.Length > 2 || Read(ends[0], 0f) is not { } from || Read(ends.Length == 2 ? ends[1] : "", most) is not { } to) return null;
        return (Math.Min(from, to), Math.Max(from, to));

        static float? Read(string text, float ifEmpty) => string.IsNullOrWhiteSpace(text) ? ifEmpty
            : int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? Math.Min(value, most) : null;
    }

    /// <summary>The skills of a player, or of the job that is looked for.</summary>
    private static List<AttributeType> SkillsOf(ScoutingQuestion question)
    {
        var skills = new List<AttributeType>();
        if (question.Staff)
        {
            if (question.Job != StaffRole.None) skills.AddRange(UserAttributeGroups.StaffTechnical(question.Job));
            skills.AddRange(UserAttributeGroups.StaffMental);
        }
        else
        {
            skills.AddRange(UserAttributeGroups.PlayerTechnical);
            skills.AddRange(UserAttributeGroups.PlayerMental);
            skills.AddRange(UserAttributeGroups.PlayerPhysical);
        }
        return skills.Distinct().ToList();
    }

    // Saved searches

    /// <param name="opened">Runs after a saved search has become the sentence.</param>
    internal static void OpenSaved(ScoutingSentence sentence, Action opened)
    {
        var staff = sentence.Question.Staff;
        var window = ModMenu.Window(Plugin.Id, T("Saved searches"));
        List();
        ModMenu.Open(window.WindowAction(T("Save this search"), () =>
        {
            Notes.Kept.Value.Searches.Add(SavedSearch.Of(sentence.Question));
            Again();
        }, () => Notes.Kept.Value.Searches.Count < MostSaved));

        void List()
        {
            var saved = Notes.Kept.Value.Searches;
            window.Note(T($"Now: {ScoutingSentence.Describe(sentence.Question)}")).Note(T($"{saved.Count} of {MostSaved} are saved, for players and staff together."));
            var here = saved.Where(s => s.Staff == staff).Select(s => (Search: s, Name: ScoutingSentence.Describe(s.ToQuestion()))).ToList();
            if (here.Count == 0) return;
            window.Header(T("Open a search"));
            foreach (var (search, name) in here)
                window.Button(name, T("Open"), () =>
                {
                    ModMenu.Close();
                    sentence.Change(search.ToQuestion());
                    opened();
                });
            window.Header(T("Delete a search"));
            foreach (var (search, name) in here)
                window.Button(name, T("Delete"), () =>
                {
                    Notes.Kept.Value.Searches.Remove(search);
                    Again();
                });
        }

        void Again()
        {
            window.Clear();
            List();
            ModMenu.Refresh();
        }
    }
}
