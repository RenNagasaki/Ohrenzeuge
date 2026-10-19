using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Configuration;

namespace Ohrenzeuge.Web.Favorites;

/// <summary>Favoritenlisten (SPEC 19.3) unter <c>{App:DataPath}/favorites.json</c>.</summary>
public interface IFavoriteStore
{
    FavoriteList? Find(string id);

    /// <summary>Ohne Rücksicht auf Groß/klein; <paramref name="name"/> ist schon normalisiert.</summary>
    FavoriteList? FindByName(string name);

    Task<CreateFavoriteListResult> CreateAsync(string name, string pin, CancellationToken ct = default);

    /// <summary>Merkt einen Song. Dieselbe Karte derselben Edition steht höchstens einmal in einer Liste.</summary>
    Task<AddFavoriteOutcome> AddAsync(string id, FavoriteItem item, CancellationToken ct = default);

    /// <summary>Idempotent; false nur, wenn es die Liste nicht gibt.</summary>
    Task<bool> RemoveAsync(string id, string edition, int card, CancellationToken ct = default);

    Task<bool> DeleteAsync(string id, CancellationToken ct = default);
}

/// <summary>
/// Gebaut wie <see cref="Overrides.JsonFileOverrideStore"/>: unveränderlicher Stand im Speicher, Schreiben nacheinander
/// unter einer Sperre und atomar; eine unlesbare Datei wird beiseitegelegt.
/// </summary>
public sealed class JsonFileFavoriteStore : IFavoriteStore, IDisposable
{
    public const string FileName = "favorites.json";
    public const int MaxItems = 2_000;
    public const int MaxLists = 5_000;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly ILogger<JsonFileFavoriteStore> _logger;
    private readonly TimeProvider _time;
    private volatile State _state;

    private sealed record State(Dictionary<string, FavoriteList> ById, Dictionary<string, FavoriteList> ByName)
    {
        public static State Of(IEnumerable<FavoriteList> lists)
        {
            var byId = new Dictionary<string, FavoriteList>(StringComparer.Ordinal);
            var byName = new Dictionary<string, FavoriteList>(StringComparer.OrdinalIgnoreCase);
            foreach (var list in lists)
                if (byId.TryAdd(list.Id, list))
                    byName.TryAdd(list.Name, list);
            return new(byId, byName);
        }
    }

    private sealed record FileContent(List<FavoriteList?>? Lists);

    public JsonFileFavoriteStore(IOptions<AppOptions> options, IHostEnvironment env, TimeProvider time,
        ILogger<JsonFileFavoriteStore> logger)
        : this(Path.Combine(ContentPaths.Resolve(env.ContentRootPath, options.Value.DataPath), FileName), time, logger)
    {
    }

    public JsonFileFavoriteStore(string filePath, TimeProvider time, ILogger<JsonFileFavoriteStore> logger)
    {
        FilePath = filePath;
        _time = time;
        _logger = logger;
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        _state = Load();
    }

    public string FilePath { get; }

    public FavoriteList? Find(string id) => _state.ById.GetValueOrDefault(id);

    public FavoriteList? FindByName(string name) => _state.ByName.GetValueOrDefault(name);

    public async Task<CreateFavoriteListResult> CreateAsync(string name, string pin, CancellationToken ct = default)
    {
        var (salt, hash, iterations) = FavoritePin.Create(pin);   // langsam mit Absicht, deshalb vor der Sperre
        return await Change(ct, state =>
        {
            if (state.ByName.ContainsKey(name))
                return (new CreateFavoriteListResult(CreateFavoriteListOutcome.NameTaken, null), null);
            if (state.ById.Count >= MaxLists)
                return (new CreateFavoriteListResult(CreateFavoriteListOutcome.Full, null), null);

            var list = new FavoriteList(Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16)), name, salt, hash,
                iterations, _time.GetUtcNow(), []);
            return (new CreateFavoriteListResult(CreateFavoriteListOutcome.Created, list), state.ById.Values.Append(list));
        });
    }

    public Task<AddFavoriteOutcome> AddAsync(string id, FavoriteItem item, CancellationToken ct = default) =>
        Change(ct, state =>
        {
            if (!state.ById.TryGetValue(id, out var list))
                return (AddFavoriteOutcome.NoList, null);
            if (list.Items.Any(i => Same(i, item.Edition, item.Card)))
                return (AddFavoriteOutcome.Exists, null);
            if (list.Items.Count >= MaxItems)
                return (AddFavoriteOutcome.Full, null);
            return (AddFavoriteOutcome.Added, Replace(state, list with { Items = [.. list.Items, item] }));
        });

    public Task<bool> RemoveAsync(string id, string edition, int card, CancellationToken ct = default) =>
        Change(ct, state =>
        {
            if (!state.ById.TryGetValue(id, out var list))
                return (false, null);
            if (!list.Items.Any(i => Same(i, edition, card)))
                return (true, null);
            return (true, Replace(state, list with { Items = list.Items.Where(i => !Same(i, edition, card)).ToArray() }));
        });

    public Task<bool> DeleteAsync(string id, CancellationToken ct = default) =>
        Change(ct, state => state.ById.ContainsKey(id)
            ? (true, state.ById.Values.Where(l => l.Id != id))
            : (false, null));

    public void Dispose() => _writeLock.Dispose();

    private static bool Same(FavoriteItem item, string edition, int card) =>
        item.Card == card && string.Equals(item.Edition, edition, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<FavoriteList> Replace(State state, FavoriteList changed) =>
        state.ById.Values.Select(l => l.Id == changed.Id ? changed : l);

    /// <summary>Führt eine Änderung unter der Sperre aus; liefert sie neue Listen, werden diese geschrieben und gelten dann.</summary>
    private async Task<T> Change<T>(CancellationToken ct, Func<State, (T Result, IEnumerable<FavoriteList>? Next)> change)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            var (result, next) = change(_state);
            if (next is not null)
            {
                var state = State.Of(next);
                WriteFile(state);
                _state = state;
            }
            return result;
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private State Load()
    {
        if (!File.Exists(FilePath))
            return State.Of([]);

        FileContent? raw;
        try
        {
            raw = JsonSerializer.Deserialize<FileContent>(File.ReadAllText(FilePath), JsonOptions);
        }
        catch (JsonException ex)
        {
            var backup = AtomicJsonFile.SetAside(FilePath);
            _logger.LogError(ex, "{File} ist ungültig und wurde nach {Backup} verschoben. Starte ohne Favoriten.", FileName, backup);
            return State.Of([]);
        }

        var lists = (raw?.Lists ?? []).Where(l => l is { Id.Length: > 0, Name.Length: > 0, Salt.Length: > 0, Hash.Length: > 0 })
            .Select(l => l! with { Items = l.Items ?? [] })
            .ToList();
        if (lists.Count < (raw?.Lists?.Count ?? 0))
            _logger.LogWarning("{File}: {Count} ungültige Listen ignoriert.", FileName, raw!.Lists!.Count - lists.Count);
        var state = State.Of(lists);
        _logger.LogInformation("{Count} Favoritenlisten aus {Path} geladen.", state.ById.Count, FilePath);
        return state;
    }

    // Nach Namen sortiert, damit der Betreiber eine Liste von Hand findet (PIN vergessen, SPEC 19.1).
    private void WriteFile(State state) =>
        AtomicJsonFile.Write(FilePath,
            new FileContent([.. state.ById.Values.OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase)]), JsonOptions);
}
