using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Configuration;

namespace Ohrenzeuge.Web.Overrides;

/// <summary>
/// Hält overrides.json im Speicher und schreibt jede Änderung atomar zurück
/// (temporäre Datei, dann umbenennen). Schreibzugriffe laufen nacheinander unter einer Sperre;
/// Lesezugriffe sehen immer einen vollständigen, unveränderlichen Stand.
/// </summary>
public sealed class JsonFileOverrideStore : IOverrideStore, IDisposable
{
    public const string FileName = "overrides.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private static readonly IReadOnlyDictionary<int, AppleIdOverride> Empty = new Dictionary<int, AppleIdOverride>();

    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly ILogger<JsonFileOverrideStore> _logger;

    // Slug (ohne Groß-/Kleinschreibung) → Karte → Zuordnung. Wird bei jeder Änderung als Ganzes ersetzt.
    private volatile Dictionary<string, Dictionary<int, AppleIdOverride>> _data;

    public JsonFileOverrideStore(IOptions<AppOptions> options, IHostEnvironment env, ILogger<JsonFileOverrideStore> logger)
        : this(Path.Combine(ContentPaths.Resolve(env.ContentRootPath, options.Value.DataPath), FileName), logger)
    {
    }

    public JsonFileOverrideStore(string filePath, ILogger<JsonFileOverrideStore> logger)
    {
        FilePath = filePath;
        _logger = logger;
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        _data = Load();
        if (!File.Exists(FilePath))
            WriteFile(_data);
    }

    public string FilePath { get; }

    public IReadOnlyDictionary<int, AppleIdOverride> GetForEdition(string slug) =>
        _data.TryGetValue(slug, out var cards) ? cards : Empty;

    public async Task<SetOverrideResult> SetAsync(string slug, int card, AppleIdOverride value, CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            var data = _data;
            var existing = data.TryGetValue(slug, out var cards) ? cards.GetValueOrDefault(card) : null;
            if (existing is { Source: AppleIdSource.Manual } && value.Source == AppleIdSource.Auto)
                return new(SetOverrideOutcome.KeptManual, existing);
            if (existing == value)
                return new(SetOverrideOutcome.Saved, existing);

            var next = CopyWith(data, slug, c => c[card] = value);
            WriteFile(next);
            _data = next;
            return new(SetOverrideOutcome.Saved, value);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<bool> RemoveAsync(string slug, int card, CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            var data = _data;
            if (!data.TryGetValue(slug, out var cards) || !cards.ContainsKey(card))
                return false;

            var next = CopyWith(data, slug, c => c.Remove(card));
            WriteFile(next);
            _data = next;
            return true;
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public void Dispose() => _writeLock.Dispose();

    private static Dictionary<string, Dictionary<int, AppleIdOverride>> CopyWith(
        Dictionary<string, Dictionary<int, AppleIdOverride>> data, string slug, Action<Dictionary<int, AppleIdOverride>> change)
    {
        var next = new Dictionary<string, Dictionary<int, AppleIdOverride>>(data, StringComparer.OrdinalIgnoreCase);
        var cards = data.TryGetValue(slug, out var old) ? new Dictionary<int, AppleIdOverride>(old) : [];
        change(cards);
        if (cards.Count == 0) next.Remove(slug);
        else next[slug] = cards;
        return next;
    }

    private Dictionary<string, Dictionary<int, AppleIdOverride>> Load()
    {
        var result = new Dictionary<string, Dictionary<int, AppleIdOverride>>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(FilePath))
        {
            _logger.LogInformation("Keine {File} gefunden, lege sie an: {Path}", FileName, FilePath);
            return result;
        }

        Dictionary<string, Dictionary<int, AppleIdOverride?>?>? raw;
        try
        {
            raw = JsonSerializer.Deserialize<Dictionary<string, Dictionary<int, AppleIdOverride?>?>>(
                File.ReadAllText(FilePath), JsonOptions);
        }
        catch (JsonException ex)
        {
            // Nicht einfach überschreiben: Die kaputte Datei bleibt zur Rettung von Hand erhalten.
            var backup = Path.Combine(Path.GetDirectoryName(FilePath)!,
                $"overrides.kaputt-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json");
            File.Move(FilePath, backup);
            _logger.LogError(ex, "{File} ist ungültig und wurde nach {Backup} verschoben. Starte ohne Zuordnungen.",
                FileName, backup);
            return result;
        }

        foreach (var (slug, cards) in raw ?? [])
        {
            if (cards is null) continue;
            var valid = cards
                .Where(kv => kv.Value is { } v && !string.IsNullOrWhiteSpace(v.AppleId))
                .ToDictionary(kv => kv.Key, kv => kv.Value!);
            if (valid.Count < cards.Count)
                _logger.LogWarning("{File}: {Count} ungültige Einträge in \"{Slug}\" ignoriert.", FileName, cards.Count - valid.Count, slug);
            if (valid.Count > 0) result[slug] = valid;
        }

        _logger.LogInformation("{Count} Zuordnungen aus {Path} geladen.", result.Values.Sum(c => c.Count), FilePath);
        return result;
    }

    private void WriteFile(Dictionary<string, Dictionary<int, AppleIdOverride>> data)
    {
        // Sortiert schreiben, damit die Datei von Hand lesbar und diff-freundlich bleibt.
        var sorted = data
            .OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(e => e.Key, e => new SortedDictionary<int, AppleIdOverride>(e.Value));

        var temp = FilePath + $".{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, sorted, JsonOptions);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temp, FilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
