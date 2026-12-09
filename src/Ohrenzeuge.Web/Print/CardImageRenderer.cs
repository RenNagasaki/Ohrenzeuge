using System.Globalization;
using Ohrenzeuge.Web.Editions;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Ohrenzeuge.Web.Print;

/// <summary>
/// Format der Kartenbilder (SPEC 11.1): Vorlage „2.75" Square“ von Printerstudio bei 300 dpi. Das Bild umfasst den
/// Anschnitt (896 px), geschnitten wird bei 825 px, wichtige Inhalte bleiben in den inneren 765 px.
/// </summary>
public static class CardImageFormat
{
    public const int Dpi = 300;
    public const int FacePixels = 896;
    public const int CutPixels = 825;
    public const int SafePixels = 765;

    public static float FaceMm => ToMm(FacePixels);
    public static float CutMm => ToMm(CutPixels);
    public static float BleedMm => (FaceMm - CutMm) / 2;

    private static float ToMm(int pixels) => pixels * 25.4f / Dpi;
}

/// <summary>Beide Seiten einer Karte als PNG.</summary>
public sealed record CardImage(Card Card, byte[] Front, byte[] Back);

/// <summary>Optionale Hintergrundbilder je Seite. Die Bilder gehören diesem Objekt.</summary>
public sealed class CardBackgrounds : IDisposable
{
    public Image? Front { get; init; }
    public Image? Back { get; init; }

    /// <summary>Liest ein hochgeladenes Bild (PNG, JPEG, WebP); null, wenn es keins ist.</summary>
    public static Image? TryLoad(byte[] data)
    {
        try
        {
            var image = Image.FromBinaryData(data);
            if (image.Size.Width > 0 && image.Size.Height > 0)
                return image;
            image.Dispose();
            return null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void Dispose()
    {
        Front?.Dispose();
        Back?.Dispose();
    }
}

/// <summary>Zeichnet Kartenseiten als Bilder für Druckdienste (SPEC 11.1).</summary>
public interface ICardImageRenderer
{
    IReadOnlyList<CardImage> Render(Edition edition, IReadOnlyList<Card> cards, string baseUrl, CardBackgrounds backgrounds);
}

public sealed class CardImageRenderer : ICardImageRenderer
{
    public IReadOnlyList<CardImage> Render(Edition edition, IReadOnlyList<Card> cards, string baseUrl, CardBackgrounds backgrounds)
    {
        PdfFonts.EnsureRegistered();
        var style = CardStyle.For(edition, CardImageFormat.CutMm);
        var front = new CardFaceOptions(CardImageFormat.BleedMm, backgrounds.Front, CardImageFormat.FaceMm);
        var back = new CardFaceOptions(CardImageFormat.BleedMm, backgrounds.Back, CardImageFormat.FaceMm);

        // Je Karte zwei Seiten: Vorderseite, Rückseite. Jede Seite wird zu genau einem Bild.
        var pages = Document.Create(doc =>
            {
                foreach (var card in cards)
                {
                    doc.Page(page => Face(page, c =>
                        CardFaces.Front(c, edition, card, CardLink.For(baseUrl, edition.Slug, card.Number), style, front)));
                    doc.Page(page => Face(page, c => CardFaces.Back(c, edition, card, style, back)));
                }
            })
            .GenerateImages(new ImageGenerationSettings { ImageFormat = ImageFormat.Png, RasterDpi = CardImageFormat.Dpi })
            .ToList();

        return cards.Select((card, i) => new CardImage(card, pages[2 * i], pages[2 * i + 1])).ToList();
    }

    private static void Face(PageDescriptor page, Action<IContainer> draw)
    {
        // In Punkten, damit die Seite bei 300 dpi genau 896 Pixel ergibt. QuestPDF schneidet die Pixelzahl ab
        // (215,04 pt ergäben durch Rundungsfehler 895), deshalb ein Viertelpixel Zugabe.
        var size = (CardImageFormat.FacePixels + 0.25f) * 72f / CardImageFormat.Dpi;
        page.Size(size, size, Unit.Point);
        page.Margin(0);
        page.DefaultTextStyle(x => x.FontFamily(PdfFonts.Text).FontColor(PrintColors.Ink));
        page.Content().Element(draw);
    }
}

/// <summary>Dateinamen im ZIP: <c>Front/KS001-Front.png</c>, <c>Back/KS001-Back.png</c>.</summary>
public static class CardImageNames
{
    public const string Front = "Front";
    public const string Back = "Back";

    /// <summary>Mindestens drei Stellen, bei Nummern ab 1000 so viele wie die größte, damit die Namen sortiert bleiben.</summary>
    public static int Digits(Edition edition) =>
        Math.Max(3, edition.Cards.Count == 0 ? 0 : edition.Cards.Max(c => c.Number).ToString(CultureInfo.InvariantCulture).Length);

    public static string For(Edition edition, int number, int digits, string side) =>
        $"{side}/{edition.Code}{number.ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0')}-{side}.png";

    public static string Zip(Edition edition) => $"ohrenzeuge-{edition.Slug}-bilder.zip";
}
