using System.Text.Json;
using System.Text.RegularExpressions;

namespace Ohrenzeuge.Web.Editions;

public sealed record EditionLoadResult(IReadOnlyList<Edition> Editions, IReadOnlyList<string> Errors);

/// <summary>
/// Liest Editionsdateien und prüft sie (docs/SPEC.md, Abschnitt 4.2).
/// Eine fehlerhafte Edition wird komplett übersprungen, die anderen laden trotzdem.
/// </summary>
public static partial class EditionLoader
{
    private const int MaxErrorsPerFile = 20;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex SlugPattern();

    [GeneratedRegex("^[A-Z]{2,3}$")]
    private static partial Regex CodePattern();

    [GeneratedRegex("^#([0-9A-Fa-f]{3}|[0-9A-Fa-f]{6})$")]
    private static partial Regex ColorPattern();

    /// <summary>Lädt alle *.json eines Ordners in Dateinamen-Reihenfolge.</summary>
    public static EditionLoadResult LoadDirectory(string directory)
    {
        if (!Directory.Exists(directory))
            return new([], [$"Editionsordner nicht gefunden: {directory}"]);

        var files = Directory.GetFiles(directory, "*.json").Order(StringComparer.OrdinalIgnoreCase);
        return LoadMany(files.Select(f => (Path.GetFileName(f), File.ReadAllText(f))));
    }

    /// <summary>Lädt mehrere Editionen aus (Quellname, JSON) und prüft Slug und Kürzel über alle hinweg.</summary>
    public static EditionLoadResult LoadMany(IEnumerable<(string Source, string Json)> sources)
    {
        var editions = new List<Edition>();
        var errors = new List<string>();
        var slugOwner = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var codeOwner = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var (source, json) in sources)
        {
            var (edition, fileErrors) = Parse(json);
            if (edition is not null)
            {
                if (slugOwner.TryGetValue(edition.Slug, out var other))
                    fileErrors.Add($"slug \"{edition.Slug}\" ist bereits durch {other} belegt.");
                if (codeOwner.TryGetValue(edition.Code, out other))
                    fileErrors.Add($"code \"{edition.Code}\" ist bereits durch {other} belegt.");
            }

            if (edition is null || fileErrors.Count > 0)
            {
                errors.AddRange(fileErrors.Select(e => $"{source}: {e}"));
                errors.Add($"{source}: Edition wird übersprungen.");
                continue;
            }

            slugOwner[edition.Slug] = source;
            codeOwner[edition.Code] = source;
            editions.Add(edition);
        }

        return new(editions, errors);
    }

    /// <summary>Liest und prüft eine einzelne Edition. Liefert die Edition nur, wenn keine Fehler auftraten.</summary>
    public static (Edition? Edition, List<string> Errors) Parse(string json)
    {
        var errors = new List<string>();
        RawEdition? raw;
        try
        {
            raw = JsonSerializer.Deserialize<RawEdition>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            errors.Add($"ungültiges JSON ({ex.Message})");
            return (null, errors);
        }

        if (raw is null)
        {
            errors.Add("Datei ist leer.");
            return (null, errors);
        }

        if (string.IsNullOrWhiteSpace(raw.Slug))
            errors.Add("Pflichtfeld \"slug\" fehlt.");
        else if (!SlugPattern().IsMatch(raw.Slug))
            errors.Add($"slug \"{raw.Slug}\" ist ungültig (nur Kleinbuchstaben, Ziffern und Bindestriche).");

        if (string.IsNullOrWhiteSpace(raw.Code))
            errors.Add("Pflichtfeld \"code\" fehlt.");
        else if (!CodePattern().IsMatch(raw.Code))
            errors.Add($"code \"{raw.Code}\" ist ungültig (2 bis 3 Großbuchstaben).");

        if (string.IsNullOrWhiteSpace(raw.Name))
            errors.Add("Pflichtfeld \"name\" fehlt.");

        if (string.IsNullOrWhiteSpace(raw.Color))
            errors.Add("Pflichtfeld \"color\" fehlt.");
        else if (!ColorPattern().IsMatch(raw.Color))
            errors.Add($"color \"{raw.Color}\" ist keine gültige Farbe (erwartet #RRGGBB).");

        var yearFromWork = false;
        switch (raw.YearFrom?.Trim())
        {
            case null or "" or "song":
                break;
            case "work":
                yearFromWork = true;
                break;
            default:
                errors.Add($"yearFrom \"{raw.YearFrom}\" ist ungültig (erwartet \"song\" oder \"work\").");
                break;
        }

        var cards = new List<Card>();
        if (raw.Cards is null || raw.Cards.Count == 0)
        {
            errors.Add("Die Edition enthält keine Karten (\"cards\").");
        }
        else
        {
            var seen = new HashSet<int>();
            var cardErrors = new List<string>();
            for (var i = 0; i < raw.Cards.Count; i++)
            {
                var card = ParseCard(raw.Cards[i], i, seen, cardErrors, yearFromWork);
                if (card is not null) cards.Add(card);
            }

            errors.AddRange(cardErrors.Take(MaxErrorsPerFile));
            if (cardErrors.Count > MaxErrorsPerFile)
                errors.Add($"… und {cardErrors.Count - MaxErrorsPerFile} weitere Kartenfehler.");
        }

        if (errors.Count > 0) return (null, errors);

        var edition = new Edition(
            raw.Slug!, raw.Code!, raw.Name!.Trim(), NullIfBlank(raw.Description), raw.Color!.ToUpperInvariant(),
            cards.OrderBy(c => c.Number).ToArray());
        return (edition, errors);
    }

    private static Card? ParseCard(RawCard? raw, int index, HashSet<int> seen, List<string> errors, bool yearFromWork)
    {
        var where = raw?.Card is { } n ? $"Karte {n}" : $"Eintrag {index + 1} in \"cards\"";
        if (raw is null)
        {
            errors.Add($"{where}: leerer Eintrag.");
            return null;
        }

        var missing = new List<string>();
        if (raw.Card is null) missing.Add("card");
        if (string.IsNullOrWhiteSpace(raw.Title)) missing.Add("title");
        if (string.IsNullOrWhiteSpace(raw.Artist)) missing.Add("artist");
        if (raw.Year is null) missing.Add("year");
        if (yearFromWork && raw.WorkYear is null) missing.Add("workYear, weil yearFrom = work");
        if (missing.Count > 0)
        {
            errors.Add($"{where}: Pflichtfeld fehlt ({string.Join(", ", missing)}).");
            return null;
        }

        var number = raw.Card!.Value;
        if (number <= 0)
        {
            errors.Add($"{where}: Kartennummer muss größer als 0 sein.");
            return null;
        }

        if (!seen.Add(number))
        {
            errors.Add($"Kartennummer {number} ist doppelt vergeben.");
            return null;
        }

        var workImage = NullIfBlank(raw.WorkImage);
        if (workImage is not null && !IsHttpsUrl(workImage))
        {
            errors.Add($"{where}: workImage \"{workImage}\" ist keine gültige Bildadresse (erwartet https://…).");
            return null;
        }

        return new Card(
            number, raw.Title!.Trim(), raw.Artist!.Trim(), raw.Year!.Value,
            NullIfBlank(raw.Work), NullIfBlank(raw.Type), raw.WorkYear, raw.Cast ?? false, NullIfBlank(raw.AppleId),
            workImage, yearFromWork);
    }

    // Nur https: Die App läuft hinter einem Reverse Proxy per HTTPS, http-Bilder blockiert der Browser als Mixed Content.
    private static bool IsHttpsUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host.Length > 0;

    private static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    // Rohformat: alles nullable, damit fehlende Pflichtfelder erkannt statt mit 0 gefüllt werden.
    private sealed class RawEdition
    {
        public string? Slug { get; set; }
        public string? Code { get; set; }
        public string? Name { get; set; }
        public string? Description { get; set; }
        public string? Color { get; set; }
        public string? YearFrom { get; set; }
        public List<RawCard?>? Cards { get; set; }
    }

    private sealed class RawCard
    {
        public int? Card { get; set; }
        public string? Title { get; set; }
        public string? Artist { get; set; }
        public int? Year { get; set; }
        public string? Work { get; set; }
        public string? Type { get; set; }
        public int? WorkYear { get; set; }
        public bool? Cast { get; set; }
        public string? AppleId { get; set; }
        public string? WorkImage { get; set; }
    }
}
