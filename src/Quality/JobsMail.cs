using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;

namespace Quality;

internal static class JobsMail
{
    private const string Offer = "job-offer", Choice = "job-choice";
    private const float Wide = 1094f, Hero = 432f;
    private static readonly Dictionary<string, Color?> Colors = new();

    internal static void Attach()
    {
        GameEvents.CareerOpened += Colors.Clear;
        EmailCards.Register(Plugin.Id, Offer, Draw);
        EmailCards.RegisterQuestion(Plugin.Id, Offer, card => Jobs.Find(card.Data) != null);
        // A game save can reach disk before the card index. Keep the link on those letters too.
        EmailCards.RegisterFor(Plugin.Id, Choice, IsChoice, (panel, card) =>
        {
            if (IsChoice(card.Email)) panel.Button(T("Open jobs"), JobsPage.Open);
        });
        EmailCards.RegisterQuestion(Plugin.Id, Choice, card => IsChoice(card.Email));
    }

    private static bool IsChoice(DataEmail mail) => Jobs.Book is { Question.Length: > 0 } book
        && mail.Date.Ticks == book.Letter && mail.Subject == T("Choose your next club");

    internal static void Ask(JobBook book)
    {
        var reason = book.Dismissal switch
        {
            "bankruptcy" => T("The club is bankrupt."),
            "inactivity" => T("Your club has gone a year without a competitive match."),
            "resigned" => T("You have resigned."),
            _ => T("Your club fell far short of its goal.")
        };
        var mail = EmailCards.Send(Plugin.Id, Choice, book.Question, T("Choose your next club"),
            T($"{reason} Choose your next club on Jobs to continue. You start on the next quiet day."));
        book.Letter = mail.Date.Ticks;
        EmailCards.QueueRefresh();
    }

    private static string Subject(DataTeam club) => T($"Job offer from {club.Name}");

    internal static void Open(DataTeam club, JobOffer offer)
    {
        if (Jobs.Find(offer.Key) == null) return;
        var subject = Subject(club);
        var sent = offer.Deadline.AddDays(-6);
        var letter = DataEmails.Emails.Snapshot().FirstOrDefault(e => e != null && e.Subject == subject &&
            (offer.Letter == 0 ? new DateTime(e.Date.Ticks).Date == sent : e.Date.Ticks == offer.Letter));
        Emails.Open(letter ?? Send(club, offer));
    }

    internal static DataEmail Send(DataTeam club, JobOffer offer)
    {
        var book = Jobs.Book!;
        var manager = DataStaffs.GetMyStaffByRole(StaffRole.CEO).Nick;
        var home = GlobalValues.DataTeam;
        var place = Jobs.Place(home);
        var lead = book.Start > place
            ? T($"You took {home.Name} from #{book.Start} to #{place}. Come and do the same here.")
            : T($"We have followed your work at {home.Name}. Come and lead our club.");
        var body = T($"{manager}, we want you as our manager.") + "\n" + lead + "\n" +
            T($"We need your answer by {offer.Deadline:d MMMM}.") + " " + T($"The board of {club.Name}");
        var letter = EmailCards.Send(Plugin.Id, Offer, offer.Key, Subject(club), body, EmailAuthorFactory.Create(club));
        offer.Letter = letter.Date.Ticks;
        return letter;
    }

    private static void Draw(Panel panel, EmailCard card)
    {
        if (Jobs.Find(card.Data) is not { } offer || DataTeams.Get(offer.Club) is not { } team) return;
        card.HidesLetter = true;
        card.Frame = Color.clear;
        panel.Box(box =>
        {
            var scale = box.sizeDelta.x / Wide;
            // In the game's shorter reading pane the date shares the button row.
            var scroll = box.GetComponentInParent<ScrollRect>();
            var compact = scroll != null && (scroll.viewport ?? scroll.GetComponent<RectTransform>()).rect.height < 814f * scale;
            var root = Fill(box, Hex(0x141821), 0f, 0f, Wide, 814f).Rect;
            root.localScale = new Vector3(scale, scale, 1f);
            Banner(root, team, offer.Place, scale);
            var start = Hero + (compact ? 10f : 26f);
            var y = start;
            foreach (var line in card.Email.BodyBeforeContent.Split('\n'))
            {
                var part = Write(root, line, 18f, y == start ? White : Hex(0xdfe2e8), 42f, y, 1010f, compact ? 26f : 28f, bold: y == start);
                y += part.Rect.sizeDelta.y;
            }
            y += compact ? 10f : 36f;
            void Fact(float x, float width, string value, string label)
            {
                Write(root, value, 34f, White, x, y, width, 40f, bold: true);
                Write(root, label, 16f, Soft, x, y + 42f, width, 24f);
            }
            Fact(42f, 262f, Deal.Money(offer.Budget), T("for new players"));
            Fact(320f, 320f, Jobs.Goal(offer.Goal), T("our goal this year"));
            Fact(660f, 390f, T($"{Jobs.Today.AddDays(7):d MMMM}"), T("earliest first day"));
            y += compact ? 80f : 132f;
            NativeUi.Button(root, T("Accept"), () => Jobs.Answer(card.Data, true)).Place(42f, y, 192f, 44f).Rect.name = "Accept job";
            NativeUi.Button(root, T("Decline"), () => Jobs.Answer(card.Data, false), ButtonColor.Red).Place(254f, y, 192f, 44f).Rect.name = "Decline job";
            NativeUi.Button(root, T("View club"), () => GamePages.OpenTeam(team), ButtonColor.Blue).Place(466f, y, 192f, 44f).Rect.name = "View job club";
            var sent = new DateTime(card.Email.Date.Ticks);
            var dateLeft = compact ? 680f : 42f;
            Write(root, T($"{sent:dddd, d MMMM yyyy}"), 15f, Soft, dateLeft, y + (compact ? 10f : 56f), 1070f - dateLeft, 24f, TextAlignmentOptions.MidlineRight);
            root.sizeDelta = new Vector2(Wide, y + (compact ? 56f : 104f));
            return root.sizeDelta.y * scale;
        });
    }

    // The team's menu colour can be quite different from its crest. Ignore black and white outlines.
    private static Color? CrestColor(Sprite sprite)
    {
        var sum = Color.clear;
        try
        {
            foreach (Color pixel in SquadCards.PixelsOf(sprite, 16))
            {
                var chroma = pixel.maxColorComponent - Mathf.Min(pixel.r, Mathf.Min(pixel.g, pixel.b));
                if (chroma > 0.2f && pixel.a > 0.8f) sum += pixel with { a = 1f };
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"Could not read the club colours for the offer: {e.Message}"); }
        return sum.a > 0f ? sum / sum.a : null;
    }

    internal static Color Crest(Transform stage, DataTeam team, float x, float y, float size, float left, float top, float watermark)
    {
        var club = SquadCards.ColorOf(team.HexColor) ?? Hex(0x15b9bf);
        if (!string.IsNullOrEmpty(team.LogoKey))
        {
            var logo = NativeUi.Logo(stage, team).Place(x, y, size, size);
            if (logo.Rect.GetComponent<Image>().sprite is { } sprite)
            {
                if (!Colors.TryGetValue(team.LogoKey, out var color)) Colors[team.LogoKey] = color = CrestColor(sprite);
                club = color ?? club;
                Icon(stage, sprite, left, top, watermark, watermark).color = Hex(0x606f75, 0.1f);
            }
            logo.Rect.SetAsLastSibling();
        }
        Color.RGBToHSV(club, out var hue, out var saturation, out var value);
        return Color.HSVToRGB(hue, Mathf.Min(saturation, 0.9f), Mathf.Max(value, 0.76f));
    }

    internal static RectTransform Poster(Transform root, DataTeam team, float scale, bool page)
    {
        var dark = Hex(0x04151b);
        var width = page ? 1620f : Wide;
        var height = page ? 384f : Hero;
        var stage = Fill(root, dark, 0f, 0f, width, height).Rect;
        stage.gameObject.AddComponent<RectMask2D>();
        var light = SquadCards.Soft("Job light", 128, 2, (x, _) => x * x);
        var wash = Icon(stage, light, 0f, 0f, width, height);
        wash.preserveAspect = false;
        var ink = page ? Crest(stage, team, 44f, 46f, 188f, -90f, -110f, 620f) : Crest(stage, team, 42f, 46f, 130f, -70f, -60f, 560f);
        if (page)
        {
            (wash.color, dark) = JobsPage.Ground(ink);
            stage.GetComponent<Image>().color = dark;
        }
        else wash.color = Color.Lerp(dark, ink, 0.60f);
        var shortName = string.IsNullOrWhiteSpace(team.Nick) ? team.Name : team.Nick;
        var room = page ? 680f : 630f;
        var name = SquadCards.DrawName(Fill(stage, Color.clear, page ? 880f : 410f, 0f, room, height).Rect, shortName, room, page ? 62f : 84f, page ? 236f : 198f);
        Tmp(name).color = ink;
        var n = 0;
        foreach (var player in team.GetAllPlayers().Snapshot())
        {
            var centre = (page ? 1145f : 636f) + n * 236f;
            if (player == null || DrawPhoto(stage, player, centre, height + 36f, height - 12f + n * 38f, scale, open: false) is not { } photo) continue;
            if (photo.Rect.GetComponent<ImageLoader>().loadedDefault) { photo.Remove(); continue; }
            if (n == 0) photo.Rect.GetComponent<Image>().color = Hex(0xd1d1d1);
            if (++n == 2) break;
        }
        var shade = page ? 110f : 142f;
        SquadCards.Draw(stage, SquadCards.Soft("Job shade", 2, 64, (_, y) => y * y), dark with { a = 0.88f }, 0f, height - shade, width, shade);
        return stage;
    }

    private static void Banner(RectTransform root, DataTeam team, int place, float scale)
    {
        var stage = Poster(root, team, scale, false);
        Write(stage, T("JOB OFFER"), 18f, Hex(0xf7a02d), 42f, 202f, 350f, 30f, bold: true, spacing: 26f);
        Write(stage, T("LEAD"), 60f, White, 40f, 232f, 360f, 64f, bold: true);
        Write(stage, T("OUR CLUB"), 60f, White, 40f, 296f, 370f, 64f, bold: true);
        Write(stage, T($"{team.Name}, #{place} in the world"), 18f, White, 42f, 364f, 430f, 42f);
    }
}
