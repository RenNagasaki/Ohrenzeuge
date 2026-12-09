using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Configuration;
using Ohrenzeuge.Web.Editions;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Ohrenzeuge.Web.Print;

/// <summary>
/// Druckfertiges Karten-PDF (SPEC 11): abwechselnd ein Bogen Vorderseiten und ein Bogen Rückseiten für den
/// beidseitigen Druck über die lange Kante. Die Kartenseiten selbst zeichnet <see cref="CardFaces"/>.
/// </summary>
public sealed class CardPdfRenderer(IOptions<AppOptions> options) : ICardPdfRenderer
{
    private const string Muted = CardFaces.Muted;
    private const string CropMarkColor = "#8C8C8C";

    public byte[] Render(CardPrintRequest request)
    {
        PdfFonts.EnsureRegistered();
        var layout = CardSheetLayout.For(options.Value.CardSizeMm);
        var edition = request.Edition;
        var style = CardStyle.For(edition, layout.CardSize);
        var cropMarks = CropMarksSvg(layout);

        return Document.Create(doc =>
        {
            if (request.IncludeRules)
            {
                doc.Page(page => RulesPage(page, edition, request.BaseUrl));
                // Leere Rückseite, damit die Kartenbögen beim beidseitigen Druck wieder vorn beginnen.
                doc.Page(page => page.Size(PageSizes.A4));
            }

            foreach (var sheet in request.Cards.Chunk(layout.CardsPerSheet))
            {
                doc.Page(page => Sheet(page, layout, cropMarks, sheet, back: false,
                    (x, card) => CardFaces.Front(x, edition, card, CardLink.For(request.BaseUrl, edition.Slug, card.Number), style, CardFaceOptions.None)));
                doc.Page(page => Sheet(page, layout, cropMarks, sheet, back: true,
                    (x, card) => CardFaces.Back(x, edition, card, style, CardFaceOptions.None)));
            }
        })
        .WithMetadata(new DocumentMetadata { Title = $"Ohrenzeuge – {edition.Name}", Author = "Ohrenzeuge", Creator = "Ohrenzeuge" })
        .GeneratePdf();
    }

    private static void Sheet(PageDescriptor page, CardSheetLayout layout, string cropMarks, Card[] cards, bool back,
        Action<IContainer, Card> drawCard)
    {
        var size = (float)layout.CardSize;
        page.Size(PageSizes.A4);
        page.Margin(0);
        page.PageColor(Colors.White);
        page.DefaultTextStyle(x => x.FontFamily(PdfFonts.Text).FontColor(PrintColors.Ink));
        page.Background().Svg(cropMarks);
        page.Content()
            .PaddingLeft((float)layout.OriginX, Unit.Millimetre)
            .PaddingTop((float)layout.OriginY, Unit.Millimetre)
            .Column(column =>
            {
                for (var r = 0; r < layout.Rows && r * layout.Columns < cards.Length; r++)
                {
                    var rowIndex = r;
                    column.Item().Height(size, Unit.Millimetre).Row(row =>
                    {
                        // Rückseite gespiegelt: In Spalte c steht die Karte, deren Vorderseite in Spalte (n - 1 - c) steht.
                        for (var c = 0; c < layout.Columns; c++)
                        {
                            var slot = rowIndex * layout.Columns + (back ? layout.Columns - 1 - c : c);
                            var cell = row.ConstantItem(size, Unit.Millimetre).Height(size, Unit.Millimetre);
                            if (slot < cards.Length)
                                drawCard(cell, cards[slot]);
                        }
                    });
                }
            });
    }

    private static void RulesPage(PageDescriptor page, Edition edition, string baseUrl)
    {
        page.Size(PageSizes.A4);
        page.Margin(22, Unit.Millimetre);
        page.DefaultTextStyle(x => x.FontFamily(PdfFonts.Text).FontSize(11.5f).LineHeight(1.35f).FontColor(PrintColors.Ink));
        page.Content().Column(column =>
        {
            column.Spacing(9);
            column.Item().Text(t =>
            {
                t.Span("Ohrenzeuge").FontFamily(PdfFonts.Display).Black().FontSize(40);
                t.Span("  Spielregeln").FontFamily(PdfFonts.Display).Black().FontSize(22).FontColor(Color.FromHex(Muted));
            });
            column.Item().Text(t =>
            {
                t.Span("Edition: ").Bold();
                t.Span(edition.Name);
            });
            column.Item().PaddingTop(6).Text("Ziel").Bold().FontSize(14);
            column.Item().Text("Hört gut zu und legt jeden Song an die richtige Stelle eurer Zeitleiste. Wer zuerst 10 Karten in der richtigen Reihenfolge vor sich liegen hat, gewinnt.");
            column.Item().PaddingTop(6).Text("Vorbereitung").Bold().FontSize(14);
            Bullets(column,
                "Mischt die Karten und legt sie als Stapel mit dem QR-Code nach oben in die Mitte.",
                "Jede Person zieht eine Karte und legt sie mit dem Jahr nach oben vor sich. Das ist der Anfang der eigenen Zeitleiste.",
                $"Ein Handy oder ein PC öffnet die App: {baseUrl}");
            column.Item().PaddingTop(6).Text("Ein Zug").Bold().FontSize(14);
            Bullets(column,
                "Wer dran ist, zieht die oberste Karte und scannt den QR-Code (oder tippt die Nummer ein). Die Rückseite bleibt verdeckt.",
                "Der Song läuft. Die Person legt die Karte dorthin, wo sie das Jahr vermutet: vor, zwischen oder hinter die Karten ihrer Zeitleiste.",
                "Dann wird aufgedeckt (Karte umdrehen oder „Auflösen“ in der App). Liegt sie richtig, bleibt sie liegen, sonst kommt sie aus dem Spiel.",
                "Haben zwei Karten dasselbe Jahr, ist jede Reihenfolge der beiden richtig.");
            column.Item().PaddingTop(6).Text("Für Fortgeschrittene").Bold().FontSize(14);
            Bullets(column,
                "Wer zusätzlich Titel und Interpret (oder den Film bzw. die Serie) nennt, darf eine Bonuskarte ziehen und direkt mit dem Jahr nach oben in die eigene Zeitleiste legen.",
                "Die anderen dürfen widersprechen und die Karte selbst einordnen. Wer richtig liegt, bekommt sie.");
            column.Item().PaddingTop(10).Text("Drucken: beidseitig mit Wenden an der langen Kante, in Originalgröße (100 %, nicht „An Seite anpassen“). Diese Seite hat eine leere Rückseite. Danach an den Schnittmarken schneiden.")
                .FontSize(9.5f).FontColor(Color.FromHex(Muted));
        });
    }

    private static void Bullets(ColumnDescriptor column, params string[] items)
    {
        foreach (var item in items)
        {
            column.Item().Row(row =>
            {
                row.ConstantItem(14).Text("•");
                row.RelativeItem().Text(item);
            });
        }
    }

    /// <summary>Kurze Schnittmarken im Rand, in Verlängerung jeder Schnittlinie.</summary>
    internal static string CropMarksSvg(CardSheetLayout layout)
    {
        const double gap = 1.5;
        var length = Math.Min(6, Math.Min(layout.OriginX, layout.OriginY) - gap - 1);
        var lines = new StringBuilder();
        if (length > 0.5)
        {
            var (left, top) = (layout.OriginX, layout.OriginY);
            var (right, bottom) = (left + layout.GridWidth, top + layout.GridHeight);
            for (var c = 0; c <= layout.Columns; c++)
            {
                var x = left + c * layout.CardSize;
                Line(lines, x, top - gap - length, x, top - gap);
                Line(lines, x, bottom + gap, x, bottom + gap + length);
            }

            for (var r = 0; r <= layout.Rows; r++)
            {
                var y = top + r * layout.CardSize;
                Line(lines, left - gap - length, y, left - gap, y);
                Line(lines, right + gap, y, right + gap + length, y);
            }
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {CardSheetLayout.PageWidth} {CardSheetLayout.PageHeight}"><path stroke="{CropMarkColor}" stroke-width="0.15" fill="none" d="{lines}"/></svg>""");
    }

    private static void Line(StringBuilder path, double x1, double y1, double x2, double y2) =>
        path.Append(CultureInfo.InvariantCulture, $"M{x1:0.###} {y1:0.###}L{x2:0.###} {y2:0.###}");

}
