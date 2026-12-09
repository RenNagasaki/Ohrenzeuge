using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Configuration;
using Ohrenzeuge.Web.Editions;

namespace Ohrenzeuge.Web.Audio;

public sealed record CoverFile(string Path, string ContentType);

/// <summary>Ergebnis von „Cover aus den MP3-Dateien übernehmen“ (SPEC 18.7).</summary>
public sealed record CoverExtractResult(int Extracted, int Existing, int NoPicture, int Failed);

/// <summary>Cover der Karten mit eigener Musikdatei (SPEC 18.7). Das Apple-Cover holt das Gerät selbst.</summary>
public interface ICoverStore
{
    /// <summary>Bild neben der MP3, sonst aus den Tags übernommen; <c>null</c> = keins (dann ggf. Apple).</summary>
    CoverFile? Find(string slug, int card);

    /// <summary>Übernimmt eingebettete Bilder für alle Karten mit Datei, aber ohne Cover. Vorhandene bleiben.</summary>
    Task<CoverExtractResult> ExtractAsync(Edition edition, CancellationToken ct);
}

/// <summary>
/// Übernommene Cover liegen unter <c>{App:DataPath}/covers/{slug}/{card}.{jpg|png}</c>, weil der Musikordner
/// schreibgeschützt eingebunden ist. Welche es gibt, steht im Speicher (beim Start eingelesen, beim Übernehmen ergänzt).
/// </summary>
public sealed class CoverStore : ICoverStore
{
    private readonly IAudioLibrary _library;
    private readonly ILogger<CoverStore> _logger;
    private readonly string _directory;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private volatile Dictionary<(string Slug, int Card), string> _extracted;

    public CoverStore(IAudioLibrary library, IOptions<AppOptions> options, IHostEnvironment env, ILogger<CoverStore> logger)
    {
        _library = library;
        _logger = logger;
        _directory = Path.Combine(ContentPaths.Resolve(env.ContentRootPath, options.Value.DataPath), "covers");
        _extracted = ScanExtracted(_directory);
    }

    public CoverFile? Find(string slug, int card)
    {
        if (_library.Find(slug, card) is not { } track)
            return null;
        var path = track.SidecarCover ?? _extracted.GetValueOrDefault((slug.ToLowerInvariant(), card));
        return path is null ? null : new CoverFile(path, ContentTypeOf(path));
    }

    public async Task<CoverExtractResult> ExtractAsync(Edition edition, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            int extracted = 0, existing = 0, noPicture = 0, failed = 0;
            var added = new Dictionary<(string, int), string>(_extracted);
            foreach (var card in edition.Cards)
            {
                ct.ThrowIfCancellationRequested();
                if (_library.Find(edition.Slug, card.Number) is not { } track) continue;
                if (track.SidecarCover is not null || added.ContainsKey((edition.Slug, card.Number)))
                {
                    existing++;
                    continue;
                }
                if (!track.HasPicture)
                {
                    noPicture++;
                    continue;
                }

                try
                {
                    if (Mp3Inspector.ExtractPicture(track.FullPath) is not { } picture)
                    {
                        noPicture++;
                        continue;
                    }
                    var folder = Path.Combine(_directory, edition.Slug);
                    Directory.CreateDirectory(folder);
                    var target = Path.Combine(folder, card.Number + picture.Extension);
                    var temp = target + ".tmp";
                    await File.WriteAllBytesAsync(temp, picture.Data, ct);
                    File.Move(temp, target, overwrite: true);
                    added[(edition.Slug, card.Number)] = target;
                    extracted++;
                }
                catch (IOException ex)
                {
                    _logger.LogWarning(ex, "Cover für {Code}-{Card:0000} ließ sich nicht übernehmen", edition.Code, card.Number);
                    failed++;
                }
            }

            _extracted = added;
            _logger.LogInformation("Cover {Slug}: {Extracted} übernommen, {Existing} schon vorhanden, {NoPicture} ohne Bild, {Failed} Fehler",
                edition.Slug, extracted, existing, noPicture, failed);
            return new CoverExtractResult(extracted, existing, noPicture, failed);
        }
        finally
        {
            _lock.Release();
        }
    }

    private static Dictionary<(string, int), string> ScanExtracted(string directory)
    {
        var result = new Dictionary<(string, int), string>();
        if (!Directory.Exists(directory)) return result;
        foreach (var folder in Directory.GetDirectories(directory))
        {
            var slug = Path.GetFileName(folder).ToLowerInvariant();
            foreach (var file in Directory.GetFiles(folder))
            {
                var ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext is ".jpg" or ".png" && int.TryParse(Path.GetFileNameWithoutExtension(file), out var card))
                    result.TryAdd((slug, card), file);
            }
        }
        return result;
    }

    private static string ContentTypeOf(string path) =>
        Path.GetExtension(path).ToLowerInvariant() == ".png" ? "image/png" : "image/jpeg";
}
