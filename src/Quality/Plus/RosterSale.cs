using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>Selling the academy roster. Off unless Quality Plus is on for this career and the switch is on.</summary>
internal static partial class RosterSale
{
    internal static readonly string Name = Mark("Selling the academy roster");
    internal static readonly string Help = Mark("Clubs can offer to buy your academy roster, and you can offer it yourself on the academy's page. At least three players have to agree. One sale in 12 months, and you can't buy those players for 12 months.");
    internal static ConfigEntry<bool> Switch { get; private set; } = null!;
    internal static bool Chosen => Switch is { Value: true };
    internal static bool IsOn => QualityPlus.IsOnHere && Chosen;
    internal static bool HasOpen => Book.Open != null;
    internal static string Closed { get; private set; } = "";
    internal static RosterSales.Result? Last { get; private set; }
    private static int _holds;
    private static bool _switchWas, _plusWas, _looked;
    private static bool? _answerWas;
    internal static RosterSaleData.SaleFile Book => GameEvents.IsCareerOpen ? RosterSaleData.Current : new RosterSaleData.SaleFile();
    private static int Day => RosterSaleData.Day;

    internal static void Load(ConfigFile file)
    {
        Switch = file.Bind("Quality Plus", "SellingTheAcademy", false, Help);
        Switch.SettingChanged += (_, _) => { Sync(); EmailCards.Refresh(); };
        GameEvents.CareerOpened += () => { Closed = ""; Last = null; _looked = false; RosterSaleData.Opened(); Sync(); };
        DayAdvance.After(Plugin.Id + ".roster", Morning);
        Negotiations.Refuses += offer => offer.TypeContract != TypeContract.LOAN && IsHeld(offer.UserId);
        Negotiations.ScoutAdds += (player, type) => type != TypeContract.LOAN && IsHeld(player.Id) ? NotBack(player) : null;
        RosterBuyouts.WhyNot += (_, players) => players.FirstOrDefault(p => p != null && IsHeld(p.Id)) is { } player ? NotBack(player) : null;
        RosterBuyouts.Confirming += offer => offer.PlayerIds.Snapshot().Where(IsHeld).Select(id => DataPlayers.Get(id)).FirstOrDefault(p => p != null) is { } player ? NotBack(player) : null;
        Offers.ClosedToBids += IsLeaving;
        RosterSaleMail.Attach();
        RosterSalePage.Attach();
        AttachOffer();
    }

    /// <summary>Sold with the roster less than 12 months ago. Can be asked on the day thread, so it only reads.</summary>
    private static bool IsHeld(string? id) => IsHeldOn(id, Day);

    private static bool IsHeldOn(string? id, int day) => IsOn && GameEvents.IsCareerOpen && !RosterSaleData.LeftAlone && !Cheats.AreOffersAccepted
        && Book.BuyBack.Exists(hold => hold.Id == id && day < hold.Until);

    /// <summary>Goes with a sale you said yes to, so no other club can bid, not even a release clause. Only reads, like <see cref="IsHeld"/>.</summary>
    private static bool IsLeaving(DataPlayer player) => IsOn && GameEvents.IsCareerOpen && !RosterSaleData.LeftAlone
        && Book.Open is { Accepted: true } letter && letter.Players.Exists(seat => seat.Goes && seat.Id == player.Id);

    private static string NotBack(DataPlayer player) => T($"You sold {player.Nick} with your academy roster less than 12 months ago.");

    /// <summary>Why the player can't be bought back on that day, or null. For an option to buy after a loan.</summary>
    internal static string? NotBackBy(DataPlayer player, DateTime day) => IsHeldOn(player.Id, DayOf(day)) ? NotBack(player) : null;

    private static int DayOf(DateTime day) => (int)(day.Ticks / TimeSpan.TicksPerDay);

    internal static void Sync()
    {
        RosterSaleData.AllowSave(IsOn);
        if (!IsOn || !GameEvents.IsCareerOpen || RosterSaleData.LeftAlone) return;
        try { LeaveClub(); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not end the roster sale of the club before. {e}"); }
        if (_looked) return;
        _looked = true;
        try { Recover(DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not look for earlier roster sales. {e}"); }
    }

    /// <summary>
    /// A letter, an agreed sale and an offer of your own belong to the club they were for, and end when you leave it. After a move with the switch
    /// off this runs once it is on again.
    /// </summary>
    private static void LeaveClub()
    {
        var file = Book;
        if (file.Club == "" || file.Club == GlobalValues.TeamId) return;
        file.Club = GlobalValues.TeamId;
        file.Again = file.ReplyFrom = file.RepliedOn = 0;
        file.BuyBack.RemoveAll(hold => DataTeam.IsOwnedByUser(DataPlayers.Get(hold.Id)?.TeamId ?? "")); // You came to their new club, so they can sign again.
        if (file.Open != null) End(T("You left the club."));
    }

    internal static void Morning()
    {
        if (!IsOn || !GameEvents.IsCareerOpen || RosterSaleData.LeftAlone) return;
        try { Run(); }
        catch (Exception e) { Plugin.Logger.LogError($"Roster sale stopped for today. {e}"); }
    }

    internal static bool Force(bool academy) => Send(academy, loose: true);

    internal static bool Answer(bool yes) => Book.Open is { } letter && Answer(letter.Key, yes);

    internal static bool Answer(string key, bool yes)
    {
        if (!IsOn || RosterSaleData.LeftAlone) return false;
        var file = Book;
        var letter = file.Open;
        if (letter == null || letter.Key != key || letter.Answered || Day > letter.Deadline) return false;
        letter.Answered = true;
        letter.Accepted = yes;
        letter.AnsweredOn = Day;
        Closed = "";
        if (yes) letter.Leave = Day + 1;
        else file.Open = null;
        Redraw();
        return true;
    }

    private static void Redraw()
    {
        EmailCards.Refresh();
        RosterSalePage.Refresh();
    }

    /// <summary>What the buyer offers without the players who are kept, and what can be asked for.</summary>
    internal sealed record Terms(int Offer, int Top, int Market, int Budget, int Count, bool Captain, bool Best)
    {
        internal int Chance(int price) => RosterSaleRules.Chance(price / (float)Math.Max(1, Market), Offer / (float)Math.Max(1, Market), Captain, Best);
    }

    internal static Terms TermsOf(RosterSaleData.Letter letter, ICollection<string> kept)
    {
        var seats = letter.Players.Where(seat => seat.Yes && DataPlayers.Get(seat.Id) != null).ToList();
        var willing = seats.Select(seat => DataPlayers.Get(seat.Id)).ToList();
        var going = willing.Where(p => !kept.Contains(p.Id)).ToList();
        var stay = willing.Where(p => kept.Contains(p.Id)).ToList();
        var budget = DataTeams.Get(letter.Buyer)?._transferBudget ?? 0;
        var (offer, market) = (letter.Price, letter.Market > 0 ? letter.Market : Group(willing));
        if (stay.Count > 0 && !letter.Asked)
        {
            var left = seats.Where(seat => !kept.Contains(seat.Id)).ToList();
            (offer, market) = (Part(offer, left, seats), Part(market, left, seats));
        }
        var best = willing.Count == 0 ? 0f : willing.Max(p => p.Rating);
        return new Terms(offer, RosterSaleRules.Highest(market, offer, budget), market, budget, going.Count,
            !stay.Exists(p => p.IsIGL), going.Exists(p => p.Rating >= best));
    }

    /// <summary>What they first offered for those who go, once a price was asked.</summary>
    internal static int FirstOffer(RosterSaleData.Letter letter)
    {
        if (!letter.Players.Exists(seat => seat.Kept)) return letter.Offered;
        var willing = letter.Players.Where(seat => seat.Yes && DataPlayers.Get(seat.Id) != null).ToList();
        return Math.Min(letter.Price, Part(letter.Offered, willing.Where(seat => !seat.Kept).ToList(), willing));
    }

    /// <summary>The part of a sum for some of the players, by what each was worth when the letter was sent. Waiting for a value to change doesn't help.</summary>
    private static int Part(int sum, List<RosterSaleData.Seat> some, List<RosterSaleData.Seat> all)
    {
        var known = all.Exists(seat => seat.Value > 0);
        return RosterSaleRules.Share(sum, Worth(some), Worth(all));

        int Worth(List<RosterSaleData.Seat> seats) => known ? (int)Math.Min(int.MaxValue, seats.Sum(seat => (long)Math.Max(0, seat.Value)))
            : Group(seats.Select(seat => DataPlayers.Get(seat.Id)).ToList());
    }

    /// <summary>Sends a price for those who go. Only once for a letter. The offer as it is counts as a yes.</summary>
    /// <param name="roll">0 to 99, or null for chance.</param>
    internal static bool Ask(string key, int price, ICollection<string> kept, int? roll = null)
    {
        if (!IsOn || RosterSaleData.LeftAlone) return false;
        var letter = Book.Open;
        if (letter == null || letter.Key != key || letter.Answered || letter.Asked || Day > letter.Deadline) return false;
        if (kept.Any(id => !letter.Players.Exists(seat => seat.Id == id && seat.Yes))) return false;
        var terms = TermsOf(letter, kept);
        if (!RosterSaleRules.Enough(terms.Count) || price <= 0 || price < terms.Offer || price > terms.Top || price > terms.Budget) return false;
        var raised = price > terms.Offer;
        if (!raised && kept.Count == 0) return Answer(key, true);

        var reply = RosterSaleRules.Reply(terms.Chance(price), roll ?? Random.Shared.Next(100), raised);
        if (reply == SaleReply.Leaves)
        {
            End(raised ? T("They did not want to pay that much.") : T("They did not want the others without the players you keep."));
            return true;
        }
        letter.Offered = letter.Price;
        letter.Price = reply == SaleReply.Accepts ? price : RosterSaleRules.Halfway(terms.Offer, price);
        letter.Asked = true;
        letter.AskedOn = Day;
        foreach (var seat in letter.Players) seat.Kept = kept.Contains(seat.Id);
        if (reply == SaleReply.Accepts) return Answer(key, true);
        Redraw();
        return true;
    }

    /// <summary>The morning of the move, for a test. A date alone never accepts the letter.</summary>
    internal static void DueToday()
    {
        if (Book.Open is { Accepted: true } letter) letter.Leave = Day;
    }

    internal static string StateText()
    {
        var file = Book;
        var open = file.Open == null ? "none"
            : $"{file.Open.Key} {file.Open.Buyer} {(file.Open.Academy ? "academy" : "main")} sent {file.Open.Sent} deadline {file.Open.Deadline} leave {file.Open.Leave} answered {file.Open.Answered} accepted {file.Open.Accepted} price {file.Open.Price}";
        var sales = file.Done.Count == 0 ? "none" : "";
        foreach (var sale in file.Done)
            sales += $"{sale.Id} day {sale.Day} buyer {sale.Buyer} {(sale.Academy ? "academy" : "main")} price {sale.Price} money {sale.Money} points {sale.Points} players {sale.Ids.Count}; ";
        var back = "";
        foreach (var hold in file.BuyBack) back += $"{hold.Id} {hold.From}-{hold.Until} ";
        return $"open {open}; last letter {file.LastLetter}; last sale {file.LastSale}; roll {file.RollWeek} {(file.Rolled ? file.RollHit ? "hit" : "miss" : "none")}; again {file.Again} reply from {file.ReplyFrom} replied {file.RepliedOn}; sales {sales}; buy-back {back}";
    }

    /// <summary>Tests and commands. Plain text in, plain text out, so the test project never references Quality.</summary>
    internal static string Try(string command)
    {
        if (command.StartsWith("file\n", StringComparison.Ordinal)) return FileReport(command[5..]);
        if (command.StartsWith("letter\n", StringComparison.Ordinal))
        {
            var read = RosterSaleData.FromText(command[7..], 1000, 7).File?.Open;
            return read == null ? "none" : $"{read.Deadline} {Yes(read.Answered)} {Yes(read.Accepted)} {read.Leave}";
        }
        if (command.StartsWith("deal\n", StringComparison.Ordinal))
        {
            var read = RosterSaleData.FromText(command[5..], 1000, 7).File?.Open;
            return read == null ? "none" : $"{read.Price} {Yes(read.Asked)} {read.Players.Count(seat => seat.Kept)}";
        }
        if (command.StartsWith("onoffer\n", StringComparison.Ordinal))
        {
            var read = RosterSaleData.FromText(command[8..], 1000, 7).File;
            return read == null ? "none" : $"{read.Again} {read.ReplyFrom} {read.RepliedOn} {Yes(IsOnOffer(read))}";
        }
        if (command.StartsWith("import\n",StringComparison.Ordinal)) return RosterSaleData.Import(command[7..]) ? "yes" : "no";
        var space = command.IndexOf(' ');
        var verb = space < 0 ? command : command[..space];
        var rest = space < 0 ? "" : command[(space + 1)..];
        switch (verb)
        {
            case "offer":
                var offered = rest.Split(' ');
                return RosterSaleRules.Offer(int.Parse(offered[0]), Float(offered[1])).ToString();
            case "limit":
                var limited = rest.Split(' ');
                return RosterSaleRules.Limit(int.Parse(limited[0]), int.Parse(limited[1])).ToString();
            case "factor": return Yes(RosterSaleRules.FactorOk(Float(rest)));
            case "chance":
                var chance = rest.Split(' ');
                return RosterSaleRules.Chance(Float(chance[0]), Float(chance[1]), chance[2] == "yes", chance[3] == "yes").ToString();
            case "words": return RosterSaleRules.ChanceWords(int.Parse(rest));
            case "cansell":
                var sell = rest.Split(' ');
                int? days = sell[0] == "null" ? null : int.Parse(sell[0]);
                return Yes(RosterSaleRules.CanSell(days, sell[1] == "yes", sell[2] == "yes", int.Parse(sell[3]), sell[4] == "yes"));
            case "arrived": // The day of the contract, then each move as day,from,to with the newest first.
                var steps = rest.Split(' ');
                return RosterSaleRules.Arrived(int.Parse(steps[0]), steps.Skip(1).Select(step => step.Split(',')).Select(step => (int.Parse(step[0]), step[1], step[2])),
                    new[] { "club", "academy" }).ToString()!;
            case "enough": return Yes(RosterSaleRules.Enough(int.Parse(rest)));
            case "yesmain":
                var main = rest.Split(' ');
                return Yes(RosterSaleRules.YesMain(main[0] == "yes", main[1] == "yes"));
            case "yesacademy":
                var academy = rest.Split(' ');
                return Yes(RosterSaleRules.YesAcademy(int.Parse(academy[0]), int.Parse(academy[1])));
            case "mainfits":
                var fit = rest.Split(' ');
                return Yes(RosterSaleRules.MainFits(int.Parse(fit[0]), Float(fit[1]), Float(fit[2]), Float(fit[3]), Float(fit[4])));
            case "weaker":
                var weaker = rest.Split(' ');
                return Yes(RosterSaleRules.Weaker(Float(weaker[0]), Float(weaker[1])));
            case "academyfits":
                var row = rest.Split(' ');
                return Yes(RosterSaleRules.AcademyFits(int.Parse(row[0]), int.Parse(row[1]), Float(row[2]), Float(row[3])));
            case "placeafter":
                var places = rest.Split(' ');
                return RosterSaleRules.PlaceAfter(int.Parse(places[0]), int.Parse(places[1])).ToString();
            case "span":
                return rest switch
                {
                    "answer" => RosterSaleRules.AnswerDays.ToString(),
                    "letter" => RosterSaleRules.LetterMonths.ToString(),
                    "sale" => RosterSaleRules.SaleMonths.ToString(),
                    "again" => RosterSaleRules.AgainDays.ToString(),
                    "week" => RosterSaleRules.WeekChance.ToString(),
                    _ => "unknown",
                };
            case "hold":
                if (_holds++ == 0)
                {
                    _switchWas = Switch.Value;
                    _plusWas = QualityPlus.MainOn;
                    _answerWas = PlusCareer.Answer;
                }
                if (PlusCareer.Answer != true) PlusCareer.Give(true);
                if (!QualityPlus.MainOn) QualityPlus.MainOn = true;
                if (!Switch.Value) Switch.Value = true;
                Sync();
                return "held";
            case "release":
                if (_holds == 0 || --_holds > 0) return "held";
                if (PlusCareer.Answer != _answerWas) PlusCareer.Restore(_answerWas);
                if (QualityPlus.MainOn != _plusWas) QualityPlus.MainOn = _plusWas;
                if (Switch.Value != _switchWas) Switch.Value = _switchWas;
                Sync();
                return "released";
            case "reset": RosterSaleData.Reset(); return "ok";
            case "force": return Send(rest == "academy", loose: true) ? "yes" : "no";
            case "answer": return Answer(rest == "yes") ? "yes" : "no";
            case "state": return StateText();
            case "morning": Morning(); return "ok";
            case "due": DueToday(); return "ok";
            case "sync": Sync(); return Yes(RosterSaleData.Saving);
            case "day": return Day.ToString();
            case "leave":
                if (Book.Open == null) return "no";
                Book.Open.Leave = int.Parse(rest);
                return "yes";
            case "yesids":
                if (Book.Open == null) return "";
                var ids = new List<string>();
                foreach (var seat in Book.Open.Players)
                    if (seat.Goes) ids.Add(seat.Id);
                return string.Join(",", ids);
            case "putup": return Yes(OfferRoster(rest == "loose"));
            case "replyin": Book.ReplyFrom = Book.Again + int.Parse(rest); return "ok";
            case "whynot": return WhyNoOffer(rest == "loose") ?? "";
            case "onoffer": return Yes(IsOnOffer(Book));
            case "mustwait": return Yes(MustWait(Book));
            case "age": Age(int.Parse(rest)); return "ok";
            case "page": return Yes(RosterSalePage.Open());
            case "keep": return Yes(RosterSalePage.Keep(int.Parse(rest)));
            case "ask": return Yes(RosterSalePage.Ask(rest));
            case "terms": return RosterSalePage.TermsText();
            case "asked": return Book.Open == null ? "none" : Yes(Book.Open.Asked);
            case "reply":
                var reply = rest.Split(' ');
                return RosterSaleRules.Reply(int.Parse(reply[0]), int.Parse(reply[1]), reply[2] == "yes").ToString();
            case "halfway":
                var half = rest.Split(' ');
                return RosterSaleRules.Halfway(int.Parse(half[0]), int.Parse(half[1])).ToString();
            case "highest":
                var high = rest.Split(' ');
                return RosterSaleRules.Highest(int.Parse(high[0]), int.Parse(high[1]), int.Parse(high[2])).ToString();
            case "share":
                var share = rest.Split(' ');
                return RosterSaleRules.Share(int.Parse(share[0]), int.Parse(share[1]), int.Parse(share[2])).ToString();
            case "split":
                var split = rest.Split(' ').Select(int.Parse).ToArray();
                return string.Join(" ", RosterSaleRules.Split(split[0], split[1..]));
            case "result":
                return Last == null ? "none" : Last.MoneyOk && Last.PointsOk && Last.SquadsMatch ? "ok" : "bad";
            case "fees":
                return Last == null ? "none" : $"{Last.BuyerBefore} {Last.BuyerAfter} {Last.AcademyBefore} {Last.AcademyAfter}";
            case "closed": return Closed;
            case "saving": return Yes(RosterSaleData.Saving);
            case "export": return RosterSaleData.Export();
            case "open": return Yes(HasOpen);
            case "first": return Book.Open == null ? "none" : FirstOffer(Book.Open).ToString();
            case "accepted": return Book.Open == null ? "none" : Yes(Book.Open.Accepted);
            case "answered": return Book.Open == null ? "none" : Yes(Book.Open.Answered);
            case "buyer": return Book.Open?.Buyer ?? "";
            case "key": return Book.Open?.Key ?? "";
            case "price": return Book.Open == null ? "" : Book.Open.Price.ToString();
            case "count":
                var count = 0;
                foreach (var sale in Book.Done)
                    if (sale.Id == rest) count++;
                return count.ToString();
            case "held": return Yes(IsHeld(rest));
            case "backs": return Book.BuyBack.Count.ToString();
            case "mail":
                var mail = LetterMail();
                return mail == null ? "" : mail.Date.Ticks + "\n" + mail.Subject;
            case "side":
                return Book.Open == null ? "none" : $"{Book.Open.Buyer} {(Book.Open.Academy ? "academy" : "main")} {Book.Open.Price}";
            case "proof":
                if (Book.Done.Count == 0) return "none";
                var done = Book.Done[Book.Done.Count - 1];
                return $"{done.Buyer} {(done.Academy ? "academy" : "main")} {done.Price} {Yes(done.Money)} {Yes(done.Points)} {string.Join(",", done.Ids)}";
            default: return "unknown";
        }
    }

    private static string FileReport(string body)
    {
        var first = body.IndexOf('\n');
        var second = first < 0 ? -1 : body.IndexOf('\n', first + 1);
        if (second < 0) return "bad " + RosterSaleData.Damaged;
        var record = RosterSaleData.FromText(body[(second + 1)..], int.Parse(body[..first]), int.Parse(body[(first + 1)..second]));
        if (record.Bad) return "bad " + record.Code;
        var file = record.File ?? new RosterSaleData.SaleFile();
        var open = file.Open;
        var done = file.Done.Count == 0 ? "none" : $"{file.Done[0].Id},{Yes(file.Done[0].Money)},{Yes(file.Done[0].Points)},{file.Done[0].Ids.Count}";
        var back = file.BuyBack.Count == 0 ? "none" : $"{file.BuyBack[0].Id},{file.BuyBack[0].From},{file.BuyBack[0].Until}";
        var factor = open == null ? "none" : open.Factor.ToString(CultureInfo.InvariantCulture);
        var players = open == null ? -1 : open.Players.Count;
        var key = open == null ? "none" : open.Key;
        return $"ok;key={key};factor={factor};players={players};done={file.Done.Count};first={done};letter={file.LastLetter};sale={file.LastSale};again={file.Again};roll={file.RollWeek};back={file.BuyBack.Count};firstback={back}";
    }

    private static float Float(string text) => float.Parse(text, CultureInfo.InvariantCulture);
    private static string Yes(bool value) => value ? "yes" : "no";

    internal static DataEmail? LetterMail()
    {
        var letter = Book.Open;
        if (letter == null) return null;
        foreach (var mail in DataEmails.Emails.Snapshot())
            if (mail != null && mail.Date.Ticks == letter.Mail && mail.Subject == letter.Subject) return mail;
        return null;
    }

    private static void Run()
    {
        var file = Book;
        if (file.Open is { } letter)
        {
            if (!letter.Answered && Day > letter.Deadline) End(T("You did not answer in time."));
            else if (letter.Accepted && letter.Leave > 0 && Day >= letter.Leave) Move(letter);
        }
        if (file.Open != null) return;
        if (IsOnOffer(file))
        {
            AnswerOffer(file);
            return;
        }
        if (Waiting(file)) return;
        var week = Day / 7;
        var rolled = file.Rolled && file.RollWeek == week;
        if (rolled && !file.RollHit) return;
        var bid = Find(null, loose: false);
        if (bid == null) return;
        if (!rolled)
        {
            file.Rolled = true;
            file.RollWeek = week;
            file.RollHit = Random.Shared.Next(RosterSaleRules.WeekChance) == 0;
            if (!file.RollHit) return;
        }
        Write(bid, loose: false);
    }

    private static bool Send(bool academy, bool loose)
    {
        if (!IsOn || RosterSaleData.LeftAlone) return false;
        var file = Book;
        if (file.Open != null) return false;
        var bid = Find(academy, loose);
        if (bid == null) return false;
        Write(bid, loose);
        return true;
    }

    private static void Move(RosterSaleData.Letter letter)
    {
        var file = Book;
        foreach (var sale in file.Done)
            if (sale.Id == letter.Key) { file.Open = null; return; }
        if (Recover(letter.Players.Select(seat => DataPlayers.Get(seat.Id))))
        {
            EmailCards.Refresh();
            return;
        }
        var academy = GlobalValues.DataTeam?.GetAcademyTeam();
        var buyer = DataTeams.Get(letter.Buyer);
        var receiving = letter.Academy ? buyer?.GetAcademyTeam() : buyer;
        var going = letter.Players.Where(seat => seat.Goes).Select(seat => DataPlayers.Get(seat.Id)).ToList();
        var why = WhyNot(letter, buyer, receiving, going);
        var gone = academy == null || receiving == null || going.Exists(player => player?.TeamId != academy.Id);
        if (!gone && (Live(academy) || Live(receiving)))
        {
            // A freeze or a lack of money can pass until the tournament is over. The academy leaves others only once it is sold.
            letter.Leave = Day + 1;
            return;
        }
        if (why != null) { End(why); return; }
        var result = RosterSales.Sell(academy!, buyer!, letter.Academy, going, letter.Price, points: true);
        Last = result;
        if (!result.Moved)
        {
            Plugin.Logger.LogWarning($"Roster sale: {result.Problem}.");
            End(T("The sale could not go ahead."));
            return;
        }
        Note(new() { Id = letter.Key, Day = Day, Ids = result.Sold, Money = result.MoneyOk, Points = result.PointsOk, Buyer = letter.Buyer, Academy = letter.Academy, Price = result.Price });
        file.Open = null;
        DropUnstarted(academy!);
        var left = Left(0);
        var sold = going.Where(player => result.Sold.Contains(player.Id)).ToList();
        Emails.Send(T("Your academy roster was sold"), T($"{Links(sold)} joined {Emails.Link(receiving!)} for {Deal.Money(result.Price)}.") + " "
            + (left == 0 ? T("The academy has no players now and needs five to play.")
                : T(left, "The academy has one player now and needs five to play.", $"The academy has {left} players now and needs five to play.")));
        EmailCards.Refresh();
    }

    /// <summary>Why the sale can't go ahead today, tournaments aside, or null.</summary>
    private static string? WhyNot(RosterSaleData.Letter letter, DataTeam? buyer, DataTeam? receiving, List<DataPlayer> going)
    {
        if (buyer == null || receiving == null || !Fits(buyer, letter.Academy, out _)) return T("The buyer no longer fits.");
        if (Frozen(buyer) || Frozen(receiving)) return T("The buyer is not signing anyone at the moment.");
        if (buyer._transferBudget < letter.Price) return T("The buyer does not have the money.");
        if (going.Exists(player => player == null || !Eligible(player, letter.Academy, letter.Loose) || !Agrees(player, buyer, letter.Academy))) return T("A player no longer agrees.");
        return RosterSaleRules.Enough(going.Count) ? null : T("Fewer than three players still agree.");
    }

    private static void Note(RosterSaleData.Done sale)
    {
        var file = Book;
        file.Done.Add(sale);
        file.LastSale = Math.Max(file.LastSale, sale.Day);
        var until = RosterSaleData.AddMonths(sale.Day, RosterSaleRules.SaleMonths);
        file.BuyBack.RemoveAll(hold => hold.Until <= Day || hold.From <= sale.Day && sale.Ids.Contains(hold.Id));
        foreach (var id in sale.Ids) file.BuyBack.Add(new RosterSaleData.Hold { Id = id, From = sale.Day, Until = until });
        RosterSaleData.SaleDone();
    }

    /// <summary>
    /// Writes down the sales of the last 12 months that are in these players' contracts but not in the file, because the career was saved after the
    /// sale and the file wasn't. The contracts have the day, the buyer and the price, wherever the players are now.
    /// </summary>
    /// <returns>True if one of them was the sale of the open letter, which is closed.</returns>
    private static bool Recover(IEnumerable<DataPlayer> players)
    {
        if (GlobalValues.DataTeam?.GetAcademyTeam() is not { } home) return false;
        var file = Book;
        var found = new List<RosterSaleData.Done>();
        foreach (var player in players)
        {
            if (player?.Contract?.History is not { Count: > 0 } history) continue;
            foreach (var offer in history.Snapshot())
            {
                if (!RosterSales.IsSale(offer, home.Id)) continue;
                var day = DayOf(new DateTime(offer.TransferDate.Ticks));
                if (day > Day || Day >= RosterSaleData.AddMonths(day, RosterSaleRules.SaleMonths)) continue;
                var sale = found.Find(s => s.Day == day && s.Buyer == offer.TeamInput && s.Academy == offer.ToAcademy);
                if (sale == null) found.Add(sale = new() { Id = $"{day}:{offer.TeamInput}:{(offer.ToAcademy ? "a" : "m")}", Day = day, Buyer = offer.TeamInput, Academy = offer.ToAcademy });
                sale.Ids.Add(player.Id);
                sale.Price += offer.TransferPrice;
            }
        }
        var closed = false;
        foreach (var sale in found)
        {
            if (file.Done.Exists(d => d.Day == sale.Day && d.Buyer == sale.Buyer && d.Academy == sale.Academy)) continue;
            // Nobody signs before the fee is booked.
            (sale.Money, sale.Points) = (true, RosterSaleRules.Enough(sale.Ids.Count));
            if (file.Open is { } letter && letter.Buyer == sale.Buyer && letter.Academy == sale.Academy && letter.Sent <= sale.Day)
            {
                sale.Id = letter.Key;
                file.Open = null;
                closed = true;
            }
            Note(sale);
            Plugin.Logger.LogInfo($"Roster sale of {DateOf(sale.Day):d MMM yyyy} found in the contracts of {sale.Ids.Count} players.");
        }
        return closed;
    }

    private static void End(string why)
    {
        Book.Open = null;
        Closed = why;
        Emails.Send(T("The academy offer has ended"), T($"{why} Nobody has moved and nothing is paid."));
        Redraw();
    }

    private static void Write(Bid bid, bool loose)
    {
        var file = Book;
        var letter = new RosterSaleData.Letter
        {
            Key = $"{Day}:{bid.Club.Id}:{(bid.Academy ? "a" : "m")}",
            Buyer = bid.Club.Id,
            Academy = bid.Academy,
            Sent = Day,
            Deadline = Day + RosterSaleRules.AnswerDays,
            Factor = bid.Factor,
            Price = bid.Price,
            Market = Group(bid.Going),
            Loose = loose,
        };
        foreach (var player in bid.Going) letter.Players.Add(new RosterSaleData.Seat { Id = player.Id, Value = Value(player), Yes = true });
        foreach (var player in bid.Staying) letter.Players.Add(new RosterSaleData.Seat { Id = player.Id, Value = Value(player), Yes = false });
        var deadline = new DateTime((letter.Deadline * 1L) * TimeSpan.TicksPerDay);
        var subject = T($"Academy offer from {bid.Club.Name}");
        var body = Body(bid, deadline);
        var mail = EmailCards.Send(Plugin.Id, RosterSaleMail.Card, letter.Key, subject, body, EmailAuthorFactory.Create(bid.Club));
        letter.Mail = mail.Date.Ticks;
        letter.Subject = mail.Subject;
        file.Open = letter;
        file.Club = GlobalValues.TeamId;
        file.LastLetter = Day;
        if (IsOnOffer(file)) file.RepliedOn = Day;
        EmailCards.QueueRefresh();
    }

    /// <summary>The card shows the first three lines. The price is a line of its own for the plain letter, once the card is gone.</summary>
    private static string Body(Bid bid, DateTime deadline)
    {
        var want = Names(bid.Going.Concat(bid.Staying).ToList(), p => p.Nick);
        var stay = Names(bid.Staying, p => p.Nick);
        var first = bid.Academy ? T("Your academy is better than ours.") : T("Your academy is better than our main team.");
        var plan = bid.Academy ? T($"We want {want} together, and they would start for our academy from the first day.")
            : T($"We want {want} together, and they would start for us from the first day.");
        var go = bid.Going.Count switch
        {
            3 => T("Three of them want to go."),
            4 => T("Four of them want to go."),
            _ => T($"{bid.Going.Count} of them want to go."),
        };
        var line = stay == "" ? T("All of them want to go.") : go + " " + T($"{stay} would rather stay with you.");
        return first + "\n" + plan + "\n" + line + " " + T($"We need your answer by {deadline:d MMMM}.") + "\n"
            + T($"We offer {Deal.Money(bid.Price)} for your academy's budget.");
    }

    private static Bid? Find(bool? academy, bool loose)
    {
        Bid? best = null;
        var mine = GlobalValues.DataTeam;
        var ours = mine?.GetAcademyTeam();
        if (mine == null || ours == null) return null;
        foreach (var club in DataTeams.List.Cast<Il2CppSystem.Collections.Generic.List<DataTeam>>().Snapshot())
        {
            if (club == null || club.IsAcademy || club.IsDisbanded || club.Id == mine.Id) continue;
            foreach (var kind in new[] { false, true })
            {
                if (academy is { } only && only != kind) continue;
                if (!Fits(club, kind, out var receiving)) continue;
                if (Live(receiving) || Frozen(club) || Frozen(receiving)) continue;
                var going = new List<DataPlayer>();
                var staying = new List<DataPlayer>();
                foreach (var player in Roster(ours))
                {
                    if (!Eligible(player, kind, loose)) continue;
                    if (Agrees(player, club, kind)) going.Add(player);
                    else staying.Add(player);
                }
                if (going.Count < RosterSaleRules.Least) continue;
                var factor = (float)(RosterSaleRules.FactorLow + Random.Shared.NextDouble() * (RosterSaleRules.FactorHigh - RosterSaleRules.FactorLow));
                var price = RosterSaleRules.Limit(RosterSaleRules.Offer(Group(going), factor), club._transferBudget);
                if (price <= 0 || club._transferBudget < price) continue;
                var place = AnalystEventEngine.WorldPlace(club);
                if (best != null && (place > best.Place || place == best.Place && string.Compare(club.Name, best.Club.Name, StringComparison.Ordinal) >= 0)) continue;
                best = new Bid { Club = club, Academy = kind, Going = going, Staying = staying, Factor = factor, Price = price, Place = place };
            }
        }
        return best;
    }

    private static bool Fits(DataTeam club, bool academy, out DataTeam? receiving)
    {
        receiving = academy ? club.GetAcademyTeam() : club;
        var ours = GlobalValues.DataTeam?.GetAcademyTeam();
        if (receiving == null || ours == null) return false;
        if (FiveCount(receiving) < 5 || FiveCount(ours) < 5) return false;
        var five = Average(receiving);
        var own = Average(ours);
        if (!academy) return RosterSaleRules.MainFits(AnalystEventEngine.WorldPlace(club), club.ERS, ours.ERS, five, own);
        return RosterSaleRules.AcademyFits(AnalystEventEngine.WorldPlace(club), AnalystEventEngine.WorldPlace(GlobalValues.DataTeam), five, own);
    }

    private static bool Eligible(DataPlayer player, bool academy, bool loose)
    {
        var ours = GlobalValues.DataTeam?.GetAcademyTeam();
        if (ours == null || player.TeamId != ours.Id || player.Contract == null) return false;
        if (ContractEngine.IsOnLoan(player) || DataOffers.HasActiveNegotiations(player) || DataOffers.HasAgreedPendingDeal(player) || player.Id != null && DataOffers.HasLiveRowFor(player.Id))
            return false;
        if (PlusClauses.BidFor(player) != null) return false; // Held outside the game's talks for seven days, and it can't be declined.
        var days = loose ? (int?)null : DaysAt(player);
        return RosterSaleRules.CanSell(days, false, false, player.Age, academy);
    }

    private static bool Agrees(DataPlayer player, DataTeam club, bool academy)
    {
        if (academy) return RosterSaleRules.YesAcademy(AnalystEventEngine.WorldPlace(club), AnalystEventEngine.WorldPlace(GlobalValues.DataTeam));
        return RosterSaleRules.YesMain(Promised(player), FitsFive(player));
    }

    /// <summary>Why someone wants to go or to stay, for the page.</summary>
    internal static string Reason(DataPlayer player, bool yes, bool academy) =>
        yes ? academy ? T("A much better club") : T("A place in a main team")
        : !academy && Promised(player) ? T("You promised them a place")
        : !academy && FitsFive(player) ? T("Hopes for your main team") : T("Happy where they are");

    /// <summary>How many the academy has left after the sale.</summary>
    internal static int Left(int going) => GlobalValues.DataTeam?.GetAcademyTeam() is { } academy ? Math.Max(0, Roster(academy).Count - going) : 0;

    private static bool Promised(DataPlayer player)
    {
        if (!PlusPlaces.IsOn || !PlusContracts.IsActive) return false;
        var terms = PlusContracts.For(player);
        return terms != null && terms.Promise.Place == PlusPlace.Starter;
    }

    private static bool FitsFive(DataPlayer player)
    {
        var main = GlobalValues.DataTeam;
        if (main?.MainSquad == null) return false;
        var ratings = new List<float>();
        foreach (var id in main.MainSquad.Snapshot())
        {
            var other = string.IsNullOrEmpty(id) ? null : DataPlayers.Get(id);
            if (other != null) ratings.Add(other.Rating);
        }
        if (ratings.Count < 5) return true;
        ratings.Sort();
        return player.Rating >= ratings[0];
    }

    private static int? DaysAt(DataPlayer player)
    {
        var club = GlobalValues.TeamId;
        var ours = new[] { club, GlobalValues.DataTeam?.GetAcademyTeam()?.Id ?? club };
        int? signed = null;
        if (player.Contract != null && new DateTime(player.Contract.StartDate.Ticks) is { Year: > 1 } start) signed = DayOf(start);
        var moves = Quality.Roster.Steps(player, Today(), Notes.Kept.Value.Squads.Moves).Select(m => (DayOf(m.Day), m.From, m.To));
        return RosterSaleRules.Arrived(signed, moves, ours) is { } day && day <= Day ? Day - day : null;
    }

    private static void DropUnstarted(DataTeam academy)
    {
        if (Invitations.Scheduled == null) return;
        foreach (var tournament in Invitations.Scheduled)
        {
            if (tournament?.Participants == null || tournament.State != TournamentState.Registration) continue;
            if (tournament.DateStart.Ticks <= GlobalValues.CurrentDate.Ticks) continue;
            if (tournament.Participants.ContainsKey(academy.Id)) tournament.Participants.Remove(academy.Id);
        }
    }

    private static bool Live(DataTeam? team) => RosterSales.Playing(team) != null;

    private static bool Frozen(DataTeam? team)
    {
        if (team == null || ClubPlans.IsStopped(team)) return true; // Too late with a payment to you.
        var ticks = team.RosterFreezeUntil.Ticks;
        return ticks > 0 && new DateTime(ticks).Date > Today();
    }

    private static bool Waiting(RosterSaleData.SaleFile file) =>
        file.LastLetter > 0 && Day < RosterSaleData.AddMonths(file.LastLetter, RosterSaleRules.LetterMonths)
        || file.LastSale > 0 && Day < RosterSaleData.AddMonths(file.LastSale, RosterSaleRules.SaleMonths);

    private static List<DataPlayer> Roster(DataTeam academy)
    {
        var players = new List<DataPlayer>();
        var seen = new HashSet<string>();
        var list = academy.GetAllPlayers();
        if (list != null)
            foreach (var player in list.Snapshot()) Keep(player);
        if (academy.FullSquad != null)
            foreach (var id in academy.FullSquad.Snapshot())
                if (!string.IsNullOrEmpty(id)) Keep(DataPlayers.Get(id));
        return players;

        void Keep(DataPlayer? player)
        {
            if (player == null || string.IsNullOrEmpty(player.Id) || player.TeamId != academy.Id || !seen.Add(player.Id)) return;
            players.Add(player);
        }
    }

    private static int Group(List<DataPlayer> players)
    {
        var list = new Il2CppSystem.Collections.Generic.List<DataPlayer>();
        foreach (var player in players) list.Add(player);
        return RosterBuyout.CalculatePrice(list.Cast<Il2CppSystem.Collections.Generic.IEnumerable<DataPlayer>>(), 1f);
    }

    private static int Value(DataPlayer player)
    {
        var alone = new Il2CppSystem.Collections.Generic.List<DataPlayer>();
        alone.Add(player);
        return RosterBuyout.CalculatePrice(alone.Cast<Il2CppSystem.Collections.Generic.IEnumerable<DataPlayer>>(), 1f);
    }

    private static int FiveCount(DataTeam team)
    {
        if (team?.MainSquad == null) return 0;
        var count = 0;
        foreach (var id in team.MainSquad.Snapshot())
            if (!string.IsNullOrEmpty(id) && DataPlayers.Get(id) != null) count++;
        return count;
    }

    private static float Average(DataTeam team)
    {
        if (team.MainSquad == null || team.MainSquad.Count == 0) return 0;
        float sum = 0;
        var count = 0;
        foreach (var id in team.MainSquad.Snapshot())
        {
            var player = string.IsNullOrEmpty(id) ? null : DataPlayers.Get(id);
            if (player == null) continue;
            sum += player.Rating;
            count++;
        }
        return count == 0 ? 0 : sum / count;
    }

    private static string Names(List<DataPlayer> players, Func<DataPlayer, string> name)
    {
        var parts = new List<string>();
        foreach (var player in players) parts.Add(name(player));
        return parts.Count < 2 ? string.Join("", parts) : T($"{string.Join(", ", parts.SkipLast(1))} and {parts[^1]}");
    }

    private static string Links(List<DataPlayer> players) => Names(players, player => Emails.Link(player));

    private static DateTime Today() => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    private sealed class Bid
    {
        internal DataTeam Club = null!;
        internal bool Academy;
        internal List<DataPlayer> Going = new();
        internal List<DataPlayer> Staying = new();
        internal float Factor;
        internal int Price;
        internal int Place;
    }
}
