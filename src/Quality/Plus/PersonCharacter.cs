using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BepInEx.Configuration;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

internal enum PersonTrait { Roots, Aim, Word, Voice }

/// <summary>Only here do the saved numbers become answers. Asking never changes the record.</summary>
internal static partial class PersonCharacter
{
    internal static ConfigEntry<bool> Enabled = null!, NewOnly = null!;
    // A contract asks about a matter and a matter can change the contract, on either game thread.
    private static readonly object Gate = PlusContracts.Gate;
    private static Book? _open;
    private static int _count;

    internal static void Load(ConfigFile file, ConfigEntry<bool> plus)
    {
        Enabled = file.Bind("Quality Plus", "QPPersonality", false, "Keep a character for each player in this career.");
        NewOnly = file.Bind("Quality Plus", "PersonNewOnly", false, "Only for players first seen after the first day with characters.");
        AttachTalks();
        AttachNotices();
        plus.SettingChanged += (_, _) =>
        {
            Refresh();
            EmailCards.Refresh();
        };
        Enabled.SettingChanged += (_, _) =>
        {
            Refresh();
            CloseOutdated();
            EmailCards.Refresh();
        };
        GameEvents.CareerOpened += PlusCharacter.ClearMaps;
        GameEvents.CareerOpened += () =>
        {
            lock (Gate) (_open, Data.SaveChanges, _format) = (null, false, Format);
            Refresh(opening: true);
            EmailCards.Refresh(); // The game counted the emails before the record was open.
        };
        GameEvents.Retired += player => Change(book => DropRetired(book, player));
        GameEvents.Left += left => Change(book =>
        {
            if (left.Person.TryCast<DataPlayer>() is { Retired: true } player) DropRetired(book, player);
        });
        DayAdvance.After(Plugin.Id, () => Change(book =>
        {
            FindNew(book);
            ForgetClosed(book);
            Watch(book);
            // With the role back during the day, the question is gone before this and only the letter ends here.
            var (open, changes, letters) = (Questions(), IglQuestions(), OpenIglLetters().ToList());
            CountDay(book);
            // A matter can end here without an email, after the library has counted.
            if (!Questions().SequenceEqual(open) || !IglQuestions().SequenceEqual(changes) || !OpenIglLetters().SequenceEqual(letters)) EmailCards.Refresh();
        }));
    }

    private static int Today => (int)(GlobalValues.CurrentDate.Ticks / TimeSpan.TicksPerDay);
    private static Book? Current => GameEvents.IsCareerOpen && QualityPlus.Available ? _open : null;
    internal static bool Active { get { lock (Gate) return Current != null; } }
    internal static bool Has(string id) { lock (Gate) return Row(id) != null; }

    internal static void Refresh(bool opening = false)
    {
        ClearTalk();
        lock (Gate)
        {
            if (_open != null || Enabled.Value) PersonTab.Redraw();
            if (_open != null)
            {
                _open.Paused = true;
                if (GameEvents.IsCareerOpen) WithSections(_open, sections => DropWishes(sections.Break));
            }
            _open = null;
            if (!HooksAttached || !QualityPlus.Available || !GameEvents.CanTrackContracts || !GameEvents.IsCareerOpen || _format != Format) return;
            try
            {
                // Stamp an existing file even through a career played with the switch off.
                if (!QualityPlus.IsOnHere || !Enabled.Value)
                {
                    if (opening && Exists && Open(starts: false) is { } sleeping)
                    {
                        if (ReadSection<BreakSection>(sleeping, BreakName) is { } breaks && breaks.List.Exists(b => b.Wish != 0))
                        {
                            DropWishes(breaks);
                            sleeping.Other[BreakName] = JsonSerializer.SerializeToElement(breaks);
                        }
                        sleeping.Paused = true;
                        Data.SaveChanges = true;
                    }
                    return;
                }
                if (Open() is not { } book) return;
                _count = 0;
                book.Sections ??= ReadSections(book);
                var between = CalendarController.Instance is not { IsDayInProgress: true };
                if (between)
                {
                    FindNew(book);
                    Resume(book);
                    Reconcile(book);
                }
                _open = book;
                Data.SaveChanges = true;
                // The game saves a day before mods hear that it is over.
                if (!between) return;
                SettleChanges(book);
                WithPart(book, DuoName, sections => sections.Duos!.Partings.ForEach(CatchUp)); // Also on a day that is settled already.
            }
            catch (Exception e) { Stop(e); }
        }
    }

    private static void Change(Action<Book> change)
    {
        lock (Gate)
        {
            try { if (Current is { } book) change(book); }
            catch (Exception e) { Stop(e); }
        }
    }

    internal static void Unavailable()
    {
        lock (Gate) (_open, Data.SaveChanges) = (null, false);
        ClearTalk();
    }

    private static void Stop(Exception error)
    {
        Plugin.Logger.LogError($"QP Personality stopped. {error}");
        (_open, Data.SaveChanges, _format) = (null, false, 0);
        GameParts.Refresh();
        Messages.Show(Status, 15f, null, null, true);
    }

    private static void DropRetired(Book book, DataPlayer player)
    {
        if (!player.Retired || !string.IsNullOrEmpty(player.TeamId)) return;
        var id = player.Id;
        book.People.Remove(id);
        book.Hidden.Remove(id);
        book.Watching.Remove(id);
        book.Neutral.Remove(id);
        foreach (var club in book.Clubs.Values)
            if (club.Members.Remove(id, out var member)) ClearWish(member, player);
        foreach (var club in book.Known.Values) club.Remove(id);
        book.Sections?.Break?.List.RemoveAll(b => b.Person == id);
        if (book.Sections?.Words is { } words)
            foreach (var people in words.Clubs.Values) people.Remove(id);
        DropFriend(book, id);
        DropFeuds(book, id);
    }

    // New players can take the place of players removed at career start.
    private static void FindNew(Book book)
    {
        var list = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>();
        var count = list.Count;
        if (count == _count) return;
        if (book.Usual.Length == 0) book.Usual = Usual(list.Snapshot());
        var days = Today - book.Start;
        for (var i = 0; i < count; i++)
        {
            var player = list[i];
            if (player.Retired && string.IsNullOrEmpty(player.TeamId)) { DropRetired(book, player); continue; }
            var id = player.Id;
            if (book.People.ContainsKey(id)) continue;
            book.People.Add(id, Make(player, book, days));
            book.Rule = Rule;
        }
        _count = count;
    }

    // Stable across restarts, including the first day before Quality has saved anything.
    internal static int Seed(int start, string id)
    {
        foreach (var c in id) start = unchecked((start ^ c) * 16777619);
        return start;
    }

    internal static bool WantsMasters(string id, int year)
    {
        // Word doesn't change with time. Only a few players who put themselves first sit out.
        if (TraitOn(id, PersonTrait.Word, 0) >= 0) return true;
        var draw = (ulong)(uint)year << 32 | (uint)Seed(17, id);
        return Next(ref draw) >= 0.1;
    }

    // Four scores and four draws in hundredths, a bit for each blocked lean, days since switching on.
    private const int Blocked = 8, Seen = 9, MadeWith = 10;
    /// <summary>
    /// A straight line through everybody in this career. Databases differ, and training moves the attributes with the years, so fixed numbers would push
    /// most people to one side.
    /// </summary>
    private static double[] Usual(IReadOnlyCollection<DataPlayer> people)
    {
        var usual = new double[6 * Lines.Length];
        for (var i = 0; i < Lines.Length; i++)
            foreach (var marked in new[] { false, true })
            {
                var type = Lines[i].Attribute;
                var points = people.Where(p => p.Attributes != null && p.FromFaceIt == marked && p.Rating > 0 && !(p.Retired && string.IsNullOrEmpty(p.TeamId)))
                    .Select(p => (Rating: (double)p.Rating, Value: (double)p.Attributes.GetValue(type))).Where(p => !SaysNothing(type, p.Value)).ToList();
                var line = marked ? Lines[i].Marked : Lines[i].Usual;
                if (points.Count >= FewestPeople)
                {
                    var (x, y) = (points.Average(p => p.Rating), points.Average(p => p.Value));
                    var width = points.Sum(p => (p.Rating - x) * (p.Rating - x));
                    var slope = width > 0 ? points.Sum(p => (p.Rating - x) * (p.Value - y)) / width : 0;
                    var spread = Math.Sqrt(points.Average(p => Math.Pow(p.Value - y - slope * (p.Rating - x), 2)));
                    line = new(slope, y - slope * x, Math.Max(spread, LeastSpread));
                }
                new[] { line.Slope, line.Intercept, line.Spread }.CopyTo(usual, 6 * i + (marked ? 3 : 0));
            }
        return usual;
    }

    private static bool SaysNothing(AttributeType type, double value) => value >= Ceiling || type == AttributeType.Leader && value == 0;

    private static int[] Make(DataPlayer player, Book book, int days)
    {
        var row = new int[MadeWith + 1];
        row[MadeWith] = Rule;
        row[Seen] = days;
        Span<double> draws = stackalloc double[4];
        Draws(book.Seed, player.Id, draws);
        var rating = player.Rating;
        var marked = player.FromFaceIt;
        var attributes = player.Attributes;
        for (var i = 0; i < Lines.Length; i++)
        {
            var type = Lines[i].Attribute;
            var at = 6 * i + (marked ? 3 : 0);
            var draw = draws[i];
            var (score, lean) = Score(type, attributes.GetValue(type), book.Usual[at] * rating + book.Usual[at + 1], book.Usual[at + 2], draw);
            row[i] = (int)Math.Round(score * 100);
            row[i + 4] = (int)Math.Round(draw * 100);
            if (lean == 0) row[Blocked] |= 1 << i;
        }
        return row;
    }

    private static void Draws(int seed, string id, Span<double> draws)
    {
        var state = (ulong)(uint)seed << 32 | (uint)Seed(17, id);
        for (var i = 0; i < draws.Length; i++)
        {
            var draw = Math.Sqrt(-2 * Math.Log(1 - Next(ref state))) * Math.Cos(2 * Math.PI * Next(ref state));
            draws[i] = Math.Clamp(draw, -Limit, Limit);
        }
    }

    // SplitMix64. The first numbers of System.Random depend on each other, which moved the draws of everybody to one side.
    private static double Next(ref ulong state)
    {
        unchecked
        {
            var z = state += 0x9E3779B97F4A7C15;
            z = (z ^ z >> 30) * 0xBF58476D1CE4E5B9;
            z = (z ^ z >> 27) * 0x94D049BB133111EB;
            return ((z ^ z >> 31) >> 11) * (1d / (1ul << 53));
        }
    }

    internal static (double Score, int Lean) Score(AttributeType type, double value, double usual, double spread, double draw)
    {
        var alone = SaysNothing(type, value);
        var distance = alone ? 0 : (value - usual) / spread;
        var score = alone ? draw : DistanceWeight * distance + DrawWeight * draw;
        var blocked = Math.Abs(distance) >= Lean && distance * score < 0;
        return (score, blocked || Math.Abs(score) < Lean ? 0 : Math.Sign(score));
    }

    private static int[]? Row(string id) => Current is { } book && book.People.TryGetValue(id, out var row)
        && (!NewOnly.Value || row[Seen] > 0) ? row : null;

    internal static int Trait(string id, PersonTrait trait)
    {
        lock (Gate) return Current == null ? 0 : TraitOn(id, trait, Today);
    }

    internal static bool Hidden(string id) { lock (Gate) return Current?.Hidden.Contains(id) == true; }
    internal static bool Neutral(string id) { lock (Gate) return Current?.Neutral.Contains(id) == true; }

    internal static void Hide(string id, bool hide)
    {
        Change(book =>
        {
            if (Row(id) == null) return;
            if (hide) book.Hidden.Add(id); else book.Hidden.Remove(id);
        });
        IglWindow.Refresh();
        EmailCards.QueueRefresh();
    }

    internal static void SetNeutral(string id, bool neutral)
    {
        Change(book =>
        {
            if (Row(id) == null) return;
            if (neutral) book.Neutral.Add(id); else book.Neutral.Remove(id);
        });
        IglWindow.Refresh();
        EmailCards.QueueRefresh();
    }

    internal static DateTime? Known(string id, PersonTrait trait)
    {
        lock (Gate) return Current?.Known.GetValueOrDefault(GlobalValues.TeamId)?.GetValueOrDefault(id)?.GetValueOrDefault(trait)
            is DateTime day && day != default ? day : null;
    }

    // The game's saved links have no dates. Count consecutive days observed at this club with a scout.
    private static void Watch(Book book)
    {
        var day = Today;
        var club = GlobalValues.TeamId;
        var before = book.Watching;
        if (book.WatchingFor != club || book.WatchDay < day - 1) before.Clear();
        (book.WatchingFor, book.WatchDay, book.Watching) = (club, day, new());
        if (DataStaffs.GetMyStaffByRole(StaffRole.Scout) == null) return;
        foreach (var link in DataSavedUsers.Saved.Snapshot())
        {
            if (LinkHelper.ResolveUserLink(link)?.TryCast<DataPlayer>() is not { Retired: false } player
                || DataTeam.IsOwnedByUser(player.TeamId ?? "") || Row(player.Id) == null) continue;
            var since = before.GetValueOrDefault(player.Id, day);
            book.Watching[player.Id] = since;
            if (day - since + 1 >= WatchDays) LearnTerms(player.Id);
        }
    }

    internal static void LearnTerms(string id)
    {
        Learn(id, PersonTrait.Aim);
        Learn(id, PersonTrait.Roots);
    }

    internal static void Learn(string id, PersonTrait trait) => Change(book =>
    {
        if (Row(id) == null || book.Neutral.Contains(id)) return;
        var club = GlobalValues.TeamId;
        if (!book.Known.TryGetValue(club, out var people)) book.Known.Add(club, people = new());
        if (!people.TryGetValue(id, out var dates)) people.Add(id, dates = new());
        if (dates.ContainsKey(trait) && !IsOutdated(id, trait)) return;
        dates[trait] = LoanWatch.DateOf(GlobalValues.CurrentDate);
        PersonTab.Redraw();
    });
}
