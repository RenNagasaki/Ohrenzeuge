namespace Ohrenzeuge.Web.Print;

/// <summary>
/// Raster der Karten auf einem A4-Bogen (Maße in Millimetern, Ursprung oben links).
/// Das Raster steht horizontal mittig: Beim beidseitigen Druck über die lange Kante wird die Rückseite an der
/// senkrechten Mittelachse gespiegelt, gespiegelte Spalten landen dann genau hinter ihrer Vorderseite.
/// </summary>
public sealed record CardSheetLayout(double CardSize, int Columns, int Rows, double OriginX, double OriginY)
{
    public const double PageWidth = 210;
    public const double PageHeight = 297;

    /// <summary>Mindestrand rundum, damit Drucker ohne Randlos-Druck nichts abschneiden und Platz für Schnittmarken bleibt.</summary>
    public const double MinMargin = 8;

    public const double MinCardSize = 30;

    public int CardsPerSheet => Columns * Rows;

    public double GridWidth => Columns * CardSize;

    public double GridHeight => Rows * CardSize;

    /// <summary>So viele Karten wie möglich je Bogen; bei 60 mm sind das 3 × 4.</summary>
    public static CardSheetLayout For(double cardSize)
    {
        var columns = (int)Math.Floor((PageWidth - 2 * MinMargin) / cardSize);
        var rows = (int)Math.Floor((PageHeight - 2 * MinMargin) / cardSize);
        if (double.IsNaN(cardSize) || cardSize < MinCardSize || columns < 1 || rows < 1)
            throw new ArgumentOutOfRangeException(nameof(cardSize), cardSize,
                $"Die Kartengröße muss zwischen {MinCardSize} und {PageWidth - 2 * MinMargin} mm liegen.");

        return new CardSheetLayout(cardSize, columns, rows,
            (PageWidth - columns * cardSize) / 2, (PageHeight - rows * cardSize) / 2);
    }

    /// <summary>Spalte, in der die Karte mit diesem Platz auf dem Bogen steht. Rückseite: gespiegelt.</summary>
    public int ColumnOf(int slot, bool back) => back ? Columns - 1 - slot % Columns : slot % Columns;

    public int RowOf(int slot) => slot / Columns;

    /// <summary>Obere linke Ecke der Karte in mm.</summary>
    public (double X, double Y) Position(int slot, bool back) =>
        (OriginX + ColumnOf(slot, back) * CardSize, OriginY + RowOf(slot) * CardSize);
}
