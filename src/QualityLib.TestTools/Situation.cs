using System.Linq;

namespace QualityLib.TestTools;

/// <summary>Puts the career into a known state and reads it back, for tests.</summary>
public static class Situation
{
    /// <summary>Clears everything that waits for an answer, and closes the game's windows.</summary>
    public static void Clear()
    {
        foreach (var talk in DataTalks.Talks.Snapshot().Where(t => !t.IsEnd)) DataTalks.IgnoreTalk(talk);
        DataTalks.Pools.Clear();
        foreach (var promise in DataTalks.Promises.Snapshot()) DataTalks.RemovePromise(promise);
        foreach (var email in DataEmails.Emails.Snapshot().Where(e => e.IsActive)) DataEmails.Deactivate(email);
        DataOffers.TransferOffers.Clear();
        DataOffers.ContractOffers.Clear();
        foreach (var goal in GlobalValues.DataTeam.GetSponsors().Snapshot().SelectMany(s => s.SponsorQuests.Snapshot()))
            if (goal.IsCompleted) goal.IsClaimed = true;
        var waiting = DataFinances.Get(BudgetType.UNALLOCATED);
        if (waiting != 0) Career.AddMoney(BudgetType.UNALLOCATED, -waiting);
        foreach (var window in new UnityEngine.Component[] { PopupCreator.Instance._popupTransferOffer, PopupCreator.Instance._popupContractOffer })
            if (window != null) window.gameObject.SetActive(false);
        CalendarController.Instance.SetButtonActive(true);
    }

    /// <summary>True if Continue would stop on this day. Prompts with an answer are settled first, exactly as on a real click.</summary>
    public static bool DayIsHeld() => CalendarController.Instance.CheckForEvents();

    public static bool ContinueIsUsable => CalendarController.Instance.IsContinueInteractable;

    public static int Budget(BudgetType budget) => DataFinances.Get(budget);

    public static int WaitingEmails => DataEmails.Emails.Snapshot().Count(e => e.IsActive);

    public static int OpenChats => DataTalks.Talks.Snapshot().Count(t => !t.IsEnd);
}
