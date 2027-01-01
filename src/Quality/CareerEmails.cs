using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>A player who has retired and gets an email.</summary>
internal sealed class CareerDue
{
    public string Player { get; set; } = "";
    public DateTime LastDay { get; set; }

    /// <summary>How big the name is, until it has one of the places of the month. Null for someone who gets an email in any case.</summary>
    public int? Points { get; set; }

    /// <summary>How many days it has waited for past years. A whole skip counts as one, as none are read during it.</summary>
    public int Days { get; set; }
}

/// <summary>An email about a player's career on their last day, with a card. Once for each player, also if the game brings one back.</summary>
internal sealed class CareerEmails
{
    public enum Which { Never, Mine, Big }

    private const string Card = "career";
    private const int BigNamesAMonth = 3, BigNamePoints = 150, DaysToRead = 3, DaysAhead = 14;

    private static readonly JsonSerializerOptions Compact = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    internal ConfigEntry<Which> For { get; }

    internal CareerEmails(ConfigFile file, string section)
    {
        For = file.Bind(section, "CareerEmails", Which.Big, "The players whose career you get an email about on their last day. Mine are those who ever played for your main team or academy, Big adds saved players and at most three big names a month.");
        MailPage.RegisterCard(Plugin.Id, Card, _ => MailGroup.AwardsAndRankings);
        EmailCards.Register(Plugin.Id, Card, (panel, card) => CareerCard.Draw(panel, card, Careers.WithTop20(JsonSerializer.Deserialize<CareerRecord>(card.Data)!)));
        GameEvents.Retired += Retired;
        DayAdvance.After(Plugin.Id, SendDue);
    }

    private void Retired(DataPlayer player)
    {
        var notes = Notes.Kept.Value;
        if (For.Value == Which.Never || notes.CareersSent.Contains(player.Id) || notes.CareersDue.Any(d => d.Player == player.Id)) return;
        int? points = null;
        if (!Careers.WasMine(player))
        {
            if (For.Value == Which.Mine) return;
            if (!DataSavedUsers.IsSaved(player))
            {
                if (!IsBigName(player.Id)) return;
                points = PointsOf(Honours.Of(player.Id));
            }
        }
        notes.CareersDue.Add(new() { Player = player.Id, LastDay = Home.Today.Date, Points = points });
    }

    private static int PointsOf(IReadOnlyList<Honour> honours) => honours.Sum(h => HallOfFame.PointsFor(h));

    /// <summary>Goes by what the game has in memory, so no past year has to be read. The test tools count with it too.</summary>
    private static bool IsBigName(string id)
    {
        var honours = Honours.Of(id);
        return honours.Any(h => h.Kind == HonourKind.Major || h.Kind == HonourKind.Top20 && h.Place <= 10)
            || honours.Count(h => h.Kind == HonourKind.Mvp && h.Tier is TournamentType.Major or TournamentType.T1) >= 2 || PointsOf(honours) >= BigNamePoints;
    }

    private void SendDue()
    {
        var (notes, today) = (Notes.Kept.Value, Home.Today.Date);
        if (For.Value == Which.Never) { notes.CareersDue.Clear(); return; }

        // So that everything is there on the last day itself. Everyone needs the same years, so it is enough to ask for one.
        var next = GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot().Find(p => p.WillRetire && p.Contract is { } contract
            && LoanWatch.DateOf(p.IsEarlyRetirement ? p.RetirementLeaveDate : contract.EndDate) <= today.AddDays(DaysAhead));
        if (next != null) Careers.EventsOf(next.Id);

        foreach (var big in notes.CareersDue.Where(d => d.Points != null).OrderByDescending(d => d.Points).ToList())
        {
            var month = new DateTime(big.LastDay.Year, big.LastDay.Month, 1);
            if (notes.BigNamesMonth != month) (notes.BigNamesMonth, notes.BigNames) = (month, 0);
            if (notes.BigNames >= BigNamesAMonth) { notes.CareersDue.Remove(big); continue; }
            notes.BigNames++;
            big.Points = null;
        }

        foreach (var due in notes.CareersDue.ToList())
        {
            if (DataPlayers.Get(due.Player) is not { Retired: true } player) { notes.CareersDue.Remove(due); continue; }
            var events = Careers.EventsOf(due.Player);
            due.Days = Skips.IsSkipping ? 1 : due.Days + 1;
            if (events == null && due.Days <= DaysToRead) continue;
            notes.CareersDue.Remove(due); // First, so that one that can't be sent isn't tried again every day.
            notes.CareersSent.Add(due.Player);
            Send(player, Careers.Of(player, due.LastDay, events));
        }
    }

    private static void Send(DataPlayer player, CareerRecord career)
    {
        var from = EmailAuthorFactory.CreateNews(NewsSource.EMTV);
        from.Address = "careers@emtv.gg"; // The game's own is for the top 20.
        var (first, last) = (career.Since, career.LastDay.Year);
        EmailCards.Send(Plugin.Id, Card, JsonSerializer.Serialize(career, Compact), first == null || first == last ? T($"The career of {career.Nick}") : T($"The career of {career.Nick}, {first} – {last}"), Letter(player, career), from);
    }

    /// <summary>Has to say enough without the card. A sentence goes when what it is about isn't known.</summary>
    private static string Letter(DataPlayer player, CareerRecord career)
    {
        var who = Emails.Link(player);
        if (career.LastClub != null && DataTeams.Get(career.LastClub) is { } last) who = career.WasFree ? T($"{who} (last club {Emails.Link(last)})") : $"{who} ({Emails.Link(last)})";
        var sentences = new List<string> { career.Age is { } age ? T($"{who} has retired at the age of {age}.") : T($"{who} has retired.") };

        var (seasons, maps, titles, awards) = (career.Seasons.Count(s => s.Maps != null), career.Numbers?.Maps ?? 0, career.Titles.Count(), career.MvpAwards);
        var facts = new List<string>();
        if (seasons > 0) facts.Add(T(seasons, "1 season", $"{seasons} seasons"));
        if (maps > 0) facts.Add(T(maps, "1 map", $"{maps:N0} maps"));
        if (titles > 0) facts.Add(career.Majors == titles ? T(titles, "1 Major title", $"{titles} Major titles") : T(titles, "1 trophy", $"{titles} trophies"));
        if (career.Majors > 0 && career.Majors < titles) facts.Add(T(career.Majors, "1 Major", $"{career.Majors} Majors"));
        if (awards > 0) facts.Add(T(awards, "1 MVP award", $"{awards} MVP awards"));
        if (facts.Count > 0 && career.Since != null)
        {
            var list = facts.Count == 1 ? facts[0] : T($"{string.Join(", ", facts.SkipLast(1))} and {facts[^1]}");
            sentences.Add(career.IsWhole || seasons > 2 ? T($"Since {career.Since}: {list}.") : T($"On record since {career.Since}: {list}."));
        }
        foreach (var won in career.Cups.GroupBy(c => c.Country))
        {
            var (country, world, masters) = (Translations.Country(won.Key), Years(won, CupEvent.WorldCup), Years(won, CupEvent.Masters));
            foreach (var ev in new[] { CupEvent.JanuaryCup, CupEvent.MayCup })
            {
                var years = Years(won, ev);
                if (years != "") sentences.Add(T($"For {country} they won the {CupPage.ShortName(ev)} in {years}."));
            }
            if (world == "" && masters == "") continue;
            sentences.Add(world == "" ? T($"For {country} they won the Nations Masters in {masters}.")
                : masters == "" ? T($"For {country} they won the CSWC in {world}.")
                : T($"For {country} they won the CSWC in {world} and the Nations Masters in {masters}."));
        }
        if (career.Home?.Maps is { } own && maps > 0)
        {
            var club = Emails.Link(GlobalValues.DataTeam);
            sentences.Add(own == maps ? T(own, $"They played this map for {club}.", $"They played all {own:N0} maps for {club}.") : T(own, $"1 of those maps was for {club}.", $"{own:N0} of those maps were for {club}."));
        }
        if (career.Unread.Count > 0) sentences.Add(T("Some years of this career could not be read, so they are missing here."));
        if (career.Next != null) sentences.Add(career.Next == StaffRole.Coach ? T("They carry on as a coach.") : T("They carry on as an analyst."));
        return T("Dear Manager,") + "\n" + string.Join(" ", sentences);
    }

    /// <summary>Such as "2026 and 2028", or nothing.</summary>
    private static string Years(IEnumerable<CupWin> won, CupEvent ev)
    {
        var years = won.Where(c => c.Event == ev).Select(c => c.Year).OrderBy(y => y).Select(y => $"{y}").ToList();
        return years.Count < 2 ? string.Join("", years) : T($"{string.Join(", ", years.SkipLast(1))} and {years[^1]}");
    }
}
