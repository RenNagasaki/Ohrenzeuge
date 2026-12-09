using System.Globalization;

namespace Ohrenzeuge.Web.Print;

/// <summary>Farben für den Druck auf weißem Papier: Kontrast der Editionsfarbe und Tönung nach Jahrzehnt.</summary>
public static class PrintColors
{
    public const string Paper = "#FFFFFF";
    public const string Ink = "#2B1410";

    // Dezente Tönungen, beim Druck auf Weiß gut lesbar. Benachbarte Jahrzehnte unterscheiden sich im Farbton.
    private static readonly (int FromDecade, string Color)[] DecadeTints =
    [
        (0, "#EFE6D8"),      // vor 1950: Sepia
        (1950, "#E3EEF7"),   // Blau
        (1960, "#F8EBD6"),   // Orange
        (1970, "#EAF2DC"),   // Grün
        (1980, "#F6E1EE"),   // Pink
        (1990, "#E1F1EF"),   // Türkis
        (2000, "#F7F2D3"),   // Gelb
        (2010, "#E8E4F5"),   // Violett
        (2020, "#F8E2DE"),   // Koralle
    ];

    /// <summary>Hintergrund der Rückseite nach dem Jahrzehnt des Spieljahrs.</summary>
    public static string DecadeTint(int year) => DecadeTints.Last(t => year >= t.FromDecade).Color;

    /// <summary>
    /// Bringt eine Farbe auf mindestens <paramref name="minRatio"/> Kontrast zum Hintergrund, indem sie schrittweise
    /// zu Schwarz bzw. Weiß gemischt wird (wie ensureContrast im Frontend). Ungültige Farbe → <paramref name="fallback"/>.
    /// </summary>
    public static string EnsureContrast(string color, string background, double minRatio, string fallback)
    {
        if (!TryParse(color, out var rgb) || !TryParse(background, out var bg))
            return fallback;
        if (ContrastRatio(rgb, bg) >= minRatio)
            return ToHex(rgb);

        var target = Luminance(bg) < 0.18 ? 255.0 : 0.0;
        for (var step = 1; step <= 20; step++)
        {
            var t = step / 20.0;
            var mixed = (rgb.R + (target - rgb.R) * t, rgb.G + (target - rgb.G) * t, rgb.B + (target - rgb.B) * t);
            if (ContrastRatio(mixed, bg) >= minRatio)
                return ToHex(mixed);
        }

        return ToHex((target, target, target));
    }

    public static double ContrastRatio(string a, string b) =>
        TryParse(a, out var x) && TryParse(b, out var y) ? ContrastRatio(x, y) : 1;

    private static double ContrastRatio((double R, double G, double B) a, (double R, double G, double B) b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance((double R, double G, double B) c)
    {
        static double Channel(double v)
        {
            v /= 255;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    private static bool TryParse(string hex, out (double R, double G, double B) rgb)
    {
        rgb = default;
        if (hex is not { Length: 7 } || hex[0] != '#' || !int.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, null, out var v))
            return false;
        rgb = ((v >> 16) & 0xFF, (v >> 8) & 0xFF, v & 0xFF);
        return true;
    }

    private static string ToHex((double R, double G, double B) c) =>
        $"#{(int)Math.Round(c.R):X2}{(int)Math.Round(c.G):X2}{(int)Math.Round(c.B):X2}";
}
