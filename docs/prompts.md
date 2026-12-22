---
title: Prompts and days
nav_order: 5
---

# Prompts and days

The game won't move to the next day while something needs an answer. With QualityLib, your mod gives a **rule** for each kind of prompt:

- Rules are asked what to do with each waiting prompt, and the answers are applied when the player presses Continue or skip.
- Continue stays usable while every waiting prompt has an answer. Otherwise the game greys it out as usual.
- Return `Leave` (or `null`, or `false`) for anything you don't handle. The first mod to give an answer decides.

{: .warning }
Rules are asked often, not once per prompt. They must only decide, and never change anything.

## Chats

```csharp
Chats.Register(Id, chat => chat.Subject == DialogSubject.vacation ? ChatReply.Yes : ChatReply.Leave);
```

`ChatReply` is `Yes`, `No`, `Maybe` or `Leave`. Follow-up questions in the same chat are answered with the same rule. `chat.Author` is who is asking, `chat.IsFrom(StaffRole.Scout)` checks their job, and `chat.About` is often the id of a player or team.

If an answer opens an offer window, the skip stops there.

## Tournament invitations

```csharp
Invitations.Register(Id, invite =>
    invite.ForAcademy && invite.Tournament.Tier == TournamentType.T3 && invite.CanRegister ? InviteReply.Accept : InviteReply.Leave);
```

`Accept` registers the team directly. If it was only signed up for another tournament, it is withdrawn from that one.

- `Invitations.Pending` lists every waiting invitation.
- `Invitations.Scheduled` lists tournaments, including ones that have not opened.
- `Invitations.WouldInvite(tournament, team)` says whether the ranking is good enough.
- `Invitations.SignedUpFor(team)` is the tournament a team is waiting to start.

## Emails

```csharp
Emails.Register(Id, email => email.Content.TryCast<LawsuitEmailContent>() != null ? EmailReply.Confirm : EmailReply.Leave);
```

`Confirm` and `Cancel` press the email's own buttons. Press them by hand first to learn what they do: on a legal case, `Confirm` goes to court and `Cancel` pays half the claim.

## Money and sponsor goals

```csharp
Money.RegisterAllocation(Id, () => BudgetType.TRANSFER);
SponsorGoals.Register(Id, () => true);
```

Also available: `Money.Unallocated`, `Money.Allocate(budget)`, `Money.CanAfford(cost, amount)` and `SponsorGoals.ClaimAll()`.

## Before and after each day

```csharp
DayAdvance.Before(Id, day => { if (SomethingIsWrong()) day.Stop(); });
```

Runs once for each day, after every prompt is settled and only if nothing else holds the day up. Unlike rules, this may change things. `day.Stop()` keeps the game on the current day and ends a skip.

```csharp
DayAdvance.After(Id, () => CheckMySquad());
```

Runs when the game has finished working out the new day, before the player or a skip carries on. Use it for things that should be ready on the day itself, such as before a match.

If something your rules depend on changes outside the options menu, call `DayAdvance.Refresh()` so a greyed-out Continue is checked again.
