using System;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>Useful emails, and fewer of the others.</summary>
internal sealed class Mail
{
    public enum News { Daily, Weekly, Never }

    private static readonly int[] Ages = { 0, 7, 14, 30, 60, 90 };

    private readonly ConfigEntry<bool> _staff, _counterOffers, _topPlayers;
    private readonly ConfigEntry<News> _transfers;
    private readonly ConfigEntry<int> _delete;
    private readonly SavedPlayers _saved;

    internal Mail(ConfigFile file, HallOfFame hall)
    {
        const string s = "Mail";
        _saved = new(file, s);
        _staff = file.Bind(s, "StaffContractReminders", true, "Sends an email 6, 3 and 1 months before a staff contract ends.");
        _counterOffers = file.Bind(s, "FillCounterOffers", true, "Fills in the terms a player or staff member asked for.");
        _counterOffers.SettingChanged += (_, _) => Negotiations.FillCounterOffers = _counterOffers.Value;
        Negotiations.FillCounterOffers = _counterOffers.Value;
        _transfers = file.Bind(s, "TransferNews", News.Daily, "How often the game sends its transfer news.");
        _delete = file.Bind(s, "DeleteReadAfter", 0, "Deletes emails you have read after this many days. 0 keeps them.");
        _transfers.SettingChanged += (_, _) => Apply();
        Apply();
        _topPlayers = file.Bind(s, "TopPlayerRating", true, "Shows the EMTV rating and ADR in the emails about the yearly top 20, and a button that opens that top 20.");
        TopPlayerEmails.AddButton(Plugin.Id, "Top 20", hall.Open, () => _topPlayers.Value && hall.IsOn);
        _topPlayers.SettingChanged += (_, _) => TopPlayerEmails.ShowRating = _topPlayers.Value;
        TopPlayerEmails.ShowRating = _topPlayers.Value;
        DayAdvance.After(Plugin.Id, NewDay);
    }

    private void Apply() => TransferNews.Days = Iamgri.IsHere ? 1 : _transfers.Value switch { News.Weekly => 7, News.Never => 0, _ => 1 };

    internal void AddPage() => ModMenu.Page(Plugin.Id, "Quality").SubPage("Mail")
        .Group(() => Iamgri.IsHere, page => page.Note("Contract reminders and transfer news are off while the iamgri mod is installed, because it has its own. Your choices here are kept for when it isn't."))
        .Toggle("Staff contract reminders", _staff, "An email 6, 3 and 1 months before a staff contract ends, in both teams. The game already does this for players.")
        .Toggle("Fill in counter-offers", _counterOffers, "Start with the wage and contract length they asked for. You can still edit the offer before sending it.")
        .Toggle("Rating in top 20 emails", _topPlayers, "The EMTV rating and ADR of that year instead of points and match MVPs, and a button to the whole top 20 if Hall of fame is on.")
        .Toggle("Watch my saved players", _saved.On, "At most one email a day when a player you starred in Scouting is put up for sale or loan, wants to leave, loses their club or has six months or less left on the contract. Leaves out what your scout can't see.")
        .EnumChoice("Transfer news", _transfers, v => v switch { News.Weekly => "Once a week", News.Never => "Never", _ => "Every day" },
            "The game sends an email about other clubs' transfers every day. Once a week puts them all in one.")
        .Choice("Delete read emails", Ages.Select(a => a == 0 ? "Never" : $"After {a} days").ToArray(), () => Math.Max(0, Array.IndexOf(Ages, _delete.Value)), i => _delete.Value = Ages[i],
            "Only emails you have read, and never one that still needs an answer. The game itself deletes the oldest ones once you have 500.")
        .Resets(_delete);

    private void NewDay()
    {
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        if (_staff.Value && !Iamgri.IsHere) Remind(today);
        if (_delete.Value > 0) Emails.Delete(e => e.IsRead && e.Date.Ticks < today.AddDays(-_delete.Value).Ticks);
    }

    /// <summary>The game writes about players 6, 3 and 1 months before the end. Staff contracts just run out.</summary>
    private static void Remind(DateTime today)
    {
        foreach (var group in Contracts.Reaching(today.AddDays(-1), today).Where(e => e.IsStaff).GroupBy(e => e.In))
        {
            var ending = group.ToList();
            var lines = ending.Select(e => $"{Emails.Link(e.Person)}, {e.Role}: until {e.Until}");
            Emails.Send(ending.Count == 1 ? $"Your {ending[0].Role}'s contract ends in {group.Key}" : $"{ending.Count} staff contracts end in {group.Key}",
                $"{(ending.Count == 1 ? "This contract ends" : "These contracts end")} in {group.Key}:\n\n{string.Join("\n", lines)}\n\nIf you want to keep them, offer a new contract in time.");
        }
    }
}
