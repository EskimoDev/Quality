using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

/// <summary>
/// What a change of IGL costs, and the agreement that makes it free. Once a day the IGL of the last settled day is compared with whoever led an
/// official series since then and with the IGL of the evening. No windows here.
/// </summary>
internal static partial class PersonCharacter
{
    /// <param name="rest">The rest of the day's work with the IGL, which can end a cover. Null after loading a save from before that work.</param>
    private static void SettleChanges(Book book, Action? rest = null)
    {
        var club = Here(book);
        bool due = false, late = false;
        WithSections(book, sections =>
        {
            (due, late) = (sections.Talk is { } talk && talk.Day != Today, sections.Talk?.Day == Today - 1);
            var series = CountSeries(sections);
            if (sections.Change is { } changes) changes.CheckingSave = rest == null;
            foreach (var change in sections.Change?.List.ToList() ?? new()) UsePaid(change);
            if (late) Judge(sections, club, series);
            CountWins(sections.Change);
            if (sections.Change != null) sections.Change.CheckingSave = false;
            KeepWishes(sections.Break);
            // Reserve the week before ordinary notices. Announce sends the mail last.
            if (!Cheats.Loyal && (LettersDue(JustSettled(sections.Change)).Any() || BreaksDue(sections).Any()
                || ReminderDue(sections) != null)) Asked(club);
        });
        WithPart(book, RequestName, SettleTold);
        WithPart(book, RivalName, SettleDemanded);
        if (rest != null) rest();
        else if (late) SettleIgl(club);
        if (due) WithSections(book, sections => Settled(sections.Talk, club));
        SettlePart(book, RequestName, SettleRequests);
        SettlePart(book, DuoName, SettleDuos);
        // A switch that was never on leaves nothing in the file.
        if (RivalsActive || book.Sections?.Rivals is { Day: > 0 }) SettlePart(book, RivalName, SettleRivals);
        if (PersonSettings.Academy.Value || book.Sections?.Academy is { Day: > 0 }) SettlePart(book, AcademyName, SettleAcademy);
        SettlePart(book, MoveName, SettleMoves);
        WithSections(book, Announce);
        CountWords(book);
    }

    /// <summary>Whose role it is: the settled IGL, or the one you took out of the five while the game's choice covers.</summary>
    private static (string Id, bool Cover) Holder(TalkSection talk) => talk.Benched != "" ? (talk.Benched, talk.BenchedCover) : (talk.Igl, talk.Cover);

    private static void Settled(TalkSection? talk, Club club)
    {
        if (talk == null) return;
        var now = Igl(GlobalValues.DataTeam);
        if (now?.Id != talk.Igl) talk.Since = Today;
        (talk.Igl, talk.Cover, talk.Day) = (now?.Id ?? "", now != null && Covers(club, now), Today);
        if (now?.Id == talk.Benched || !talk.Cover) talk.Benched = "";
        talk.Evening = null;
        // It ends without cost if one of them has left, or the role went to somebody else by force.
        if (LiveDeal(talk) == null) talk.Agreement = null;
    }

    /// <summary>The agreement with whoever has the role, as long as both are still there.</summary>
    private static Accord? LiveDeal(TalkSection talk) =>
        talk.Agreement is { } deal && deal.Old == Holder(talk).Id && IsOwn(deal.Old) && IsOwn(deal.New) ? deal : null;

    /// <summary>What someone said in an agreement that can be kept today, or null. It counts for their time as IGL, whatever they are set to since.</summary>
    private static int? AgreedVoice(string id)
    {
        lock (Gate) return Current?.Sections?.Talk is { } talk && LiveDeal(talk) is { } deal && deal.New == id && Today >= deal.From && Today <= deal.Until ? deal.NewVoice : null;
    }

    private static Evening EveningOf(TalkSection talk, Club club, int day)
    {
        var old = Holder(talk).Id;
        var igl = Igl(GlobalValues.DataTeam)?.Id ?? "";
        var chosen = IsChosen(club, igl);
        return new()
        {
            Day = day, Igl = igl, Chosen = chosen, Switch = IsSwitch(talk, igl, club),
            Fit = club.Next is not { Bought: true } && DataPlayers.Get(old) is { } before && CanPlay(before),
            Deal = LiveDeal(talk)?.Id ?? "", Five = Starters()
        };
    }

    private static bool IsOwn(string id) => DataPlayers.Get(id) is { } player && Own(player);
    private static int VoiceOf(string id) => Trait(id, PersonTrait.Voice);
    private static int Mood(DataPlayer player) => (int)player.MentalStatus.CurrentStatus;
    private static bool CanPlay(DataPlayer player) =>
        Own(player) && player.PhysicalStatus is not { CurrentStatus: not (PhysicalStatusType.Active or PhysicalStatusType.OnEvent) };

    /// <summary>Whether you gave them the role, not the game.</summary>
    private static bool IsChosen(Club club, string id) => club.Next is { } next && next.Id == id && (!next.Filled || next.Taken);

    /// <summary>Whether it is a change to judge that somebody else leads. It isn't while the IGL can't play, while the game covers for one on the bench, or on the day a buyout put them there.</summary>
    private static bool IsSwitch(TalkSection talk, string leader, Club? club = null)
    {
        // An old role notice has already settled this handover. A question (no club) asks about a new choice.
        if (club is { Next: null } && club.Igl == leader && talk.Igl != leader) return false;
        var old = Holder(talk).Id;
        return old != "" && leader != "" && leader != old && DataPlayers.Get(old) is { } before && CanPlay(before)
            && (club == null || IsChosen(club, leader) || Starts(before) && club.Next is not { Bought: true });
    }

    private static IEnumerable<Series> LedByOthers(IEnumerable<Series> series, string old) => series.Where(s => !s.Free && s.Leader != "" && s.Leader != old);

    private static void Judge(Sections sections, Club club, List<Series> series)
    {
        if (sections is not { Talk: { } talk, Change: { } changes }) return;
        var day = Today - 1;
        if (Cheats.Loyal)
        {
            if (talk.Agreement is { } waiting) (waiting.From, waiting.Until) = (waiting.From + 1, waiting.Until + 1);
            talk.Dropped.Clear();
            return;
        }
        foreach (var dropped in talk.Dropped) Lapse(changes, dropped, day);
        talk.Dropped.Clear();

        var (old, cover) = Holder(talk);
        // After loading a save that has no evening of that day, what is true now has to do.
        var then = talk.Evening is { } kept && kept.Day == day ? kept : EveningOf(talk, club, day);
        var (evening, moved) = (then.Igl, then.Switch);
        var led = LedByOthers(series, old).ToList();
        var deal = talk.Agreement is { } agreed && agreed.Old == old ? agreed : null;
        if (!moved && led.Count == 0)
        {
            // Also a return if the IGL in between couldn't play, or if a pause on the day of the return has settled the role already. That alone
            // costs nobody anything. Someone who only covers for the game doesn't have the role back.
            if (then.Chosen || evening == old && !cover) SettleReturn(changes, evening, day);
            if (evening != "" && evening != old && then.Fit) (talk.Benched, talk.BenchedCover) = (old, cover);
            if (deal == null || deal.Id != then.Deal || day < deal.Until || evening != old && talk.Benched != old) return;
            Lapse(changes, deal, day);
            talk.Agreement = null;
            return;
        }

        // Two different people on one day are one change, to whoever has the role in the evening.
        var next = moved ? evening : led[0].Leader;
        var takers = led.Select(s => (s.Leader, s.Deal)).ToList();
        if (moved) takers.Add((evening, then.Deal));
        var five = led.Find(s => s.Leader == next)?.Five ?? then.Five;
        var how = Decide(changes, deal, takers, next, day, back: evening == old);
        // 0.20.1 kept the agreement but dropped Voice from a pending appointment.
        if (how == How.Agreed && club.Next is { Voice: null } pending && pending.Id == next && pending.Day == day) pending.Voice = deal!.NewVoice;
        (talk.Benched, talk.Agreement) = ("", null);
        if (how == How.Return)
        {
            SettleReturn(changes, next, day);
            return;
        }
        Settle(sections.Break, changes, deal, how, old, cover, next, five, day);
        // Whoever has the role again in another way has nothing left to settle.
        if (moved)
            foreach (var change in changes.List.Where(c => c.Letter == Reply.Open && c.Old == evening)) change.Letter = Reply.Over;
    }

    private static void SettleReturn(ChangeSection changes, string next, int day)
    {
        foreach (var change in Enumerable.Reverse(WayBack(changes, next, day).Where(c => c.Letter == Reply.Open).ToList()))
        {
            change.Letter = Reply.RoleBack;
            GiveSteps(changes, change, Way.Letter);
        }
    }

    private static List<string> Starters() => GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().Select(p => p.Id).ToList();

    /// <summary>The changes that giving this player the role takes back on that day, free for everybody.</summary>
    private static IEnumerable<Swap> WayBack(ChangeSection changes, string next, int day) =>
        changes.List.Where(c => c.Done && c.How != How.Lapsed && c.Old == next && day > c.Day && day <= c.Until);

    /// <param name="takers">Everybody but the IGL who led that day, with the agreement that held then. It ends once one of the two has left.</param>
    /// <param name="back">Whether the IGL has the role again in the evening.</param>
    private static How Decide(ChangeSection changes, Accord? deal, IReadOnlyCollection<(string Id, string Deal)> takers, string next, int day, bool back)
    {
        var open = deal != null && day >= deal.From && day <= deal.Until;
        if (deal != null && takers.Any(t => t.Deal == deal.Id && (!open || t.Id != deal.New))) return How.Broken;
        if (WayBack(changes, next, day).Any()) return How.Return;
        return open && takers.All(t => t.Deal == deal!.Id) ? How.Agreed : back ? How.HandedBack : How.Without;
    }

    /// <summary>Whether losing the role matters to them: they have it for good and don't only play their own game.</summary>
    private static bool IsHeld(int voice, bool cover) => !cover && voice >= 0;

    /// <summary>Who loses how much, with a row for everybody in the five. Nothing is changed.</summary>
    private static List<Loss> Costs(How how, string old, int voice, bool cover, string next, IEnumerable<string> five)
    {
        var losses = new List<Loss>();
        var (held, broken, back) = (IsHeld(voice, cover), how == How.Broken, how == How.HandedBack);

        if (broken) Add(old, Part.Old, voice, !held ? OneStep : voice > 0 ? ThreeSteps : TwoSteps, held ? Way.Never : Way.Wins);
        else if (!held) Add(old, Part.Old, voice, 0, Way.Never);
        else if (voice > 0 && !back) Add(old, Part.Old, voice, TwoSteps, Way.Letter);
        else Add(old, Part.Old, voice, OneStep, Way.Wins);

        var likes = VoiceOf(next);
        Add(next, Part.New, likes, likes > 0 ? 0 : OneStep, Way.Wins);

        foreach (var id in five.Distinct().Where(id => id != old && id != next))
        {
            var theirs = VoiceOf(id);
            if (theirs == 0) Add(id, Part.Watcher, theirs, OneStep, Way.Wins);
            else if (theirs < 0 || !held || back) Add(id, Part.Watcher, theirs, 0, Way.Never);
            else if (broken) Add(id, Part.Watcher, theirs, TwoSteps, Way.Wins);
            else Add(id, Part.Watcher, theirs, OneStep, voice > 0 ? Way.Letter : Way.Wins);
        }
        return losses;

        void Add(string id, Part part, int says, int steps, Way way)
        {
            if (IsOwn(id)) losses.Add(new() { Id = id, Part = part, Voice = says, Steps = steps, Way = way });
        }
    }

    private static void Settle(BreakSection? breaks, ChangeSection changes, Accord? deal, How how, string old, bool cover, string next, List<string> five, int day)
    {
        // An agreement keeps its terms, also what breaking it costs.
        var voice = how == How.Broken ? deal!.OldVoice : VoiceOf(old);
        if (how == How.Broken) cover = deal!.Covered;
        var change = new Swap { Id = $"{day}-{old}-{next}", Day = day, Old = old, New = next, How = how, Covered = cover, Until = day + 1 + ReturnDays };
        if (!Note(changes, change)) return;
        if (how == How.Broken && deal!.New == next && day < deal.From) change.AgreedFrom = deal.From;
        if (how == How.Broken && IsHeld(voice, cover)) AddBreak(breaks, deal!, day, lasting: voice > 0);
        if (how == How.Agreed)
        {
            (change.Fee, change.Asked) = (deal!.Fee, deal.Asked);
            if (change.Fee > 0) change.Booked = BookFee(old, change.Fee, change.Id);
            // Free on request, but the IGL didn't choose it.
            if (deal.Asked != "" && IsHeld(deal.OldVoice, deal.Covered) && IsOwn(old))
                Lose(changes, change, new() { Id = old, Part = Part.Old, Voice = deal.OldVoice, Steps = OneStep, Way = Way.Wins });
        }
        else
        {
            foreach (var loss in Costs(how, old, voice, cover, next, five)) Lose(changes, change, loss);
            if (how == How.Without && voice > 0 && IsHeld(voice, cover) && IsOwn(old) && change.Losses.Any(l => l.Way == Way.Letter && l.Lost > 0)) change.Letter = Reply.Open;
        }
        change.Done = true;
        GameParts.Refresh();
    }

    // Our file can hold the same change already. Then it was at least begun, and nothing may happen twice.
    private static bool Note(ChangeSection changes, Swap change)
    {
        if (changes.List.Exists(c => c.Id == change.Id)) return false;
        changes.List.Add(change);
        Shorten(changes);
        return true;
    }

    /// <summary>Keeps the last ones, and older ones for as long as something can still come of them.</summary>
    private static void Shorten(ChangeSection changes)
    {
        var extra = changes.List.Count - KeptChanges;
        changes.List.RemoveAll(c => extra-- > 0 && Today - 1 > c.Until && !c.Losses.Exists(l => l.HeldUntil >= Today));
    }

    // The game uses both reasons too. A pending save has no Swap yet, so keep the counts with the section.
    private static Dictionary<string, int> FallsToday()
    {
        var falls = new Dictionary<string, int>();
        var reasons = new[] { MentalChangeReason.PromiseFailed, MentalChangeReason.LockerRoomToxicity };
        foreach (var player in GlobalValues.DataTeam.GetAllPlayers().Snapshot())
            foreach (var reason in reasons)
                if (StepsToday(player, reason, rising: false) is > 0 and var count) falls[$"{reason}-{player.Id}"] = count;
        return falls;
    }

    private static void Lose(ChangeSection changes, Swap change, Loss loss)
    {
        var player = DataPlayers.Get(loss.Id);
        loss.Before = loss.After = Mood(player);
        loss.Tried = Math.Clamp(loss.Before - MoraleFloor, 0, loss.Steps);
        change.Losses.Add(loss);
        var reason = change.How == How.Broken ? MentalChangeReason.PromiseFailed : MentalChangeReason.LockerRoomToxicity;
        if (changes.CheckingSave && loss.Steps > 0
            && StepsToday(player, reason, rising: false) > ((changes.FallsDay == Today ? changes.Falls : null)?.GetValueOrDefault($"{reason}-{loss.Id}") ?? 0))
        {
            if (!changes.Warned) Plugin.Logger.LogWarning("The game already records a fall in morale for a pending IGL change. Matching losses are left alone.");
            changes.Warned = true;
            return;
        }
        if (loss.Tried == 0) return;
        player.ApplyMentalShift(-loss.Tried, reason);
        // Our own fall must not hide a second one for the same player, while the day is still pending.
        if (changes.CheckingSave) (changes.Falls ??= new())[$"{reason}-{loss.Id}"] = StepsToday(player, reason, rising: false);
        if (changes.CheckingSave) changes.FallsDay = Today;
        loss.After = Mood(player);
        Hold(change, loss);
    }

    private static void Lapse(ChangeSection changes, Accord deal, int day)
    {
        if (!IsOwn(deal.Old) || !IsOwn(deal.New)) return;
        var change = new Swap { Id = $"{day}-{deal.Old}-{deal.New}-lapsed", Day = day, Old = deal.Old, New = deal.New, How = How.Lapsed, Covered = deal.Covered, Asked = deal.Asked, Until = day + 1 + ReturnDays };
        if (!Note(changes, change)) return;
        if (deal.NewVoice >= 0) Lose(changes, change, new() { Id = deal.New, Part = Part.New, Voice = deal.NewVoice, Steps = OneStep, Way = Way.Wins });
        change.Done = true;
    }

    /// <summary>One step for everybody who lost one and waits for this. Never above the level from before.</summary>
    private static void GiveSteps(ChangeSection changes, Swap change, Way way)
    {
        foreach (var loss in change.Losses.Where(l => l.Way == way && !l.Returned && l.Lost > 0))
        {
            loss.Returned = true;
            if (DataPlayers.Get(loss.Id) is not { } player || !Own(player) || Mood(player) >= loss.Before) continue;
            // Only a pending day on load can already have given this step. Ordinary chats use the same reason.
            var seen = changes.CheckingSave && StepsToday(player, MentalChangeReason.PositiveDialog) >
                changes.List.SelectMany(c => c.Losses).Count(l => l.Id == loss.Id && l.ReturnedOn == Today);
            loss.ReturnedOn = Today;
            if (!seen) player.ApplyMentalShift(OneStep, MentalChangeReason.PositiveDialog);
        }
    }

    private static string LetterTag(Swap change) => $"[QP:{change.Id}-letter]";

    /// <summary>
    /// A letter the game has booked, but that is still open in our file, which is behind then. It is used up. Nobody can tell whether the step came with it, so none is given.
    /// </summary>
    private static bool UsePaid(Swap change)
    {
        if (change.Letter != Reply.Open || PaidOn(LetterTag(change)) is not { } amount) return false;
        (change.Letter, change.Fee, change.Booked) = (Reply.Paid, amount, true);
        foreach (var loss in change.Losses.Where(l => l.Way == Way.Letter)) loss.Returned = true;
        return true;
    }

    private static int? PaidOn(string tag) => DataFinances.Club?.Transactions.Snapshot().FirstOrDefault(t => t.Description?.EndsWith(tag, StringComparison.Ordinal) == true) is { } paid
        ? Math.Abs(paid.Amount) : null;

    private static void CountWins(ChangeSection? changes)
    {
        if (changes == null || changes.Day == Today) return;
        var day = Today - 1;
        changes.Day = Today;
        var open = changes.List.Where(c => c.Done && day <= c.Until && day > c.Day).ToList();
        if (Cheats.Loyal)
        {
            MoveDates(changes, day, 1);
            return;
        }
        // The last loss first, as nobody rises above the level before it.
        if (open.Exists(c => c.Wins < WinsToSettle) && Won(day) is > 0 and var won)
            foreach (var change in Enumerable.Reverse(open))
                if ((change.Wins += won) >= WinsToSettle) GiveSteps(changes, change, Way.Wins);
        foreach (var change in changes.List.Where(c => c.Letter == Reply.Open && (Today > c.Until || !IsOwn(c.Old)))) change.Letter = Reply.Over;
        Shorten(changes);

        static int Won(int day) => MatchStorage.GetByDateRange(new(Date(day).Ticks), new(Date(day + 1).AddTicks(-1).Ticks), null).Snapshot()
            .Count(m => Official(m) && m.WinnerId == GlobalValues.TeamId);
    }

    /// <summary>Once, whatever the game or a save did in between. False if the game didn't book it.</summary>
    private static bool BookFee(string id, int fee, string change)
    {
        var tag = $"[QP:{change}]";
        if (!PlusContracts.IsBooked(tag)) PlusTerms.Book(fee, T($"Promised place settled with {DataPlayers.Get(id)?.Nick}"), tag);
        return PlusContracts.IsBooked(tag);
    }

    /// <summary>The wage that is booked when this day ends, as the role went over as agreed, or 0. A payment plan must leave that money alone until then.</summary>
    internal static int FeeTonight()
    {
        lock (Gate)
        {
            if (Cheats.Loyal || Current?.Sections is not { Talk: { } talk, Change: not null } sections || LiveDeal(talk) is not { Fee: > 0 } deal
                || Today < deal.From || Today > deal.Until) return 0;
            var led = LedByOthers(StartedOn(sections, Today), deal.Old).Select(s => s.Leader).ToList();
            if (Igl(GlobalValues.DataTeam)?.Id is { } now && IsSwitch(talk, now)) led.Add(now);
            return led.Count > 0 && led.TrueForAll(id => id == deal.New) ? deal.Fee : 0;
        }
    }

    /// <summary>The old notice settles the handover in Club immediately. Keep the previous holder for any series still to judge.</summary>
    private static void RoleGiven(Book book, DataPlayer player) => WithSections(book, sections =>
    {
        if (sections.Talk is not { } talk || LedByOthers(StartedOn(sections, Today), Holder(talk).Id).Any()) return;
        (talk.Igl, talk.Cover, talk.Since, talk.Benched) = (player.Id, false, Today, "");
    });

    // For the windows

    /// <param name="Covered">The IGL only covers, or did when it was agreed.</param>
    /// <param name="Asked">The team asked for it after bad results.</param>
    internal sealed record IglTerms(DataPlayer Old, DataPlayer New, int OldVoice, int NewVoice, DateTime From, DateTime Until, int Fee, bool Covered, bool Asked);
    /// <param name="Known">Whether what they lose is certain. Otherwise the window may only name the most they could lose.</param>
    internal sealed record IglCost(DataPlayer Player, Part Part, int Voice, int Steps, bool Known);

    /// <summary>What it would mean to give a player the role now.</summary>
    /// <param name="How">Null if nobody minds, as the role is empty, the IGL can't play or this part rests.</param>
    /// <param name="Agreement">The one that is open with the present IGL, with whoever was named there.</param>
    /// <param name="CanTalk">Whether there is something to agree on first.</param>
    /// <param name="CanPay">False if the change is agreed and the club can't pay for it now.</param>
    /// <param name="Refusal">The setting used in the warning about breaking the agreement.</param>
    internal sealed record IglQuestion(How? How, IReadOnlyList<IglCost> Costs, IglTerms? Agreement = null, bool CanTalk = false, bool CanPay = true,
        AfterBreak Refusal = AfterBreak.Off);

    internal sealed record IglRow(DataPlayer Player, Part Part, int Voice, int Steps, int Tried, int Lost);
    /// <param name="Covered">The one before only covered.</param>
    /// <param name="AgreedFrom">The first day the new IGL had agreed to, if you didn't wait for it.</param>
    internal sealed record IglNews(string Id, How How, string Old, string New, bool Covered, DateTime? AgreedFrom, IReadOnlyList<IglRow> Rows);

    internal static IglQuestion AskIgl(DataPlayer next)
    {
        lock (Gate)
        {
            var nothing = new IglQuestion(null, Array.Empty<IglCost>());
            if (Cheats.Loyal || Current?.Sections is not { Talk: { } talk, Change: { } changes } sections) return nothing;
            var (old, cover) = Holder(talk);
            if (!IsSwitch(talk, next.Id)) return nothing;
            var live = LiveDeal(talk);
            // One that has ended with somebody's departure still counts for a match before that.
            var takers = LedByOthers(StartedOn(sections, Today), old).Select(s => (s.Leader, s.Deal)).Append((next.Id, live?.Id ?? "")).ToList();
            var deal = live ?? (talk.Agreement is { } ended && takers.Exists(t => t.Item2 == ended.Id) ? ended : null);
            var how = Decide(changes, deal, takers, next.Id, Today, back: false);
            var broken = how == How.Broken;
            if (broken) cover = deal!.Covered;
            var losses = how is How.Return or How.Agreed ? new List<Loss>() : Costs(how, old, broken ? deal!.OldVoice : VoiceOf(old), cover, next.Id, Starters());
            // An agreement has told what its IGL thinks, and who only covers never loses more or less.
            return new(how, losses.Select(l => (Loss: l, Player: DataPlayers.Get(l.Id))).Select(l => new IglCost(l.Player, l.Loss.Part, l.Loss.Voice, l.Loss.Steps,
                    IsAsked(l.Player) || l.Loss.Part == Part.Old && (broken || cover))).ToList(),
                deal == null ? null : TermsOf(deal), NewDeal(sections, next) != null, how != How.Agreed || DataFinances.Club.OperationalBudget >= deal!.Fee,
                broken ? PersonSettings.Broken.Value : AfterBreak.Off);
        }
    }

    /// <summary>What both would say to a change, or null if there is nothing to talk about. After this their Voice is known.</summary>
    internal static IglTerms? TalkIgl(DataPlayer next)
    {
        lock (Gate)
        {
            if (Current?.Sections is not { } sections || NewDeal(sections, next) is not { } deal) return null;
            Learn(deal.Old, PersonTrait.Voice);
            Learn(deal.New, PersonTrait.Voice);
            return TermsOf(deal);
        }
    }

    /// <summary>Everybody the IGL could agree on now. It teaches nobody's Voice.</summary>
    internal static List<DataPlayer> IglChoices()
    {
        lock (Gate)
            return Current?.Sections is { } sections ? GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().Where(p => NewDeal(sections, p) != null).ToList() : new();
    }

    private static IglTerms TermsOf(Accord deal) =>
        new(DataPlayers.Get(deal.Old), DataPlayers.Get(deal.New), deal.OldVoice, deal.NewVoice, Date(deal.From), Date(deal.Until), deal.Fee, deal.Covered, deal.Asked != "");

    private static Accord? NewDeal(Sections sections, DataPlayer next)
    {
        if (Cheats.Loyal || sections is not { Talk: { } talk, Change: not null }) return null;
        var (old, cover) = Holder(talk);
        if (old == next.Id || !Own(next) || !Starts(next) || Cover(next).Again != null || DataPlayers.Get(old) is not { } before || !Own(before)
            || Refuses(old) || Refuses(next.Id) || AskPart(DuoName, () => DuoBusy(old) || DuoBusy(next.Id))) return null;
        // Somebody else has led today already. That is settled in the evening and can't be agreed on any more.
        if (talk.Benched == "" && Igl(GlobalValues.DataTeam)?.Id != old || LedByOthers(StartedOn(sections, Today), old).Any()) return null;
        var voice = Voice(before);
        var asked = RequestAbout(old);
        // Agreed with the same one after that request already: those days stand, or it could be put off for ever, for free.
        if (asked != "" && LiveDeal(talk) is { } live && live.New == next.Id && live.Asked == asked) return live;
        var wait = !IsHeld(voice, cover) ? NextDay : voice > 0 && asked == "" ? LongNotice : ShortNotice;
        return new()
        {
            Asked = asked,
            Id = $"{Today}-{old}-{next.Id}", Old = old, New = next.Id, OldVoice = voice, NewVoice = Voice(next), Covered = cover, Made = Today,
            From = Today + wait, Until = Today + wait + DealDays, Fee = wait == LongNotice ? before.Salary : 0
        };
    }

    /// <summary>Everything a question or a talk says, to notice what has changed behind the window.</summary>
    private static string Said(IglQuestion question) => $"{question.How} {question.Refusal} {Said(question.Agreement)} "
        + string.Join(" ", question.Costs.Select(c => $"{c.Player.Id} {c.Part} {c.Voice} {c.Steps} {c.Known}"));

    private static string Said(IglTerms? terms) => terms == null ? ""
        : $"{terms.Old.Id} {terms.New.Id} {terms.OldVoice} {terms.NewVoice} {terms.From.Ticks} {terms.Until.Ticks} {terms.Fee} {terms.Covered} {terms.Asked}";

    /// <summary>One agreement at a time. The one before ends, and whoever was named there minds this evening.</summary>
    /// <param name="shown">What the talk said. With other terms by now nothing is agreed.</param>
    internal static bool AgreeIgl(DataPlayer next, IglTerms? shown)
    {
        var done = false;
        ChangeSections(sections =>
        {
            if (shown == null || NewDeal(sections, next) is not { } deal || Said(TermsOf(deal)) != Said(shown)) return;
            var talk = sections.Talk!;
            if (talk.Agreement is { } before && before.New != deal.New)
            {
                before.Asked = ""; // The request goes on with the new agreement.
                talk.Dropped.Add(before);
            }
            talk.Dropped.RemoveAll(d => d.New == deal.New);
            talk.Agreement = deal;
            if (deal.Asked != "") HandOver(deal.Asked);
            done = true;
        });
        return done;
    }

    /// <summary>What the last evening brought, for the list. A change nobody could mind isn't there.</summary>
    internal static List<IglNews> IglToday()
    {
        lock (Gate) return JustSettled(Current?.Sections?.Change).Select(NewsOf).ToList();
    }

    private static List<Swap> JustSettled(ChangeSection? changes) =>
        (changes?.List ?? new()).Where(c => c.Done && c.Day == Today - 1 && (c.Losses.Count > 0 || SpeakerOf(c) != null)).ToList();

    private static IglNews NewsOf(Swap change) => new(change.Id, change.How, change.Old, change.New, change.Covered, change.AgreedFrom > 0 ? Date(change.AgreedFrom) : null,
        change.Losses.Where(l => DataPlayers.Get(l.Id) != null).Select(l => new IglRow(DataPlayers.Get(l.Id), l.Part, l.Voice, l.Steps, l.Tried, l.Lost))
            .Concat(SpeakerOf(change) is { } speaker ? new[] { new IglRow(speaker, Part.Watcher, 0, 0, 0, 0) } : Array.Empty<IglRow>()).ToList());

    /// <summary>The answer to the letter of the one who lost the role. With the role back the steps come back in the evening, if they still have it.</summary>
    internal static bool AnswerIgl(string id, bool pay)
    {
        var done = false;
        DataPlayer? ask = null;
        ChangeSections(sections =>
        {
            if (Cheats.Loyal || sections.Change is not { } changes || changes.List.Find(c => c.Id == id) is not { Done: true, Letter: Reply.Open } change || Today > change.Until
                || DataPlayers.Get(change.Old) is not { } player || !Own(player) || UsePaid(change)) return;
            if (!pay)
            {
                if (!Starts(player)) return;
                if (!IsReturn(player))
                {
                    ask = player;
                    return;
                }
                GlobalValues.DataTeam.SetIGL(player.Id);
                done = player.IsIGL;
                return;
            }
            if (DataFinances.Club.OperationalBudget < player.Salary || !BookFee(player.Id, player.Salary, id + "-letter")) return;
            (change.Letter, change.Fee, change.Booked) = (Reply.Paid, player.Salary, true);
            GiveSteps(changes, change, Way.Letter);
            done = true;
        });
        if (done) GameParts.Refresh();
        if (ask != null) Appoint(ask);
        return done;
    }

    /// <summary>Whether the one from the letter gets the role back for free. Not if that breaks a newer agreement, so then the usual question comes first.</summary>
    private static bool IsReturn(DataPlayer player) => AskIgl(player).How is null or How.Return;
}
