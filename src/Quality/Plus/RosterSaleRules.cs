using System;
using System.Collections.Generic;

namespace Quality;

/// <summary>What the buyer says to a new price or to fewer players.</summary>
internal enum SaleReply { Accepts, Halfway, Leaves }

/// <summary>The numbers of a roster sale. No clubs and no save.</summary>
internal static class RosterSaleRules
{
    internal const int Least = 3;
    internal const int DaysHere = 180;
    internal const int AnswerDays = 14;
    internal const int LetterMonths = 4;
    internal const int SaleMonths = 12;
    internal const int AgainDays = 60;
    internal const int ReplySoonest = 2;
    internal const int ReplyLatest = 7;
    internal const int WeekChance = 3;
    internal const int MainFrom = 60;
    internal const int PointsRoom = 100;
    internal const float Below = 0.95f;
    internal const int AcademyTop = 100;
    internal const int AcademyGap = 30;
    internal const int AcademyAge = 23;
    internal const float FactorLow = 0.85f;
    internal const float FactorHigh = 1.15f;
    internal const float AskTop = 1.30f;
    internal const int ChanceFull = 90;
    internal const int ChanceLow = 10;
    internal const int CaptainHit = 15;
    internal const int BestHit = 10;

    internal static int Offer(int market, float factor) => market <= 0 || factor <= 0 ? 0 : (int)Math.Round(market * (double)factor);

    internal static int Limit(int price, int budget) => price <= 0 || budget <= 0 ? 0 : Math.Min(price, budget);

    internal static bool FactorOk(float factor) => factor >= FactorLow && factor <= FactorHigh;

    internal static bool LongEnough(int? days) => days == null || days >= DaysHere;

    /// <summary>The first known day of the time at the club that still goes on. Null if there is none.</summary>
    /// <param name="signed">The day of the contract they have now.</param>
    /// <param name="moves">The newest first. A renewal goes from a team to the same one.</param>
    /// <param name="ours">The club and its academy.</param>
    internal static int? Arrived(int? signed, IEnumerable<(int Day, string From, string To)> moves, ICollection<string> ours)
    {
        var first = signed;
        foreach (var (day, from, to) in moves)
        {
            if (!ours.Contains(to)) break;
            if (first == null || day < first) first = day;
            if (!ours.Contains(from)) break;
        }
        return first;
    }

    internal static bool CanSell(int? days, bool loan, bool deal, int age, bool academy) =>
        LongEnough(days) && !loan && !deal && (!academy || age <= AcademyAge);

    internal static bool Enough(int yes) => yes >= Least;

    internal static bool Weaker(float buyer, float academy) => academy > 0 && buyer * 1000f <= academy * 950f + 0.5f;

    internal static bool MainFits(int place, float points, float academyPoints, float five, float academyFive) =>
        place >= MainFrom && Weaker(five, academyFive) && points <= academyPoints + PointsRoom;

    internal static bool AcademyFits(int place, int yourPlace, float five, float academyFive) =>
        place >= 1 && Weaker(five, academyFive) && (place < yourPlace || place <= AcademyTop);

    internal static bool YesMain(bool promised, bool inYourFive) => !promised && !inYourFive;

    internal static bool YesAcademy(int theirPlace, int yourPlace) => theirPlace >= 1 && theirPlace <= yourPlace - AcademyGap;

    /// <summary>The academy's results replace the buyer's own, so the buyer takes the academy's place, also a worse one. 0 is no place.</summary>
    internal static int PlaceAfter(int buyer, int academy) => academy < 1 ? buyer : buyer >= 1 && academy > buyer ? academy - 1 : academy;

    /// <summary>From about 90 percent at the offered price down to 10 percent at 1.30. Captain and best are taken off after that.</summary>
    internal static int Chance(float asked, float offered, bool captain, bool best)
    {
        var chance = (double)ChanceFull;
        if (asked > offered && AskTop > offered)
        {
            var t = Math.Clamp(((double)asked - offered) / ((double)AskTop - offered), 0d, 1d);
            chance = ChanceFull + (ChanceLow - ChanceFull) * t;
        }
        if (!captain) chance -= CaptainHit;
        if (!best) chance -= BestHit;
        return Math.Clamp((int)Math.Round(chance), 0, 100);
    }

    /// <summary>What is left of a sum for the whole roster once some players stay.</summary>
    internal static int Share(int sum, int part, int whole) => whole <= 0 || part <= 0 ? 0 : (int)Math.Round((double)sum * Math.Min(part, whole) / whole);

    /// <summary>The most the player can ask for. Not above the buyer's budget, and never less than the offer.</summary>
    internal static int Highest(int market, int offer, int budget) => Math.Max(offer, Math.Min(Offer(market, AskTop), budget));

    /// <summary>Half of what isn't a yes is a price halfway. Without a higher price there is nothing to meet at, so that is a no.</summary>
    /// <param name="roll">0 to 99.</param>
    internal static SaleReply Reply(int chance, int roll, bool raised) =>
        roll < chance ? SaleReply.Accepts : raised && roll < chance + (100 - chance) / 2 ? SaleReply.Halfway : SaleReply.Leaves;

    internal static int Halfway(int offer, int asked) => offer + (asked - offer) / 2;

    /// <summary>The price split by value. The parts add up to it.</summary>
    internal static int[] Split(int price, int[] values)
    {
        var parts = new int[values.Length];
        var whole = 0L;
        foreach (var value in values) whole += Math.Max(0, value);
        var left = price;
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i] = i == parts.Length - 1 ? left : whole == 0 ? price / parts.Length : (int)((long)price * Math.Max(0, values[i]) / whole);
            left -= parts[i];
        }
        return parts;
    }

    internal static string ChanceWords(int chance) => chance >= 70 ? Mark("Very good chance") : chance >= 40 ? Mark("Good chance") : Mark("Small chance");
}
