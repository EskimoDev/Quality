---
title: Prompts and days
nav_order: 5
---

# Prompts and days

The game won't move to the next day while something needs an answer. With QualityLib, your mod gives a **rule** for each kind of prompt:

- Rules are asked what to do with each waiting prompt, and the answers are applied when the player presses Continue or skip.
- Continue stays usable while every waiting prompt has an answer. Otherwise the game greys it out as usual.
- Return `Leave` (or `null`, or `false`) for anything you don't handle. The first mod to give an answer decides, and the player picks [which mod is asked first](#when-several-mods-answer).
- A rule added while rules are being asked starts with the next check.

{: .warning }
Rules are asked often, not once per prompt. They must only decide, and never change anything.

## Chats

```csharp
Chats.Register(Id, chat => chat.Subject == DialogSubject.vacation ? ChatReply.Yes : ChatReply.Leave);
```

`ChatReply` is `Yes`, `No`, `Maybe` or `Leave`. `Maybe` picks the yellow answer, including the acknowledgement for illness or injury. QualityLib checks it can answer the follow-ups before it starts a chat. `chat.Author` is who is asking, `chat.IsFrom(StaffRole.Scout)` checks their job, and `chat.About` is often the id of a player or team.

If an answer opens an offer window, the skip stops there.

## Tournament invitations

```csharp
Invitations.Register(Id, invite =>
    invite.ForAcademy && invite.Tournament.Tier == TournamentType.T3 && invite.CanRegister ? InviteReply.Accept : InviteReply.Leave);
```

`Accept` registers the team directly. If it was only signed up for another tournament, it is withdrawn from that one.

- `invite.Team`, `invite.Tournament` and `invite.Email` are what it is about.
- `Invitations.Pending` lists every waiting invitation.
- `Invitations.Scheduled` lists tournaments, including ones that have not opened.
- `Invitations.WouldInvite(tournament, team)` says whether the ranking is good enough.
- `Invitations.SignedUpFor(team)` is the tournament a team is waiting to start.

## Transfers and contracts

```csharp
Offers.Register(Id, offer => offer.Kind == OfferKind.BidForYours && offer.Price < 500_000 ? OfferReply.Decline : OfferReply.Leave);
```

| `offer.Kind` | What happened | What a rule can do |
|---|---|---|
| `BidForYours` | A club wants one of your people | `Accept`, `Decline` or `Ask(price)` |
| `TermsAgreed` | Someone agreed to the contract you offered | `Accept` or `Decline` |
| `BidAgreed` | A club agreed to your bid, so terms come next | `Decline` |
| `Haggling` | The other side wants something else | `Decline` |

- `offer.Price` is the fee and `offer.Wage` the monthly wage. `offer.Person`, `offer.From` and `offer.To` say who and where, and `offer.IsLoan` and `offer.CanAccept` what is possible. `offer.Offer` is the game's own record.
- An answer the offer doesn't allow counts as `Leave`, so the player decides.
- Accepting a bid skips the game's warning that a sale breaks up your ranked line-up. Check for that yourself if it matters.
- `Offers.Pending` lists every waiting offer.

To change what the *other* side says, use `Negotiations` instead. See [Changing the career](career).

## Emails

```csharp
Emails.Register(Id, email => email.Content.TryCast<LawsuitEmailContent>() != null ? EmailReply.Confirm : EmailReply.Leave);
```

`Confirm` and `Cancel` press the email's own buttons. Press them by hand first to learn what they do: on a legal case, `Confirm` goes to court and `Cancel` pays half the claim.

## Let the player set a condition

```csharp
public enum Bids { AskMe, Accept }

// In Load, because Config isn't there before that:
var bids = Config.Bind("Offers", "Bids", Bids.AskMe, "Answer to bids for your players.");
var sellIf = new OnlyIf<PendingOffer>(Config, "Offers", "Sell",
    Facts.Budgets<PendingOffer>().Append(new("The bid", offer => offer.Price)));

page.EnumChoice("Bids for my players", bids)
    .OnlyIf("   Accept only if", sellIf, () => bids.Value == Bids.Accept);

Offers.Register(Id, offer => offer.Kind == OfferKind.BidForYours && bids.Value == Bids.Accept
    ? sellIf.Decide(offer, met: OfferReply.Accept, otherwise: OfferReply.Decline, ask: OfferReply.Leave)
    : OfferReply.Leave);
```

The player picks what to look at, at least or at most, and an amount. While nothing is picked, the condition is always met. If the player mistypes something, such as "50KK", `Decide` gives the third answer. Always make that one leave the prompt alone: a mistake must never spend money or turn something down.

The condition starts as "at least". Pass `atLeast: false` for a cost, where "at most" makes more sense. `Conditions.Read("1.5M")` reads an amount the same way for a text box of your own, and gives `null` if it can't.

## Money and sponsor goals

```csharp
Money.RegisterAllocation(Id, () => BudgetType.TRANSFER);
SponsorGoals.Register(Id, () => true);
```

Also available: `Money.Unallocated`, `Money.Allocate(budget)`, `Money.CanAfford(cost, amount)` and `SponsorGoals.ClaimAll()`.

`Money.Allocate` returns the amount moved. Anything above the budget limit of $2,147,483,647 stays unallocated.

## Say why Continue is greyed out

```csharp
ContinueTooltip.Register(Id, () => Chats.Waiting.Any(c => c.Subject == DialogSubject.vacation)
    ? new[] { "A vacation request is left to you" } : Array.Empty<string>());
```

The lines go below the game's tooltip on Continue and skip while they are greyed out. At most four are shown, then how many more there are. The rule runs each time the tooltip is shown, so it must only read. `Chats.Waiting` gives the question of every open chat.

## Before and after each day

```csharp
DayAdvance.Before(Id, day => { if (SomethingIsWrong()) day.Stop(); });
```

Runs each time the day is ready to advance, after every prompt is settled. This code may change things. `day.Stop()` keeps the game on the current day and ends a skip. Pressing Continue again calls `Before` again on the same date. If you only want to stop once, remember the date and clear it when `GameEvents.CareerOpened` runs. `Skips.IsSkipping` is true during a skip, so check it if Continue should go on.

```csharp
DayAdvance.After(Id, () => CheckMySquad());
```

Runs when the game has finished working out the new day, before the player or a skip carries on. Use it for things that should be ready on the day itself, such as before a match.

## When several mods answer

If two or more mods have rules, the menu gets a **Mod order** page, where the player moves mods up and down. You don't have to do anything for it. It uses the title of your menu page, or your plugin's name if you have none.

- The highest mod that gives an answer decides. Your own rules stay in the order you registered them.
- Mods the player hasn't placed yet come last, in the order they registered. A mod that was removed gets its place back when it returns.
- Every `DayAdvance.Before` and `DayAdvance.After` runs, whatever the order. A higher mod only runs earlier.
- Entries in [the menu on a person](menu#the-menu-on-a-player-or-staff-member) are all shown, those of a higher mod first.
- Hotkeys ignore the order: every mod that uses the key reacts.
- Events such as `DayAdvance.KeepSkipping` or those for match results aren't on the page, because they don't say which mod they come from. They are asked in the order mods subscribed.

### Step aside for another mod

If a feature of yours does the same as another mod, say so with a `Conflict`:

```csharp
// On your plugin class, so the other mod loads first:
[BepInDependency("their.mod.id", BepInDependency.DependencyFlags.SoftDependency)]

static readonly Conflict Theirs = new("their.mod.id", "it answers holiday requests of its own");

page.Toggle("Give holidays", holidays).OffWhile(Theirs);

Chats.Register(Id, chat => holidays.Value && !Theirs.IsActive && chat.Subject == DialogSubject.vacation ? ChatReply.Yes : ChatReply.Leave);
```

- `IsActive` is true while the other mod is running. Check it wherever the feature does its work, because QualityLib can't switch your code off for you.
- `OffWhile` shows "Off while Their mod is installed, because it answers holiday requests of its own. Your choices here are kept for when it isn't." The player's setting isn't changed.
- `OffWhile` is a [group](menu#rows-that-come-and-go), so it can't go inside another one.
- Only one of the two mods should step aside. If both do, nobody does the work.

## After a skip

```csharp
Skips.Ended += report => Log.LogInfo($"{report.Days} days, {report.Done.Count} things handled");
Skips.Note(Id, "Rested two tired players");
```

`report` has the dates, the club's budgets before and after, its matches, and everything mods answered. Add your own lines with `Skips.Note`. Answers given through the rules on this page are noted for you. `Skips.Last` is the latest report.

If something your rules depend on changes outside the options menu, call `DayAdvance.Refresh()` so a greyed-out Continue is checked again.
