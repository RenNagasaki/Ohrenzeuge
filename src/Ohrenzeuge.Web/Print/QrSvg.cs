using System.Text;
using QRCoder;

namespace Ohrenzeuge.Web.Print;

/// <summary>QR-Code als SVG (Vektor, scharf in jeder Druckgröße).</summary>
public static class QrSvg
{
    // QRCoder legt eine Ruhezone von 4 Modulen um den Code; auf der Karte sorgt das Layout für den Weißraum.
    private const int QuietZone = 4;

    /// <summary>Ein quadratisches SVG; alle dunklen Module als ein Pfad.</summary>
    public static string Render(string text, string color = PrintColors.Ink)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var matrix = data.ModuleMatrix;
        var size = matrix.Count - 2 * QuietZone;

        var path = new StringBuilder();
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                if (matrix[y + QuietZone][x + QuietZone])
                    path.Append('M').Append(x).Append(' ').Append(y).Append("h1v1h-1z");
            }
        }

        return $"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {size} {size}" shape-rendering="crispEdges"><path fill="{color}" d="{path}"/></svg>""";
    }
}
