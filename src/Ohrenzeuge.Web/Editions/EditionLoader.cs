using System.Text.Json;
using System.Text.RegularExpressions;

namespace Ohrenzeuge.Web.Editions;

public sealed record EditionLoadResult(IReadOnlyList<Edition> Editions, IReadOnlyList<string> Errors)
{
    /// <summary>Hinweise ohne Fehler, z. B. eine eigene Edition, die eine Standard-Edition ersetzt.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Slugs der Editionen, die aus dem Ordner für eigene Editionen stammen.</summary>
    public IReadOnlySet<string> CustomSlugs { get; init; } = new HashSet<string>();
}

/// <summary>
/// Liest Editionsdateien und prüft sie (docs/SPEC.md, Abschnitt 4.2).
/// Eine fehlerhafte Edition wird komplett übersprungen, die anderen laden trotzdem.
/// Standard-Editionen (im Image) und eigene Editionen (je Server) werden zusammengeführt (SPEC 4.5).
/// </summary>
public static partial class EditionLoader
{
    private const int MaxErrorsPerFile = 20;
    private const int MinBonusText = 3;
    private const int MaxBonusText = 40;

    /// <summary>Vorsilbe der Quellnamen eigener Editionen in Meldungen („eigene/weihnachten.json“).</summary>
    public const string CustomSourcePrefix = "eigene/";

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
    public static EditionLoadResult LoadDirectory(string directory) => LoadDirectories(directory, null);

    /// <summary>
    /// Lädt die Standard-Editionen und, falls angegeben, die eigenen Editionen. Ein fehlender Standard-Ordner
    /// ist ein Fehler, ein fehlender Ordner für eigene Editionen nicht (dann gibt es eben keine).
    /// </summary>
    public static EditionLoadResult LoadDirectories(string standardDirectory, string? customDirectory)
    {
        var standardExists = Directory.Exists(standardDirectory);
        var standard = standardExists ? ReadDirectory(standardDirectory, "") : [];
        var custom = customDirectory is not null && Directory.Exists(customDirectory)
            ? ReadDirectory(customDirectory, CustomSourcePrefix)
            : [];

        var result = LoadMany(standard, custom);
        return standardExists
            ? result
            : result with { Errors = [$"Editionsordner nicht gefunden: {standardDirectory}", .. result.Errors] };
    }

    private static List<(string Source, string Json)> ReadDirectory(string directory, string prefix) =>
        Directory.GetFiles(directory, "*.json")
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(f => (prefix + Path.GetFileName(f), File.ReadAllText(f)))
            .ToList();

    /// <summary>Lädt mehrere Editionen aus (Quellname, JSON) und prüft Slug und Kürzel über alle hinweg.</summary>
    public static EditionLoadResult LoadMany(IEnumerable<(string Source, string Json)> sources) => LoadMany(sources, []);

    /// <summary>
    /// Wie <see cref="LoadMany(IEnumerable{ValueTuple{string, string}})"/>, dazu eigene Editionen: Gleicher slug wie eine
    /// Standard-Edition ersetzt diese (Warnung); gleicher code bei anderem slug oder ein slug, den schon eine eigene
    /// Edition belegt, ist ein Fehler, und die eigene Edition wird übersprungen.
    /// </summary>
    public static EditionLoadResult LoadMany(
        IEnumerable<(string Source, string Json)> standard, IEnumerable<(string Source, string Json)> custom)
    {
        var loaded = new List<LoadedEdition>();
        var errors = new List<string>();
        var warnings = new List<string>();

        var all = standard.Select(s => (s.Source, s.Json, Custom: false))
            .Concat(custom.Select(s => (s.Source, s.Json, Custom: true)));
        foreach (var (source, json, isCustom) in all)
        {
            var (edition, fileErrors) = Parse(json);
            var replace = -1;
            if (edition is not null)
            {
                var slugIndex = loaded.FindIndex(l => string.Equals(l.Edition.Slug, edition.Slug, StringComparison.OrdinalIgnoreCase));
                if (slugIndex >= 0 && isCustom && !loaded[slugIndex].Custom)
                    replace = slugIndex;
                else if (slugIndex >= 0)
                    fileErrors.Add($"slug \"{edition.Slug}\" ist bereits durch {loaded[slugIndex].Source} belegt.");

                // Die ersetzte Standard-Edition gibt ihren code frei.
                var codeOwner = loaded.Where((_, i) => i != replace).FirstOrDefault(l => l.Edition.Code == edition.Code);
                if (codeOwner is not null)
                    fileErrors.Add($"code \"{edition.Code}\" ist bereits durch {codeOwner.Source} belegt.");
            }

            if (edition is null || fileErrors.Count > 0)
            {
                errors.AddRange(fileErrors.Select(e => $"{source}: {e}"));
                errors.Add($"{source}: Edition wird übersprungen.");
                continue;
            }

            var entry = new LoadedEdition(edition, source, isCustom);
            if (replace >= 0)
            {
                warnings.Add($"{source}: ersetzt die Standard-Edition \"{edition.Slug}\" ({loaded[replace].Source}). " +
                             "Änderungen an ihr aus neuen Versionen des Images kommen hier nicht an.");
                loaded[replace] = entry;
            }
            else
            {
                loaded.Add(entry);
            }
        }

        return new(loaded.Select(l => l.Edition).ToArray(), errors)
        {
            Warnings = warnings,
            CustomSlugs = loaded.Where(l => l.Custom).Select(l => l.Edition.Slug).ToHashSet(StringComparer.OrdinalIgnoreCase),
        };
    }

    private sealed record LoadedEdition(Edition Edition, string Source, bool Custom);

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

        // Wird in Sätze eingesetzt („Ich kenne …“), deshalb kurz und einzeilig.
        var bonusText = Edition.DefaultBonusText;
        if (raw.BonusText is not null)
        {
            var text = raw.BonusText.Trim();
            if (text.Length is < MinBonusText or > MaxBonusText || text.Any(char.IsControl))
                errors.Add($"bonusText \"{raw.BonusText}\" ist ungültig ({MinBonusText} bis {MaxBonusText} Zeichen, ohne Zeilenumbruch).");
            else
                bonusText = text;
        }

        var cards = new List<Card>();
        if (raw.Cards is null || raw.Cards.Count == 0)
        {
            errors.Add("Die Edition enthält keine Karten (\"cards\").");
        }
        else
        {
            var seen = new HashSet<int>();
            var audioFiles = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var cardErrors = new List<string>();
            for (var i = 0; i < raw.Cards.Count; i++)
            {
                var card = ParseCard(raw.Cards[i], i, seen, cardErrors, yearFromWork);
                if (card is null) continue;
                if (card.Audio is not null && !audioFiles.TryAdd(card.Audio, card.Number))
                {
                    cardErrors.Add($"Karte {card.Number}: audio \"{card.Audio}\" nutzt schon Karte {audioFiles[card.Audio]}.");
                    continue;
                }
                cards.Add(card);
            }

            errors.AddRange(cardErrors.Take(MaxErrorsPerFile));
            if (cardErrors.Count > MaxErrorsPerFile)
                errors.Add($"… und {cardErrors.Count - MaxErrorsPerFile} weitere Kartenfehler.");
        }

        if (errors.Count > 0) return (null, errors);

        var edition = new Edition(
            raw.Slug!, raw.Code!, raw.Name!.Trim(), NullIfBlank(raw.Description), raw.Color!.ToUpperInvariant(),
            cards.OrderBy(c => c.Number).ToArray(), bonusText);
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

        var audio = NullIfBlank(raw.Audio);
        if (audio is not null && !IsAudioPath(audio))
        {
            errors.Add($"{where}: audio \"{audio}\" ist ungültig (erwartet ein relativer Pfad zu einer .mp3, ohne \"..\" und ohne \"\\\").");
            return null;
        }

        var youtube = NullIfBlank(raw.YouTube);
        string? youtubeId = null;
        if (youtube is not null && (youtubeId = YouTubeVideo.ParseId(youtube)) is null)
        {
            errors.Add($"{where}: youtube \"{youtube}\" ist kein YouTube-Video (erwartet https://www.youtube.com/watch?v=… oder die Video-ID).");
            return null;
        }

        var spotify = NullIfBlank(raw.Spotify);
        string? spotifyId = null;
        if (spotify is not null && (spotifyId = SpotifyTrack.ParseId(spotify)) is null)
        {
            errors.Add($"{where}: spotify \"{spotify}\" ist kein Spotify-Track (erwartet https://open.spotify.com/track/… oder die Track-ID).");
            return null;
        }

        return new Card(
            number, raw.Title!.Trim(), raw.Artist!.Trim(), raw.Year!.Value,
            NullIfBlank(raw.Work), NullIfBlank(raw.Type), raw.WorkYear, raw.Cast ?? false, NullIfBlank(raw.AppleId),
            workImage, yearFromWork, audio, youtubeId, spotifyId);
    }

    /// <summary>
    /// Relativer Pfad unter dem Musikordner der Edition (SPEC 18.3): Schrägstrich als Trenner, kein Laufwerk, kein
    /// führender Schrägstrich, kein „..“-Abschnitt, Endung .mp3. Der Dateiname geht nie an ein Gerät.
    /// </summary>
    public static bool IsAudioPath(string path) =>
        path.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase)
        && !path.Contains('\\')&& !path.Contains(':') && !path.StartsWith('/')
        && path.Split('/').All(part => part.Length > 0 && part != "." && part != "..");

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
        public string? BonusText { get; set; }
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
        public string? Audio { get; set; }
        public string? YouTube { get; set; }
        public string? Spotify { get; set; }
    }
}
