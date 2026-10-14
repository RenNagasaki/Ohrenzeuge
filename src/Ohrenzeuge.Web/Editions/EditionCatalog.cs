using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Configuration;

namespace Ohrenzeuge.Web.Editions;

/// <summary>Lädt beim Erzeugen alle Editionen aus App:EditionsPath und schreibt Fehler ins Log.</summary>
public sealed class EditionCatalog : IEditionCatalog
{
    private readonly Dictionary<string, Edition> _bySlug;

    public EditionCatalog(IOptions<AppOptions> options, IHostEnvironment env, ILogger<EditionCatalog> logger)
    {
        var directory = ContentPaths.Resolve(env.ContentRootPath, options.Value.EditionsPath);
        var result = EditionLoader.LoadDirectory(directory);

        foreach (var error in result.Errors)
            logger.LogError("Edition: {Error}", error);
        foreach (var e in result.Editions)
            logger.LogInformation("Edition geladen: {Slug} ({Code}) mit {Count} Karten", e.Slug, e.Code, e.Cards.Count);
        if (result.Editions.Count == 0)
            logger.LogWarning("Keine Edition geladen. Ordner: {Directory}", directory);

        Editions = result.Editions;
        _bySlug = result.Editions.ToDictionary(e => e.Slug, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<Edition> Editions { get; }

    public Edition? Find(string slug) => _bySlug.GetValueOrDefault(slug);
}
