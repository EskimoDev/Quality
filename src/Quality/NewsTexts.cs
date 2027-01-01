using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>
/// The words of an article. They are made when it is shown, so they are in the player's language. Only what the game knows is said: a sentence
/// goes when what it is about isn't known.
/// </summary>
/// <param name="Lead">The line below the headline.</param>
/// <param name="Text">Its paragraphs. The names in them can be clicked.</param>
/// <param name="Post">What the club writes, or null if it writes nothing.</param>
internal sealed record NewsTexts(string Kind, string Headline, string? Lead, List<string> Text, string? Post)
{
    internal static NewsTexts Of(NewsArticle news, DataEmail? email)
    {
        // It names nobody, so there is nothing to add to the game's own words.
        if (news.Kind == NewsKind.SeasonEnd)
            return new(T("Transfer market"), email?.Subject ?? "", null, $"{email?.BodyBeforeContent}\n{email?.BodyAfterContent}".Split('\n').Select(line => line.Trim()).Where(line => line != "").ToList(), null);

        var (nick, club, other) = (news.Player!.Nick, news.Club!.Name, news.Other?.Name);
        var (who, team, rival) = (LinkOf(news.Player), LinkOf(news.Club), news.Other == null ? null : LinkOf(news.Other));
        var newcomer = news.Newcomer == null ? null : LinkOf(news.Newcomer);
        var ends = news.ContractEnd is { } end ? T($"The contract runs until {end:d MMMM yyyy}.") : null;
        var since = news.Joined is { } joined ? T($"{nick} joined on {joined:d MMMM yyyy}.") : null;
        var won = news.Trophies is { } trophies ? T(trophies, $"{club} have won 1 trophy since then.", $"{club} have won {trophies} trophies since then.") : null;
        var ranks = news.Club.Rank is { } first && news.Other?.Rank is { } second ? T($"{club} are number {first} in the world, {other} number {second}.") : null;

        switch (news.Kind)
        {
            case null:
                return new(T("Farewell"), news.WasReleased ? T($"{club} release {nick}") : T($"{nick} leaves {club}"), news.WasReleased ? null : T("The contract has run out."),
                    Paragraphs(news.WasReleased ? T($"{team} have released {who}.") : T($"{who} no longer plays for {team}, as the contract has run out."), AboutThem(news), Join(since, won)),
                    Goodbye(news, T("You leave us today.")));

            case NewsKind.Benched:
                var starts = news.IsInFive(news.Newcomer);
                var reason = newcomer == null ? null : !starts ? T($"This follows the signing of {newcomer}.")
                    : news.Newcomer!.Role == news.Player.Role ? T($"This follows the signing of {newcomer}, who plays the same role and goes straight into the starting five.")
                    : T($"This follows the signing of {newcomer}, who goes straight into the starting five.");
                return new(T("Benched and listed"), T($"{club} bench {nick} and put {ByRole(news.Player)} up for sale"), starts ? T($"New signing {news.Newcomer!.Nick} is in the starting five.") : null,
                    Paragraphs(T($"{who} is on the bench at {team} and can leave. The club has put {ByRole(news.Player)} on the transfer list."), reason, Join(since, won, ends)),
                    Goodbye(news, T("You are now on the bench and available for transfer.")));

            case NewsKind.NotRenewed:
                return new(T("Contract not renewed"), T($"{nick} will not sign a new contract with {club}"), news.ContractEnd is { } until ? T($"The current deal still runs until {until:d MMMM yyyy}.") : null,
                    Paragraphs(T($"{who} has decided against a new contract with {team}."),
                        news.Lost is { } lost && news.Series is { } series ? T($"Results are one reason: {club} lost {lost} of their last {series} series.") : null), null);

            case NewsKind.Rumour:
                var (now, before) = (news.Seasons.Find(s => s.Year == news.Date.Year), news.Seasons.Find(s => s.Year == news.Date.Year - 1));
                var rating = now == null ? null : before == null ? T($"{nick} has an EMTV rating of {now.Rating:0.00} this year.") : T($"{nick} has an EMTV rating of {now.Rating:0.00} this year, after {before.Rating:0.00} in {before.Year}.");
                // The game keeps no interest between other clubs, so no other club is named.
                if (news.Other == null) return new(T("Rumour"), news.IsLoan ? T($"{nick} could leave {club} on loan") : T($"{nick} could leave {club}"), T($"A rumour, not a deal: {nick} is a player of {club}."),
                    Paragraphs(Join(news.IsLoan ? T($"{team} have put {who} on the transfer list for a loan.") : T($"{team} have put {who} on the transfer list."), news.WantsToLeave ? T($"{nick} wants to leave.") : null), Join(since, ends), rating), null);
                return new(T("Rumour"), T($"{other} said to be watching {nick} of {club}"), T($"A rumour, not a deal: {nick} is a player of {club}."),
                    Paragraphs(T($"{rival} are said to be keeping an eye on {who} of {team}."), Join(since, ends), rating), null);

            case NewsKind.Retirement:
                return new(T("Retirement"), T($"{nick} of {club} will retire"), news.LastDay is { } last ? T($"The last day is {last:d MMMM yyyy}.") : null,
                    Paragraphs(T($"{who} of {team} will retire as a player."),
                        news.Next switch { StaffRole.Coach => T($"{nick} plans to carry on as a coach."), StaffRole.Analyst => T($"{nick} plans to carry on as an analyst."), _ => null }, Join(since, won)),
                    Goodbye(news, T("You have decided to retire as a player.")));

            case NewsKind.Sale:
                var to = other ?? T("another club");
                return new(news.IsLoan ? T("Loan agreed") : T("Transfer agreed"), news.IsLoan ? T($"{nick} goes on loan to {to}") : T($"{nick} leaves {club} for {to}"), null,
                    Paragraphs(news.IsLoan ? T($"{team} loan {who} to {rival ?? to}.") : T($"{team} and {rival ?? to} have agreed on the transfer of {who}."), Join(since, won), ranks),
                    Goodbye(news, news.IsLoan ? T($"You are going on loan to {to}.") : T($"You are moving to {to}.")));

            default: // A signing, from the game's list of deals or by the user.
                var fee = news.IsLoan ? null : news.Fee is { } price ? news.IsClause ? T($"{club} paid the release clause of ${price:N0}.") : T($"The fee is ${price:N0}.") : other == null ? T($"{nick} arrives on a free transfer.") : null;
                return new(news.IsLoan ? T("On loan") : T("Signed"),
                    news.IsLoan ? other == null ? T($"{club} take {nick} on loan") : T($"{club} take {nick} on loan from {other}") : other == null ? T($"{club} sign {nick}") : T($"{club} sign {nick} from {other}"), Join(fee, ends),
                    Paragraphs(Join(news.IsLoan ? rival == null ? T($"{who} is on loan at {team}.") : T($"{who} is on loan at {team} from {rival}.") : rival == null ? T($"{team} have signed {who}.") : T($"{team} have signed {who} from {rival}."), fee),
                        news.IsInFive(news.Player) ? T($"{nick} goes straight into the starting five.") : null, ends, ranks),
                    PostOf(T($"Welcome to {club}, {nick}!"),
                        news.IsLoan ? other == null ? T("You join us on loan.") : T($"You join us on loan from {other}.") : other != null ? T($"You join us from {other}.") : news.Fee == null ? T("You join us on a free transfer.") : null,
                        news.IsInFive(news.Player) ? T("You go straight into our starting five.") : null, news.ContractEnd is { } over ? T($"Your contract runs until {over:MMMM yyyy}.") : null));
        }
    }

    /// <summary>The club's own words to someone who leaves: their time there, what they played this year and what happens now.</summary>
    private static string Goodbye(NewsArticle news, string now)
    {
        var maps = news.Seasons.Find(s => s.Year == news.Date.Year)?.Maps;
        return PostOf(T($"Dear {news.Player!.Nick}, thank you for everything!"), news.Joined is { } joined ? T($"You joined us in {joined:MMMM yyyy}.") : null,
            // With the kinds known, the club's graphic shows them.
            news.Trophies is { } won && news.Wins == null ? T(won,"We have won 1 trophy since then.", $"We have won {won} trophies since then.") : null,
            maps is { } played ? T(played, $"You have played 1 map in {news.Date.Year}.", $"You have played {played} maps in {news.Date.Year}.") : null,
            now, news.Kind == NewsKind.Benched ? null : T("All the best for what comes next!"));
    }

    private static string PostOf(string first, params string?[] sentences) => Join(sentences) is { } rest ? $"{first}\n\n{rest}" : first;

    /// <summary>The title above the club's players.</summary>
    internal static string LineUpOf(NewsArticle news) => news.Kind switch
    {
        NewsKind.Rumour => T($"{(news.Other ?? news.Club!).Name} today"),
        NewsKind.NotRenewed or NewsKind.Retirement => T($"{news.Club!.Name} today"),
        NewsKind.Sale => T($"{news.Club!.Name} without {news.Player!.Nick}"),
        NewsKind.Transfers or NewsKind.Signing when !news.HasJoined => T($"{news.Club!.Name} today"),
        _ => T($"{news.Club!.Name} after the move"),
    };

    internal static string RoleOf(NewsPerson person)
    {
        var role = person.Role == PlayerMainRole.AWPer ? T("AWPer") : person.Second switch
        {
            PlayerSecondaryRole.Support => T("Support"), PlayerSecondaryRole.Lurker => T("Lurker"), _ => person.Role == PlayerMainRole.Rifler ? T("Rifler") : "",
        };
        return !person.IsLeader ? role : role == "" ? T("IGL") : $"{role}, {T("IGL")}";
    }

    /// <summary>For a player in the middle of a sentence, in the order of <see cref="RoleOf"/>.</summary>
    private static string ByRole(NewsPerson person) => person.Role == PlayerMainRole.AWPer ? T("the AWPer") : person.Second switch
    {
        PlayerSecondaryRole.Support => T("the support player"), PlayerSecondaryRole.Lurker => T("the lurker"), _ => person.Role == PlayerMainRole.Rifler ? T("the rifler") : T("the player"),
    };

    /// <summary>The age and the role, so that an article about someone the game knows little about is more than one sentence.</summary>
    private static string? AboutThem(NewsArticle news)
    {
        var (nick, person) = (news.Player!.Nick, news.Player);
        var role = person.Role == PlayerMainRole.AWPer ? T("as an AWPer") : person.Second switch
        {
            PlayerSecondaryRole.Support => T("as a support player"), PlayerSecondaryRole.Lurker => T("as a lurker"), _ => person.Role == PlayerMainRole.Rifler ? T("as a rifler") : null,
        };
        if (news.Age is not { } age) return role == null ? null : T($"{nick} plays {role}.");
        return role == null ? T($"{nick} is {age} years old.") : T($"{nick} is {age} years old and plays {role}.");
    }

    private static string LinkOf(NewsPerson person) => DataPlayers.Get(person.Id) is { } player ? Emails.Link(player) : person.Nick;

    /// <summary>With the full name, as on the rest of the card. <see cref="Emails.Link(DataTeam)"/> has the short one.</summary>
    private static string LinkOf(NewsClub club) => DataTeams.Get(club.Id) != null ? LinkFormatter.FormatTeam(club.Id, club.Name) : club.Name;

    private static string? Join(params string?[] sentences) => string.Join(" ", sentences.Where(s => s != null)) is { Length: > 0 } text ? text : null;
    private static List<string> Paragraphs(params string?[] all) => all.Where(p => p != null).Select(p => p!).ToList();
}
