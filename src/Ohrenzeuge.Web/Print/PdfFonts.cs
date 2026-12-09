using QuestPDF.Drawing;

namespace Ohrenzeuge.Web.Print;

/// <summary>
/// Die Schriften des Frontends (SIL Open Font License, Lizenztexte daneben in Print/Fonts) als eingebettete
/// Ressourcen. Keine Systemschriften: Der Container hat keine, und das PDF soll überall gleich aussehen.
/// </summary>
public static class PdfFonts
{
    public const string Text = "Atkinson Hyperlegible";
    public const string Display = "Big Shoulders Display";

    private static readonly Lazy<bool> Registered = new(() =>
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        QuestPDF.Settings.UseSystemFonts = false;
        // Zeichen, die die Schriften nicht kennen (z. B. Japanisch in einer späteren Edition), erscheinen als
        // Ersatzzeichen statt das ganze PDF scheitern zu lassen.
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;

        var assembly = typeof(PdfFonts).Assembly;
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            FontManager.RegisterFontFromStream(stream);
        }

        return true;
    });

    /// <summary>Einmalig vor dem ersten PDF: Lizenz setzen und Schriften registrieren.</summary>
    public static void EnsureRegistered() => _ = Registered.Value;
}
