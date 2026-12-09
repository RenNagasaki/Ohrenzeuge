using System.Globalization;
using System.Text;
using Ohrenzeuge.Web.Editions;

namespace Ohrenzeuge.Web.WorkImages;

/// <summary>
/// Ein Werk (Film, Serie, Spiel …), für das ein Titelbild gebraucht wird. Mehrere Karten, auch aus verschiedenen
/// Editionen, teilen sich ein Werk und damit ein Bild. ManualUrl: workImage aus der Editionsdatei.
/// </summary>
public sealed record WorkRef(string Key, string Work, string? Type, int? Year, string? ManualUrl = null)
{
    /// <summary>
    /// Dateiname ohne Endung, z. B. "film-die-verurteilten-1994". Nur Kleinbuchstaben, Ziffern und Bindestriche,
    /// damit er auf jedem Dateisystem und in jeder URL funktioniert.
    /// </summary>
    public static string KeyFor(string work, string? type, int? year)
    {
        var raw = string.Join(' ', new[] { type, work, year?.ToString(CultureInfo.InvariantCulture) }.Where(s => !string.IsNullOrWhiteSpace(s)));
        var sb = new StringBuilder();
        foreach (var c in raw.Replace("ß", "ss").Normalize(NormalizationForm.FormD).ToLowerInvariant())
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9') sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }

        var key = sb.ToString().Trim('-');
        return key.Length > 100 ? key[..100].TrimEnd('-') : key;
    }

    public static string KeyFor(Card card) => KeyFor(card.Work!, card.Type, card.WorkYear);

    /// <summary>Alle Werke der Editionen, je Schlüssel einmal. Die erste Karte mit workImage liefert die Adresse.</summary>
    public static IReadOnlyList<WorkRef> Collect(IEnumerable<Edition> editions) =>
        editions.SelectMany(e => e.Cards)
            .Where(c => c.Work is not null)
            .GroupBy(KeyFor)
            .Select(g =>
            {
                var first = g.First();
                return new WorkRef(g.Key, first.Work!, first.Type, first.WorkYear, g.Select(c => c.WorkImage).FirstOrDefault(u => u is not null));
            })
            .ToArray();
}
