using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Configuration;
using Ohrenzeuge.Web.Editions;

namespace Ohrenzeuge.Web.WorkImages;

public sealed record WorkImageSyncResult(int Works, int AlreadyPresent, int Downloaded, int Missing);

/// <summary>
/// Gleicht beim Start die Titelbilder aller Werke ab (im Hintergrund, die App ist sofort nutzbar):
/// - workImage in der Edition: laden, wenn noch kein Bild von genau dieser Adresse da ist (hat Vorrang).
/// - sonst: Werke ohne Bild auf Wikipedia suchen. Vorhandene Bilder werden nie neu gesucht; was diesmal
///   nicht gefunden wird, wird beim nächsten Start erneut versucht.
/// </summary>
public sealed class WorkImageSyncService(
    IEditionCatalog catalog,
    IWorkImageStore store,
    IWorkImageFinder finder,
    IHttpClientFactory http,
    IOptions<AppOptions> options,
    ILogger<WorkImageSyncService> logger) : BackgroundService
{
    /// <summary>Werke je Suchdurchgang; danach stehen die gefundenen Bilder schon bereit.</summary>
    public const int ChunkSize = 10;

    private const long MaxImageBytes = 5 * 1024 * 1024;

    /// <summary>Höchstens so viele Werke ohne Bild nennt die Schlusszeile namentlich.</summary>
    private const int MaxListed = 10;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.WorkImageLookup)
        {
            logger.LogInformation("Werkbilder: Suche abgeschaltet (App:WorkImageLookup).");
            return;
        }

        await Task.Yield();   // Start der App nicht aufhalten
        try
        {
            await SyncAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // App wird beendet; der Rest folgt beim nächsten Start.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Werkbilder: Abgleich abgebrochen.");
        }
    }

    public async Task<WorkImageSyncResult> SyncAsync(CancellationToken ct)
    {
        var works = WorkRef.Collect(catalog.Editions);
        var present = works.Count(w => store.Has(w.Key));
        var downloaded = 0;
        var search = new List<WorkRef>();

        foreach (var w in works)
        {
            if (w.ManualUrl is not null && store.GetSource(w.Key) != w.ManualUrl)
            {
                if (await TryDownloadAsync(w.Key, w.ManualUrl, ct)) { downloaded++; continue; }
            }
            if (!store.Has(w.Key)) search.Add(w);
        }

        if (search.Count > 0)
        {
            logger.LogInformation("Werkbilder: {Search} von {Works} Werken ohne Bild, Suche auf Wikipedia läuft im Hintergrund.",
                search.Count, works.Count);
        }

        var done = 0;
        foreach (var chunk in search.Chunk(ChunkSize))
        {
            IReadOnlyDictionary<string, WorkImageHit> hits;
            try
            {
                hits = await finder.FindAsync(chunk, ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                logger.LogWarning("Werkbilder: Suche für {Works} fehlgeschlagen: {Error}", string.Join(", ", chunk.Select(Describe)), ex.Message);
                continue;
            }

            foreach (var w in chunk)
            {
                if (hits.TryGetValue(w.Key, out var hit) && await TryDownloadAsync(w.Key, hit.ImageUrl, ct))
                {
                    downloaded++;
                    logger.LogInformation("Werkbilder: gefunden für {Work}", Describe(w));
                }
            }

            // Fortschritt nur bei langen Suchen (erster Start mit neuer Edition); sonst reicht die Schlusszeile.
            done += chunk.Length;
            if (search.Count > ChunkSize)
                logger.LogInformation("Werkbilder: {Done}/{Search} gesucht, bisher {Downloaded} geladen.", done, search.Count, downloaded);
        }

        var missing = works.Where(w => !store.Has(w.Key)).ToList();
        if (missing.Count == 0)
        {
            logger.LogInformation("Werkbilder: alle {Works} Werke haben ein Bild ({Downloaded} neu geladen).", works.Count, downloaded);
        }
        else
        {
            var names = string.Join(", ", missing.Take(MaxListed).Select(Describe))
                + (missing.Count > MaxListed ? $" und {missing.Count - MaxListed} weitere" : "");
            logger.LogInformation("Werkbilder: {Works} Werke, {Downloaded} neu geladen, {Missing} ohne Bild (workImage in der Edition setzen): {Names}",
                works.Count, downloaded, missing.Count, names);
        }
        return new(works.Count, present, downloaded, missing.Count);
    }

    /// <summary>Lesbar fürs Log, z. B. „Film „Titanic“ (1997)“.</summary>
    public static string Describe(WorkRef w) =>
        (w.Type is null ? "" : w.Type + " ") + "„" + w.Work + "“" + (w.Year is null ? "" : $" ({w.Year})");

    private async Task<bool> TryDownloadAsync(string key, string url, CancellationToken ct)
    {
        try
        {
            using var response = await http.CreateClient(WikipediaWorkImageFinder.ClientName).GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            var type = response.Content.Headers.ContentType?.MediaType;
            if (!FileWorkImageStore.IsSupported(type))
            {
                logger.LogWarning("Werkbilder: {Url} ist kein unterstütztes Bild ({Type}).", url, type);
                return false;
            }
            if (response.Content.Headers.ContentLength > MaxImageBytes)
            {
                logger.LogWarning("Werkbilder: {Url} ist zu groß.", url);
                return false;
            }

            var data = await response.Content.ReadAsByteArrayAsync(ct);
            if (data.Length > MaxImageBytes) return false;
            await store.SaveAsync(key, data, type!, url, ct);
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning("Werkbilder: {Url} nicht ladbar: {Error}", url, ex.Message);
            return false;
        }
    }
}
