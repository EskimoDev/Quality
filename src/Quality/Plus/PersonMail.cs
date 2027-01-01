using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

internal static partial class PersonCharacter
{
    private const string Card = "person-date";

    private abstract class Question
    {
        public string Subject { get; set; } = "";
        public int Sent { get; set; }
        public long SentTicks { get; set; }
        public bool Stop { get; set; }
        internal abstract void Open();
    }

    private static void AttachMail()
    {
        AttachIglMail();
        EmailCards.Register(Plugin.Id, WordCard, DrawWordLetter);
        EmailCards.Register(Plugin.Id, Card, DrawLetter);
        EmailCards.RegisterQuestion(Plugin.Id, Card, card => { lock (Gate) return Questions().OfType<Matter>().Any(m => Key(m) == card.Data && Matches(card.Email, m)); });
        DayAdvance.Before(Plugin.Id, day => Change(_ =>
        {
            var letters = Questions();
            var changes = IglQuestions();
            var isNew = letters.Any(m => m.Stop && LetterOf(m) is { IsRead: false });
            foreach (var m in letters) m.Stop = false;
            foreach (var c in changes) isNew |= IsNewNow(c);
            if (!Skips.IsSkipping || letters.Count + changes.Count == 0) return;
            day.Stop();
            // The game's bubble shows a new one. Later the player has to see what stops the skip, but not on a visit to this page days later.
            var today = Today;
            if (!isNew) GamePages.WhenFree(GamePages.Current ?? "home", () =>
            {
                if (Today != today) return;
                if (letters.Count == 0)
                {
                    if (IglQuestions().Contains(changes[0])) OpenIglQuestion(changes[0]);
                }
                else if (Questions().Contains(letters[0])) letters[0].Open();
            });
        }));
    }

    /// <summary>"Not now" is an answer too. A final decision has no date, so it asks until there is an answer.</summary>
    private static bool Asks(Matter m) => m.State is Stage.Notice or Stage.Remedy or Stage.Final && string.IsNullOrEmpty(m.Answer) && (m.Row == 3 || Today <= m.Until);

    /// <summary>A contract offered since the matter began, or the loan chosen in the letter, is the answer for as long as it runs.</summary>
    private static bool InTalks(DataPlayer p, Matter m)
    {
        var contract = ContractMatter(m);
        if (contract && PlusClauses.BidFor(p)?.Answer != null) return true; // Kept there until the player compares the two offers.
        return DataOffers.HasActiveNegotiations(p) && DataOffers.ContractOffers.Snapshot().Concat(DataOffers.TransferOffers.Snapshot())
            .Concat(DataOffers.ContractTransfers.Snapshot()).Any(o => o._isActiveNegolations && o.UserId == p.Id && (o.Id == m.Loan
                || contract && DataTeam.IsOwnedByUser(o.TeamInput) && o.CreateDate.Date.Ticks >= Date(m.Began).Ticks));
    }

    // Someone released today is still in the record until the day is over.
    private static List<Question> Questions()
    {
        lock (Gate)
        {
            if (Current is not { } book) return new();
            var list = book.Clubs.GetValueOrDefault(GlobalValues.TeamId)?.Members.Keys.Select(id => Live(id) is { } m && Asks(m)
                && DataPlayers.Get(id) is { } p && DataTeam.IsOwnedByUser(p.TeamId) && !InTalks(p, m) ? m : null).OfType<Question>().ToList() ?? new();
            WithPart(book, RequestName, _ => list.AddRange(RequestQuestions()));
            WithPart(book, DuoName, _ => list.AddRange(DuoQuestions()));
            WithPart(book, MoveName, _ => list.AddRange(MoveQuestions()));
            WithPart(book, AcademyName, _ => list.AddRange(AcademyQuestions()));
            WithPart(book, RivalName, _ => list.AddRange(RivalQuestions()));
            return list;
        }
    }

    // The game sends no email about an offer that goes out, so nothing else would count the questions again.
    private static void OfferSent()
    {
        if (Active) EmailCards.Refresh();
    }

    internal static bool Visible(string id) => PersonSettings.Texts.Value && !Hidden(id);

    private static string Event(Matter m) => OwnNotice(m)?.Event ?? m.Cause switch
    {
        Cause.Promise when m.Maps == 0 => T("A promised starting place"), // Someone stepped back for a player who has left.
        Cause.Promise when m.Place == PlusPlace.Starter => T($"Starting place not given: {m.Played} of {m.Maps} maps, {m.Required} promised"),
        Cause.Promise => T($"Rotation: {m.Played} of {m.Maps} maps, {m.Required} promised"),
        Cause.Bench => T($"{m.Played} of {m.Maps} maps"),
        Cause.Rank => T($"World ranking: #{m.Required} to #{m.Maps}"),
        Cause.Bid => T($"Offer refused: ${m.Price:N0}"),
        Cause.Role => T("IGL in matches"),
        Cause.Mate => T($"Agreed terms: {DataPlayers.Get(m.Mate)?.Nick}"),
        _ => T("Transfer request")
    };

    private static string Outcome(DataPlayer p, Matter m) => m.Row switch
    {
        3 => T($"No new contract at {GlobalValues.DataTeam.Name}"),
        2 => T($"Offer open until {Date(m.Until):d MMMM yyyy}."),
        1 => T($"${p.Salary:N0} now, ${m.Monthly:N0} a month."),
        _ when m.Cause == Cause.Role => T("One month's wage"),
        _ => PersonPage.Missed(p.Id)
    };

    private static string Happened(Matter m) => OwnNotice(m)?.Happened ?? m.Cause switch
    {
        Cause.Promise when m.Maps == 0 => T("The agreement was a starting place, and I don't have one."),
        Cause.Promise when m.Place == PlusPlace.Starter => T($"The agreement was a starting place. I could have played {m.Maps} maps, and I played {m.Played}. It should be {m.Required}."),
        Cause.Promise => T($"The agreement was a place in the rotation. I could have played {m.Maps} maps, and I played {m.Played}. It should be {m.Required}."),
        Cause.Bench => T($"I played {m.Played} of the last {m.Maps} maps. I'd like that to change."),
        Cause.Rank => T($"We were #{m.Required} in the world a year ago and are #{m.Maps} now. I'd like to talk about that."),
        Cause.Bid => T($"You turned down an offer of ${m.Price:N0} for me. I'd like to talk about my contract."),
        Cause.Role => T("I was the IGL, and now I'm not. I'd like the role back, or one month's wage."),
        Cause.Mate => T($"You agreed that {DataPlayers.Get(m.Mate)?.Nick} would stay. That isn't the case any more."),
        _ => T("I'd like to talk about my future here.")
    };

    private static string Consequences(DataPlayer p, Matter m)
    {
        var until = Date(m.Until);
        if (m.Row == 0)
        {
            var notice = T($"We can settle this until {until:d MMMM yyyy}.");
            if (m.Cause == Cause.Role) return notice;
            var club = Current!.Clubs[GlobalValues.TeamId];
            notice += " " + (MissedRow(club, club.Members[p.Id], p, m) switch
            {
                3 => T("After that I won't sign a new contract here."),
                2 => T($"After that you have {PlusNumbers.CountedDays / Week} more weeks."),
                _ => T($"After that it costs ${p.Salary:N0}.")
            });
            if (PlusContracts.For(p) is { } terms && PlusClauses.Has(terms))
            {
                var reduced = CutClause(terms);
                if (reduced < terms.Clause.Amount) notice += " " + T($"My release clause would fall to ${reduced:N0}.");
            }
            return notice;
        }
        var result = T("The deadline has passed.") + " " + (m.Row switch
        {
            3 => T("I won't sign a new contract here."),
            2 => T($"It can still be put right until {until:d MMMM yyyy}."),
            _ => T($"We can still agree until {until:d MMMM yyyy}. It costs ${p.Salary:N0} now.")
        });
        if (m.Row == 1 && m.Monthly > p.Salary) result += " " + T($"My wage would be ${m.Monthly:N0} a month from then on.");
        if (m.Clause > m.Reduced) result += " " + T($"My release clause is now ${m.Reduced:N0}, down from ${m.Clause:N0}.");
        return result;
    }

    private static string HiddenNotice(Matter m) => T($"There is something to settle by {Date(m.Until):d MMMM yyyy}.");

    private static void Letter(DataPlayer p, Matter m, int deadline = 0)
    {
        m.Subject = m.Row == 0 ? T($"{p.Nick}: let's settle this by {Date(m.Until):d MMMM yyyy}")
            : T($"{p.Nick}: the deadline passed on {Date(deadline):d MMMM yyyy}");
        (m.Sent, m.SentTicks) = (Today, 0); // The game counts the new one before Send returns.
        var body = Visible(p.Id) && m is not { Cause: Cause.Bench, Maps: 0 } ? Happened(m) + "\n\n" + Consequences(p, m) : HiddenNotice(m);
        var mail = EmailCards.Send(Plugin.Id, Card, Key(m), m.Subject, body + "\n\n" + Emails.Link(p), EmailAuthorFactory.Create(p));
        m.SentTicks = mail.Date.Ticks;
        m.Stop = true;
    }

    // EmailCards distinguishes even identical subjects on the same day. Older saves kept just the day.
    private static bool Matches(DataEmail e, Question m) => e.Subject == m.Subject &&
        (m.SentTicks != 0 ? e.Date.Ticks == m.SentTicks : e.Date.Date.Ticks == Date(m.Sent).Ticks);

    private static DataEmail? LetterOf(Question m) => DataEmails.Emails.Snapshot().LastOrDefault(e => e != null && Matches(e, m));

    /// <summary>The answers are on the letter's card, so a letter that was deleted is sent again.</summary>
    private static void OpenLetter(Matter m)
    {
        if (CalendarController.Instance is { IsDayInProgress: true }) return; // The day may be adding emails right now.
        var letter = LetterOf(m);
        if (letter == null)
            lock (Gate)
                if (Current?.Clubs.GetValueOrDefault(GlobalValues.TeamId)?.Members.Keys.FirstOrDefault(id => Live(id) == m) is { } id && DataPlayers.Get(id) is { } player)
                {
                    var stop = m.Stop;
                    Letter(player, m, m.Missed);
                    m.Stop = stop; // The player is reading it right now.
                    letter = LetterOf(m);
                }
        if (letter != null) AgreedPage.OpenEmail(letter);
        else GamePages.Open("inbox");
    }

    /// <summary>The letters that can still be answered. The game doesn't know that they can.</summary>
    internal static HashSet<IntPtr> OpenLetters()
    {
        lock (Gate)
        {
            var matters = Current?.Clubs.GetValueOrDefault(GlobalValues.TeamId)?.Members.Keys.Select(Live).Where(m => m != null).ToList() ?? new();
            var changes = OpenIglLetters().ToHashSet();
            var questions = Questions(); // Those of the other parts too.
            return matters.Count + changes.Count + questions.Count == 0 ? new() : DataEmails.Emails.Snapshot()
                .Where(e => e != null && (matters.Any(m => Matches(e, m!)) || questions.Any(q => Matches(e, q)) || changes.Contains((e.Subject, e.Date.Ticks)))).Select(e => e.Pointer).ToHashSet();
        }
    }

    internal static List<(DataPlayer Player, string What, DateTime Until, Action Open)> Coming()
    {
        var list = new List<(DataPlayer, string, DateTime, Action)>();
        lock (Gate)
        {
            if (Current?.Clubs.GetValueOrDefault(GlobalValues.TeamId) is not { } club) return list;
            foreach (var (id, person) in club.Members)
                if (Visible(id) && Live(id) is { State: Stage.Notice or Stage.Remedy or Stage.Start or Stage.Price or Stage.Keep or Stage.Academy } m
                    && DataPlayers.Get(id) is { } player)
                    list.Add((player, m.State == Stage.Notice ? T("let's settle this") : m.State == Stage.Remedy ? T("the deadline passed") : T("Agreed terms"),
                        Date(m.Until), () => OpenLetter(m)));
            foreach (var change in OpenSwaps(Current.Sections).Where(c => Visible(c.Old)))
                list.Add((DataPlayers.Get(change.Old), T("let's settle this"), Date(change.Until), () => OpenIglLetter(change)));
            if (Igl(GlobalValues.DataTeam) is { } igl && Covers(club, igl) && CoverEnd(club, igl) is var end && end >= Today)
                list.Add((igl, T("covers as IGL until then"), Date(end), () => GamePages.Open("squad")));
        }
        return list;
    }

    internal sealed record PageLine(string What, DateTime Date, DateTime? Missed, string Outcome, string Detail, string Result, Action Open);

    internal static PageLine? First(DataPlayer player)
    {
        lock (Gate)
        {
            if (Live(player.Id) is not { State: not Stage.Waiting } m || !Visible(player.Id)) return null;
            var missed = m.Missed == 0 ? (DateTime?)null : Date(m.Missed);
            var outcome = m.Row switch
            {
                1 => T("After a missed deadline: one month's wage"),
                2 => T("After a missed deadline: 8 more weeks"),
                3 => T("After a missed deadline: no new contract here"),
                _ => Outcome(player, m)
            };
            var text = m.State switch
            {
                Stage.Price => T($"Agree a price: ${m.Price:N0}"),
                Stage.Keep => DataPlayers.Get(m.Mate)?.Nick ?? T("Starter"),
                Stage.Start => T("Starter"),
                Stage.Academy => T("Academy"),
                _ => Event(m)
            };
            var detail = m.Clause > 0 && m.State is Stage.Final or Stage.Remedy or Stage.Start
                ? T($"Release clause ${m.Reduced:N0}, was ${m.Clause:N0}") : m.Row == 3 ? Outcome(player, m) : "";
            return new(text, m.State == Stage.Final ? missed ?? Date(m.Until) : Date(m.Until), missed, outcome,
                detail, m.Row == 3 && m.Clause > 0 ? Outcome(player, m) : "", () => OpenLetter(m));
        }
    }

    private static void Alternatives(DataPlayer p, Matter m)
    {
        var key = Key(m);
        var price = p.TransferCost;
        var wage = p.Salary;
        var page = ModMenu.Window(Plugin.Id, T("Agreed terms")).Choices(430f).Note(Outcome(p, m));
        void Add(Choice choice, string label, string other = "")
        {
            if (!CanChoose(p, m, choice)) return;
            page.WindowAction(label, () =>
            {
                ModMenu.Close();
                if (wage == p.Salary) Choose(p, key, choice, other, price);
            }, () => true);
        }
        if (m.Cause != Cause.Bench) Add(Choice.Rotate, T("Rotation")); // The letter has it already.
        Add(Choice.Price, T($"${price:N0} until {Date(Today + AgreementDays):d MMMM yyyy}."));
        if (PlusCharacter.ToKeep(p) is { } mate)
            Add(Choice.Keep, T($"{mate.Nick} until {Date(Today + AgreementDays):d MMMM yyyy}."), mate.Id);
        if (StarterLoan(p) is { } loan) Add(Choice.Loan, T($"Loan: {loan.To?.Name}, starter"), loan.Offer.Id);
        ModMenu.Open(page.LastButton(T("Cancel"), () => ModMenu.Close()));
    }

    private static string StartTerms(DataPlayer p, Matter m)
    {
        if (!PlusCharacter.MayPromiseStarter(PlusContracts.Starters(p.Id))) return T("Five places are promised already.");
        return m.Row switch
        {
            3 => T($"{PlusNumbers.StarterMaps}% of the maps in the next {PlusNumbers.CountedDays / Week} weeks. No new contract until then."),
            2 when m.Until - Today == PlusNumbers.CountedDays => T($"{PlusNumbers.StarterMaps}% of the maps in the next {PlusNumbers.CountedDays / Week} weeks."),
            2 => T($"{PlusNumbers.StarterMaps}% of the maps by {Date(m.Until):d MMMM yyyy}."),
            1 => T($"${p.Salary:N0} now."),
            _ => T($"{PlusNumbers.StarterMaps}% of the maps. Nothing to pay.")
        };
    }

    private static string Agreement(DataPlayer p, Matter m) => m.State switch
    {
        Stage.Academy => PlacesRest ? T("Agreed: a move to the academy.")
            : T($"Agreed: the academy. Called up before {Date(m.Until):d MMMM yyyy}, {p.Nick} gets the rotation."),
        Stage.Price => T($"Agreed: a price of ${m.Price:N0} until {Date(m.Until):d MMMM yyyy}."),
        Stage.Keep => T($"Agreed: {DataPlayers.Get(m.Mate)?.Nick} stays until {Date(m.Until):d MMMM yyyy}."),
        _ when m.Place == PlusPlace.Rotation && m.State != Stage.Start => T($"Agreed: rotation, checked on {Date(m.Until):d MMMM yyyy}."),
        _ => T($"Agreed: a starting place, checked on {Date(m.Until):d MMMM yyyy}.")
    };

    // A settlement can close the matter immediately. Keep its line only as long as the letter.
    private static string MailKey(DataEmail email) => $"{email.Date.Ticks} {email.Subject}";

    private static void Receipt(Matter m, string text)
    {
        if (m.Subject == "" || Current?.Clubs.GetValueOrDefault(GlobalValues.TeamId) is not { } club) return;
        var letters = DataEmails.Emails.Snapshot().Where(e => e != null).ToList();
        var keys = letters.Select(MailKey).ToHashSet();
        foreach (var old in club.Receipts.Keys.Where(k => !keys.Contains(k)).ToList()) club.Receipts.Remove(old);
        if (letters.LastOrDefault(e => Matches(e, m)) is { } letter) club.Receipts[MailKey(letter)] = text;
    }

    private static string NotNow => T($"Your answer: {T("Not now")}.");

    /// <summary>The last line on a letter whose date has passed. Call it before the answer is cleared.</summary>
    private static void Expired(Matter m) => Receipt(m, (m.Answer == nameof(Choice.Leave) ? NotNow + " " : "") + T("The deadline has passed."));

    private static void DrawLetter(Panel panel, EmailCard card)
    {
        lock (Gate)
        {
            if (Current?.Clubs.GetValueOrDefault(GlobalValues.TeamId) is not { } club) return;
            var id = club.Members.FirstOrDefault(pair => pair.Value.Open is { } open && Key(open) == card.Data).Key;
            if (id == null || Live(id) is not { } m || !Matches(card.Email, m) || DataPlayers.Get(id) is not { } p)
            {
                var waits = club.Members.Values.Any(member => member.Later is { } later && Key(later) == card.Data); // It can still come back.
                var end = club.Receipts.GetValueOrDefault(MailKey(card.Email)) ?? (id == null && !waits ? T("There is nothing left to answer here.") : null);
                if (end == null) return;
                card.HidesLetter = !Visible(card.Email.Author.AuthorId);
                panel.Note(end);
                return;
            }
            var key = Key(m);
            card.HidesLetter = !Visible(id);
            if (m.State is Stage.Price or Stage.Keep or Stage.Start or Stage.Academy)
            {
                panel.Note(Agreement(p, m));
                return;
            }
            if (OwnNotice(m) is { } own)
            {
                card.HidesLetter = true;
                panel.Note(Visible(id) ? own.Happened + "\n\n" + Consequences(p, m) : HiddenNotice(m));
            }
            else if (card.HidesLetter) panel.Note(HiddenNotice(m));
            if (m.Answer == nameof(Choice.Maps)) panel.Note(Agreement(p, m));
            if (m.Answer == nameof(Choice.Leave)) panel.Note(m.Row == 3 ? T($"Agreed: the contract ends on {LoanWatch.DateOf(p.Contract.EndDate):d MMMM yyyy}.") : NotNow);
            var wage = p.Salary;
            var price = p.TransferCost;
            var until = Date(Today + AgreementDays);
            var cost = m.Row == 1 ? T($"${wage:N0} now.") + " " : "";
            var aim = Trait(id, PersonTrait.Aim);
            Button(Choice.Leave, m.Row == 3 ? T("Keep the contract") : T("Not now"),
                m.Row == 3 ? T($"It ends on {LoanWatch.DateOf(p.Contract.EndDate):d MMMM yyyy}, without a new one.")
                    : T($"You can still answer until {Date(m.Until):d MMMM yyyy}."), ButtonColor.Red);
            if (m is { Cause: Cause.Promise, Row: 0 })
            {
                var way = PlusPlaces.WayOut(p);
                Button(Choice.Lower, m.Place == PlusPlace.Starter ? T("Rotation instead") : T("End the promise"),
                    way == null ? T("The promise can't be lowered.") : m.Place == PlusPlace.Starter
                        ? T($"${way.Value.Price:N0} now. Then {PlusNumbers.RotationMaps}% of the maps count from today.")
                        : T($"${way.Value.Price:N0} now."), ButtonColor.Yellow);
                Button(Choice.Maps, T("You'll get your maps"),
                    T($"{PlusPlaces.ShareOf(m.Place)}% of the maps by {Date(m.Until):d MMMM yyyy}. Nothing to pay."), ButtonColor.Green);
            }
            else if (m.Cause == Cause.Role)
            {
                Button(Choice.Pay, T("Pay one month's wage"), T($"${wage:N0} now."), ButtonColor.Yellow);
                Button(Choice.Role, T($"Make {p.Nick} IGL again"), T("The role goes back today."), ButtonColor.Green);
            }
            else if (m.Row != 3 && ContractMatter(m))
            {
                var months = Math.Max(PersonNumbers.Long, NegotiationEngine.GetMinAcceptableContractMonths(p));
                var asked = PlusCharacter.StayWage(p, m.Wage, months);
                if (m.Row == 1) Rotate(ButtonColor.Yellow);
                else Button(Choice.Profile, T("Open the player page"), T("Make an offer yourself."), ButtonColor.Yellow);
                Button(Choice.Renew, T("New contract"), T($"{months} months at ${asked:N0} a month."), ButtonColor.Green);
            }
            else
            {
                if (m.Row == 3 || aim >= 0) Button(Choice.Start, T("You'll start"), StartTerms(p, m), ButtonColor.Yellow);
                else
                {
                    var mate = PlusCharacter.ToKeep(p);
                    Button(Choice.Keep, mate == null ? T("Keep a team-mate") : T($"{mate.Nick} stays"),
                        mate == null ? T("No team-mate is available.") : cost + T($"Not sold until {until:d MMMM yyyy}."), ButtonColor.Yellow, mate?.Id ?? "");
                }
                // Too little playing time has two answers of its own. A refused one says why.
                if (m.Cause == Cause.Bench && m.Row != 3)
                {
                    if (!PlacesRest)
                        Own(Choice.Rotate, T("Rotation"), m.Row == 1 ? T($"${wage:N0} now. Then {PlusNumbers.RotationMaps}% of the maps.")
                            : T($"{PlusNumbers.RotationMaps}% of the maps. Nothing to pay."));
                    if (ShowsAcademy(p))
                        Own(Choice.Academy, T("Move to the academy"), cost + (PlacesRest ? T("Moves today, same wage.")
                            : T($"Moves today, same wage. Called up within {PlusNumbers.CountedDays / Week} weeks: {PlusNumbers.RotationMaps}% of the maps.")));
                }
                if (m.Row != 3 && (aim == 0 || m.Row == 1 && aim < 0)) Price(Choice.Terms);
                else if (m.Row == 3 || aim < 0) Price(Choice.Price);
                else if (m.Row == 1 && m.Cause != Cause.Bench) Rotate(ButtonColor.Green);
                else
                {
                    var loan = StarterLoan(p);
                    Button(Choice.Loan, T("Loan as a starter"), loan?.To is { } clubTo ? T($"To {clubTo.Name}.") : T("No club has asked yet."),
                        ButtonColor.Green, loan?.Offer.Id ?? "");
                }
            }

            void Own(Choice choice, string label, string detail) =>
                Button(choice, label, WhyRefused(p, m, choice) ?? detail, ButtonColor.Yellow);

            void Price(Choice choice)
            {
                if (choice == Choice.Terms && !CanChoose(p, m, Choice.Price))
                    Button(choice, T("Other terms"), T("See the other choices."), ButtonColor.Green);
                else Button(choice, T("Agree a price"),
                    cost + T($"${price:N0}. The first bid at that price for {p.Nick} by {until:d MMMM yyyy} is accepted."), ButtonColor.Green);
            }

            void Rotate(ButtonColor color) => Button(Choice.Rotate, T("Rotation"),
                T($"${wage:N0} now. Then {PlusNumbers.RotationMaps}% of the maps."), color);

            void Button(Choice choice, string label, string detail, ButtonColor color, string mate = "") => AnswerRow(panel, label, detail, color, CanChoose(p, m, choice), () =>
            {
                if (p.Salary == wage) Choose(p, key, choice, mate, price);
                else EmailCards.Refresh();
            });
        }
    }

    /// <summary>An answer on a letter's card: the button, and beside it what it leads to.</summary>
    internal static void AnswerRow(Panel panel, string label, string detail, ButtonColor color, bool enabled, Action click) => panel.Box(58f, box =>
    {
        var button = NativeUi.Button(box, label, click, color).Place(4f, 5f, 260f, 44f);
        button.Enabled = enabled;
        var caption = button.Rect.GetComponentInChildren<TMPro.TMP_Text>(true);
        (caption.fontSizeMax, caption.fontSizeMin, caption.enableAutoSizing) = (caption.fontSize, 12f, true);
        var words = NativeUi.Text(box, detail, 16f).Place(279f, 0f, box.rect.width - 285f, 54f).Rect.GetComponent<TMPro.TMP_Text>();
        words.alignment = TMPro.TextAlignmentOptions.Left;
        (words.fontSizeMax, words.fontSizeMin, words.enableAutoSizing) = (16f, 12f, true);
    });
}
