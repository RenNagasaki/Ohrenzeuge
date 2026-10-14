using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Configuration;

namespace Ohrenzeuge.Web.WorkImages;

/// <summary>Abgelegte Titelbilder der Werke.</summary>
public interface IWorkImageStore
{
    /// <summary>Ordner mit den Bilddateien (wird unter <see cref="FileWorkImageStore.RequestPath"/> ausgeliefert).</summary>
    string FilesDirectory { get; }

    bool Has(string key);

    /// <summary>Relative Adresse für das Frontend, mit Version gegen veraltete Caches; null ohne Bild.</summary>
    string? GetUrl(string key);

    /// <summary>Adresse, von der das Bild geladen wurde; null bei unbekannter Herkunft (z. B. von Hand abgelegt).</summary>
    string? GetSource(string key);

    Task SaveAsync(string key, byte[] data, string contentType, string sourceUrl, CancellationToken ct = default);
}

/// <summary>
/// Legt Bilder als {key}.{ext} unter {App:DataPath}/work-images/files ab und merkt sich die Herkunft in
/// work-images/sources.json (außerhalb des ausgelieferten Ordners). Von Hand abgelegte Dateien mit passendem
/// Namen zählen ebenfalls; sie werden beim Start erkannt.
/// </summary>
public sealed class FileWorkImageStore : IWorkImageStore
{
    public const string RequestPath = "/work-images";

    private static readonly Dictionary<string, string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/webp"] = ".webp",
        ["image/gif"] = ".gif",
    };

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly ConcurrentDictionary<string, string> _files = new();     // key → Dateiname
    private readonly ConcurrentDictionary<string, string> _sources;           // key → Herkunft
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly string _sourcesFile;

    public FileWorkImageStore(IOptions<AppOptions> options, IHostEnvironment env, ILogger<FileWorkImageStore> logger)
        : this(Path.Combine(ContentPaths.Resolve(env.ContentRootPath, options.Value.DataPath), "work-images"), logger)
    {
    }

    public FileWorkImageStore(string rootDirectory, ILogger<FileWorkImageStore> logger)
    {
        FilesDirectory = Path.Combine(rootDirectory, "files");
        _sourcesFile = Path.Combine(rootDirectory, "sources.json");
        Directory.CreateDirectory(FilesDirectory);

        foreach (var path in Directory.EnumerateFiles(FilesDirectory))
        {
            if (Extensions.ContainsValue(Path.GetExtension(path).ToLowerInvariant()))
                _files[Path.GetFileNameWithoutExtension(path)] = Path.GetFileName(path);
        }

        _sources = new(LoadSources(logger));
    }

    public string FilesDirectory { get; }

    public bool Has(string key) => _files.ContainsKey(key);

    public string? GetUrl(string key)
    {
        if (!_files.TryGetValue(key, out var file)) return null;
        var version = File.GetLastWriteTimeUtc(Path.Combine(FilesDirectory, file)).Ticks.ToString(CultureInfo.InvariantCulture);
        return $"{RequestPath.TrimStart('/')}/{Uri.EscapeDataString(file)}?v={version}";
    }

    public string? GetSource(string key) => _sources.GetValueOrDefault(key);

    public static bool IsSupported(string? contentType) => contentType is not null && Extensions.ContainsKey(contentType);

    public async Task SaveAsync(string key, byte[] data, string contentType, string sourceUrl, CancellationToken ct = default)
    {
        if (!Extensions.TryGetValue(contentType, out var ext))
            throw new ArgumentException($"Bildformat {contentType} wird nicht unterstützt.", nameof(contentType));
        if (key != WorkRef.KeyFor(key, null, null))
            throw new ArgumentException($"Ungültiger Schlüssel \"{key}\".", nameof(key));

        await _writeLock.WaitAsync(ct);
        try
        {
            var fileName = key + ext;
            var target = Path.Combine(FilesDirectory, fileName);
            var temp = target + ".tmp";
            await File.WriteAllBytesAsync(temp, data, ct);
            File.Move(temp, target, overwrite: true);
            if (_files.TryGetValue(key, out var old) && old != fileName)
                File.Delete(Path.Combine(FilesDirectory, old));
            _files[key] = fileName;

            _sources[key] = sourceUrl;
            var json = JsonSerializer.Serialize(new SortedDictionary<string, string>(_sources), JsonOptions);
            await File.WriteAllTextAsync(_sourcesFile + ".tmp", json, ct);
            File.Move(_sourcesFile + ".tmp", _sourcesFile, overwrite: true);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private Dictionary<string, string> LoadSources(ILogger logger)
    {
        if (!File.Exists(_sourcesFile)) return [];
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_sourcesFile)) ?? [];
        }
        catch (JsonException ex)
        {
            // Nur die Herkunft geht verloren; die Bilder bleiben gültig.
            logger.LogWarning(ex, "Werkbilder: {File} ist beschädigt und wird neu angelegt.", _sourcesFile);
            return [];
        }
    }
}
