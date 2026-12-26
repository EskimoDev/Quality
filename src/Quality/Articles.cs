using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>
/// Shows the game's emails with news about players as articles, and sends one of its own when a player leaves the user's club without a new one,
/// as the game says nothing then. News about other clubs is in <see cref="WorldNews"/>.
/// </summary>
internal sealed class Articles
{
    private const string Card = "news";

    private static readonly JsonSerializerOptions Compact = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    internal ConfigEntry<bool> On { get; }
    internal ConfigEntry<bool> Farewells { get; }
    internal WorldNews World { get; }

    internal Articles(ConfigFile file, string section)
    {
        On = file.Bind(section, "NewsAsArticles", true, "Shows the game's news about transfers, benchings and contracts as an article with pictures.");
        Farewells = file.Bind(section, "FarewellArticles", false, "Sends an article when a player of the club is released or leaves because the contract ran out.");
        On.SettingChanged += (_, _) => EmailCards.Refresh();
        MailPage.RegisterCard(Plugin.Id, Card, Group);
        EmailCards.Register(Plugin.Id, Card, (panel, card) =>
        {
            if (On.Value) NewsCard.Draw(panel, card, JsonSerializer.Deserialize<NewsArticle>(card.Data)!.WithLater());
        });
        // Also with the option off, so that these emails have their article if it is turned on later.
        NewsEmails.Read = news => NewsArticle.Of(news) is { } article ? () =>
        {
            WorldNews.Told(news, article);
            Attach(news.Email, article);
        } : null;
        World = new(file, section, On, Farewells);
        GameEvents.Left += Left;
        DayAdvance.After(Plugin.Id, SendDue);
    }

    private static void Attach(DataEmail email, NewsArticle article) => EmailCards.Attach(email, Plugin.Id, Card, JsonSerializer.Serialize(article.WithNumbers(), Compact));

    private static MailGroup Group(string data)
    {
        using var card = JsonDocument.Parse(data);
        if (card.RootElement.TryGetProperty(nameof(NewsArticle.Kind), out var kind))
            return (NewsKind)kind.GetInt32() is NewsKind.Sale or NewsKind.Signing ? MailGroup.MyTeam : MailGroup.TransferNews;
        if (card.RootElement.TryGetProperty(nameof(NewsArticle.Club), out var club) && club.TryGetProperty(nameof(NewsClub.Id), out var id)
            && id.GetString() is { } team && DataTeam.IsOwnedByUser(team)) return MailGroup.MyTeam;
        return MailGroup.TransferNews;
    }

    private void Left(Departure departure)
    {
        if (!Farewells.Value || departure.Reason is not (DepartureReason.ReleasedByClub or DepartureReason.ContractExpired)) return;
        // Closing the academy releases its players, and by now nothing links it to the club any more. The game disbands no other team.
        if (departure.From is not { } team || !DataTeam.IsOwnedByUser(team) && !team.IsDisbanded || departure.Person.TryCast<DataPlayer>() is not { } player) return;
        var due = Notes.Kept.Value.FarewellsDue;
        if (!due.Any(d => d.Player!.Id == player.Id)) due.Add(NewsArticle.Farewell(player, team, departure.Reason == DepartureReason.ReleasedByClub).WithNumbers());
    }

    /// <summary>Not if they retired, as that is another kind of goodbye, or are back already. The game may not be done with them before the day is over.</summary>
    private static bool HasLeft(DataPlayer player) => !player.Retired && (string.IsNullOrEmpty(player.TeamId) || !DataTeam.IsOwnedByUser(player.TeamId));

    private void SendDue()
    {
        var due = Notes.Kept.Value.FarewellsDue;
        while (due.Count > 0)
        {
            var article = due[0];
            due.RemoveAt(0); // First, so that one that can't be sent isn't tried again every day.
            if (!Farewells.Value || DataPlayers.Get(article.Player!.Id) is not { } player || !HasLeft(player)) continue;
            Send(article);
        }
        World.SendDue(Send);
    }

    private static void Send(NewsArticle article)
    {
        var words = NewsTexts.Of(article, null);
        var from = EmailAuthorFactory.CreateNews(NewsSource.EMTV);
        from.Address = "news@emtv.gg"; // The game's own is for the top 20.
        EmailCards.Send(Plugin.Id, Card, JsonSerializer.Serialize(article, Compact), words.Headline, T("Dear Manager,") + "\n" + string.Join("\n\n", words.Text), from);
    }
}
