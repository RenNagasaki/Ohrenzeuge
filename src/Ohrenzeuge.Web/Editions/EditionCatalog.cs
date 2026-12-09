using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Configuration;

namespace Ohrenzeuge.Web.Editions;

/// <summary>Lädt beim Erzeugen die Editionen aus App:EditionsPath und App:CustomEditionsPath und schreibt Fehler ins Log.</summary>
public sealed class EditionCatalog : IEditionCatalog
{
    private readonly Dictionary<string, Edition> _bySlug;

    public EditionCatalog(IOptions<AppOptions> options, IHostEnvironment env, ILogger<EditionCatalog> logger)
    {
        var directory = ContentPaths.Resolve(env.ContentRootPath, options.Value.EditionsPath);
        var customDirectory = string.IsNullOrWhiteSpace(options.Value.CustomEditionsPath)
            ? null
            : ContentPaths.Resolve(env.ContentRootPath, options.Value.CustomEditionsPath);
        if (customDirectory is not null && !Directory.Exists(customDirectory))
            logger.LogInformation("Kein Ordner für eigene Editionen ({Directory}), es gelten nur die Standard-Editionen", customDirectory);

        var result = EditionLoader.LoadDirectories(directory, customDirectory);

        foreach (var error in result.Errors)
            logger.LogError("Edition: {Error}", error);
        foreach (var warning in result.Warnings)
            logger.LogWarning("Edition: {Warning}", warning);
        foreach (var e in result.Editions)
            logger.LogInformation("Edition geladen: {Slug} ({Code}) mit {Count} Karten{Origin}",
                e.Slug, e.Code, e.Cards.Count, result.CustomSlugs.Contains(e.Slug) ? " (eigene)" : "");
        if (result.Editions.Count == 0)
            logger.LogWarning("Keine Edition geladen. Ordner: {Directory}, eigene: {Custom}", directory, customDirectory ?? "(keiner)");

        Editions = result.Editions;
        _bySlug = result.Editions.ToDictionary(e => e.Slug, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<Edition> Editions { get; }

    public Edition? Find(string slug) => _bySlug.GetValueOrDefault(slug);
}
