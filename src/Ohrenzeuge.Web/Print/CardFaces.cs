using System.Globalization;
using Ohrenzeuge.Web.Editions;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Ohrenzeuge.Web.Print;

/// <summary>Farben und Maßstab einer Edition für die Kartenseiten. Alle Maße sind für 60-mm-Karten entworfen.</summary>
public sealed record CardStyle(float Scale, string Border, string Name, string Number)
{
    public static CardStyle For(Edition edition, double cardSizeMm) => new(
        Scale: (float)(cardSizeMm / 60),
        Border: edition.Color,
        // Auf weißem Papier: kleine Schrift braucht 4,5:1, die große Nummer 3:1 (wie auf dem Ticket in der App).
        Name: PrintColors.EnsureContrast(edition.Color, PrintColors.Paper, 4.5, PrintColors.Ink),
        Number: PrintColors.EnsureContrast(edition.Color, PrintColors.Paper, 3, PrintColors.Ink));
}

/// <summary>
/// Wie eine Kartenseite auf eine Druckfläche kommt. <see cref="Bleed"/> ist der Anschnitt rund um die Schnittkante
/// (Rahmen und Hintergrund laufen hinein, der Inhalt bleibt an seiner Stelle), <see cref="Background"/> ein Bild unter
/// QR-Code, Rahmen und Text; dann liegen Code und Text auf einer hellen Fläche, damit sie lesbar und scanbar bleiben.
/// <see cref="FaceSize"/> ist die ganze Fläche samt Anschnitt in mm (nur mit Hintergrundbild nötig). Das Bild füllt die
/// Fläche innerhalb des Rahmens.
/// </summary>
public sealed record CardFaceOptions(float Bleed = 0, Image? Background = null, float FaceSize = 0)
{
    public static readonly CardFaceOptions None = new();
}

/// <summary>Vorder- und Rückseite einer Karte (SPEC 11), gemeinsam für das Karten-PDF und die Kartenbilder (SPEC 11.1).</summary>
public static class CardFaces
{
    public const string Muted = "#7D6A60";

    /// <summary>Vorderseite: QR-Code, darunter wie auf dem Ticket klein der Editionsname und groß die Nummer.</summary>
    public static void Front(IContainer cell, Edition edition, Card card, string url, CardStyle s, CardFaceOptions o)
    {
        var k = s.Scale;
        var panel = o.Background is not null;
        Framed(cell, s, o, PrintColors.Paper, content => content
                .Padding((panel ? 1.3f : 2.3f) * k, Unit.Millimetre)
                .Element(c => panel
                    ? c.AlignCenter().AlignMiddle().ScaleToFit()
                        .Background(Color.FromHex(PrintColors.Paper)).CornerRadius(2.5f * k, Unit.Millimetre).Padding(2.4f * k, Unit.Millimetre)
                    : c.AlignMiddle())
                .Column(column =>
                {
                    column.Item().AlignCenter().Width(32 * k, Unit.Millimetre).Height(32 * k, Unit.Millimetre).Svg(QrSvg.Render(url));
                    column.Item().PaddingTop(2 * k, Unit.Millimetre).Text(t =>
                    {
                        t.AlignCenter();
                        t.Span(edition.Name).Bold().FontSize(7 * k).LetterSpacing(0.04f).FontColor(Color.FromHex(s.Name));
                    });
                    column.Item().Text(t =>
                    {
                        t.AlignCenter();
                        t.Span(Pad(card.Number)).FontFamily(PdfFonts.Display).Black().FontSize(24 * k).LineHeight(0.95f)
                            .FontColor(Color.FromHex(s.Number));
                    });
                    column.Item().Text(t =>
                    {
                        t.AlignCenter();
                        t.Span("Ohrenzeuge").FontFamily(PdfFonts.Display).Black().FontSize(6.5f * k).LetterSpacing(0.06f)
                            .FontColor(Color.FromHex(Muted));
                    });
                }));
    }

    /// <summary>Rückseite: Jahr groß, Titel, Interpret, Werk mit Typ; getönt nach Jahrzehnt; Kürzel und Nummer klein in der Ecke.</summary>
    public static void Back(IContainer cell, Edition edition, Card card, CardStyle s, CardFaceOptions o)
    {
        var k = s.Scale;
        var tint = PrintColors.DecadeTint(card.PlayYear);
        var panel = o.Background is not null;
        // Auf einem Hintergrundbild liegt der Text auf der Jahrzehnt-Tönung, leicht durchscheinend.
        var panelColor = Color.FromHex("#E6" + tint[1..]);
        Framed(cell, s, o, tint, content => content.Padding(2.3f * k, Unit.Millimetre).Layers(inner =>
            {
                inner.PrimaryLayer().PaddingBottom(2.5f * k, Unit.Millimetre).ScaleToFit().AlignMiddle()
                    .Element(c => panel
                        ? c.AlignCenter().Background(panelColor).CornerRadius(2.5f * k, Unit.Millimetre).Padding(2.4f * k, Unit.Millimetre)
                        : c)
                    .Column(column =>
                    {
                        column.Item().Text(t =>
                        {
                            t.AlignCenter();
                            t.Span(card.PlayYear.ToString(CultureInfo.InvariantCulture))
                                .FontFamily(PdfFonts.Display).Black().FontSize(46 * k).LineHeight(0.9f);
                        });
                        column.Item().PaddingTop(1.2f * k, Unit.Millimetre).Text(t =>
                        {
                            t.AlignCenter();
                            t.Span(card.Title).Bold().FontSize(10 * k).LineHeight(1.1f);
                        });
                        column.Item().PaddingTop(0.6f * k, Unit.Millimetre).Text(t =>
                        {
                            t.AlignCenter();
                            t.Span(card.Artist).FontSize(8.5f * k).LineHeight(1.1f);
                        });
                        if (card.Work is { } work)
                        {
                            column.Item().PaddingTop(2.2f * k, Unit.Millimetre).Text(t =>
                            {
                                t.AlignCenter();
                                var kicker = string.Join(" · ", new[] { card.Type, WorkKickerYear(card) }
                                    .Where(p => !string.IsNullOrWhiteSpace(p)));
                                if (kicker.Length > 0)
                                    t.Line(kicker).FontSize(6.5f * k).LetterSpacing(0.04f).FontColor(Color.FromHex(Muted));
                                t.Span(work).Bold().FontSize(8.5f * k).LineHeight(1.1f);
                            });
                        }
                    });
                inner.Layer().AlignBottom().AlignRight()
                    .Element(c => panel ? c.Background(panelColor).CornerRadius(1.2f * k, Unit.Millimetre).PaddingHorizontal(1.2f * k, Unit.Millimetre) : c)
                    .Text(t => t.Span($"{edition.Code} {Pad(card.Number)}").FontFamily(PdfFonts.Display).Black().FontSize(7 * k)
                        .LetterSpacing(0.04f).FontColor(Color.FromHex(Muted)));
            }));
    }

    // Kleines Jahr über dem Werk, nur wenn es vom großen Spieljahr abweicht: das Songjahr, wenn die Edition mit dem
    // Werkjahr spielt, sonst das Werkjahr. Gleiche Regel wie OzEditions.revealYears im Frontend.
    internal static string? WorkKickerYear(Card card) =>
        card.PlayYear != card.Year ? $"Song {card.Year.ToString(CultureInfo.InvariantCulture)}"
        : card.WorkYear is { } work && work != card.PlayYear ? work.ToString(CultureInfo.InvariantCulture)
        : null;

    public static string Pad(int number) => number.ToString("0000", CultureInfo.InvariantCulture);

    /// <summary>
    /// Rahmen in der Editionsfarbe auf beiden Seiten, innen abgerundet. Im PDF ist er 1,1 mm breit (×Maßstab); mit
    /// Anschnitt reicht er durch den Anschnitt und 2,2 mm auf die Karte, damit er beim Schneiden nicht verschwindet.
    /// Die Innenfläche trägt die Farbe bzw. das Hintergrundbild, <paramref name="content"/> zeichnet darauf.
    /// </summary>
    private static void Framed(IContainer cell, CardStyle s, CardFaceOptions o, string fill, Action<IContainer> content)
    {
        var k = s.Scale;
        var inset = o.Bleed + (o.Bleed > 0 ? 2.2f : 1.1f) * k;
        var radius = 2.5f * k;
        cell.Background(Color.FromHex(s.Border)).Padding(inset, Unit.Millimetre).Layers(layers =>
        {
            var area = layers.Layer().CornerRadius(radius, Unit.Millimetre).Background(Color.FromHex(fill));
            if (o.Background is { } image)
                Cover(area, image, o.FaceSize - 2 * inset);
            content(layers.PrimaryLayer());
        });
    }

    // Bild randlos auf eine quadratische Fläche (Kantenlänge in mm), zugeschnitten wie CSS „cover“.
    private static void Cover(IContainer area, Image image, float size)
    {
        var (w, h) = (image.Size.Width, image.Size.Height);
        var scale = Math.Max(size / w, size / h);
        var (width, height) = (w * scale, h * scale);
        area.OffsetX((size - width) / 2, Unit.Millimetre).OffsetY((size - height) / 2, Unit.Millimetre)
            .Unconstrained().Width(width, Unit.Millimetre).Height(height, Unit.Millimetre).Image(image).FitUnproportionally();
    }
}
