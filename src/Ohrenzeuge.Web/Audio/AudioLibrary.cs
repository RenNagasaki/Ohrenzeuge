using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Configuration;
using Ohrenzeuge.Web.Editions;

namespace Ohrenzeuge.Web.Audio;

/// <summary>
/// Eine vorhandene MP3 zu einer Karte. <c>Start</c>/<c>Length</c>: die MPEG-Daten ohne Tags (das wird ausgeliefert).
/// <c>SidecarCover</c>: Bild mit gleichem Namen neben der MP3 (SPEC 18.4).
/// </summary>
public sealed record AudioTrack(
    string FullPath, long Start, long Length, int DurationMs, string? Album, int? ReleaseYear, bool HasPicture,
    string? SidecarCover);

/// <summary>Die beim Start gefundenen eigenen Musikdateien (SPEC 18.3).</summary>
public interface IAudioLibrary
{
    /// <summary>Fertig, sobald die Dateien eingelesen sind; vorher kennen <see cref="Find"/> und <see cref="CountFiles"/> keine.</summary>
    Task Ready { get; }

    /// <summary>Ordner der Musikdateien (<c>App:AudioPath</c>); <c>null</c> = nicht konfiguriert.</summary>
    string? Root { get; }

    AudioTrack? Find(string slug, int card);

    /// <summary>Karten der Edition mit vorhandener Datei.</summary>
    int CountFiles(Edition edition);
}

/// <summary>
/// Gleicht beim Start jede Karte mit <c>audio</c> gegen den Ordner ab und liest Tag-Bereiche, Dauer, Album und Jahr
/// (<see cref="Mp3Inspector"/>). Fehlt eine Datei, fällt die Karte auf Apple zurück; das steht als Warnung im Log.
/// Neue Dateien gelten nach einem Neustart. Das Einlesen läuft im Hintergrund (auf langsamer Platte dauert es Minuten,
/// die Startprobe des Servers wartet nicht so lange); <c>/api</c> und <c>/hub</c> warten über
/// <see cref="AudioReadyGate"/> auf <see cref="Ready"/>.
/// </summary>
public sealed class AudioLibrary : IAudioLibrary
{
    private const int ListedCards = 10;
    private static readonly string[] CoverExtensions = [".jpg", ".JPG", ".jpeg", ".png", ".PNG"];

    private volatile Dictionary<(string Slug, int Card), AudioTrack> _tracks = [];

    public AudioLibrary(IEditionCatalog catalog, IOptions<AppOptions> options, IHostEnvironment env, ILogger<AudioLibrary> logger)
    {
        var configured = options.Value.AudioPath;
        var withAudio = catalog.Editions.Sum(e => e.Cards.Count(c => c.Audio is not null));
        if (string.IsNullOrWhiteSpace(configured))
        {
            if (withAudio > 0)
                logger.LogInformation("App:AudioPath ist leer: {Count} Karten mit audio laufen über Apple Music", withAudio);
            Ready = Task.CompletedTask;
            return;
        }

        var root = ContentPaths.Resolve(env.ContentRootPath, configured);
        if (!Directory.Exists(root))
        {
            logger.LogInformation("Kein Ordner für Musikdateien ({Directory}), alle Karten laufen über Apple Music", root);
            Ready = Task.CompletedTask;
            return;
        }
        Root = root;
        Ready = Task.Run(() =>
        {
            try
            {
                _tracks = Scan(catalog, root, logger);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Musikdateien konnten nicht eingelesen werden, alle Karten laufen über Apple Music");
            }
        });
    }

    private static Dictionary<(string Slug, int Card), AudioTrack> Scan(IEditionCatalog catalog, string root, ILogger logger)
    {
        var tracks = new Dictionary<(string Slug, int Card), AudioTrack>();
        var started = System.Diagnostics.Stopwatch.StartNew();

        foreach (var edition in catalog.Editions)
        {
            var missing = new List<int>();
            var broken = new List<int>();
            var cards = edition.Cards.Where(c => c.Audio is not null).ToList();
            if (cards.Count == 0) continue;

            var editionRoot = Path.GetFullPath(Path.Combine(root, edition.Slug)) + Path.DirectorySeparatorChar;
            foreach (var card in cards)
            {
                var path = Path.GetFullPath(Path.Combine(editionRoot, card.Audio!));
                if (!path.StartsWith(editionRoot, StringComparison.Ordinal) || !File.Exists(path))
                {
                    missing.Add(card.Number);
                    continue;
                }

                Mp3Info? info;
                try
                {
                    info = Mp3Inspector.Inspect(path);
                }
                catch (IOException)
                {
                    info = null;
                }
                if (info is null)
                {
                    broken.Add(card.Number);
                    continue;
                }

                tracks[(edition.Slug, card.Number)] = new AudioTrack(path, info.AudioStart, info.AudioLength, info.DurationMs,
                    info.Album, info.ReleaseYear, info.HasPicture, FindSidecar(path));
            }

            logger.LogInformation("Musikdateien {Slug}: {Found} von {Total} Karten mit audio gefunden",
                edition.Slug, cards.Count - missing.Count - broken.Count, cards.Count);
            if (missing.Count > 0)
                logger.LogWarning("Musikdateien {Slug}: {Count} fehlen, diese Karten laufen über Apple Music: {Cards}",
                    edition.Slug, missing.Count, List(edition, missing));
            if (broken.Count > 0)
                logger.LogWarning("Musikdateien {Slug}: {Count} sind keine lesbare MP3, diese Karten laufen über Apple Music: {Cards}",
                    edition.Slug, broken.Count, List(edition, broken));
        }
        logger.LogInformation("Musikdateien eingelesen in {Seconds:0.0} s", started.Elapsed.TotalSeconds);
        return tracks;
    }

    public Task Ready { get; }

    public string? Root { get; }

    public AudioTrack? Find(string slug, int card) => _tracks.GetValueOrDefault((slug.ToLowerInvariant(), card));

    public int CountFiles(Edition edition) => edition.Cards.Count(c => _tracks.ContainsKey((edition.Slug, c.Number)));

    private static string? FindSidecar(string mp3) =>
        CoverExtensions.Select(ext => Path.ChangeExtension(mp3, ext)).FirstOrDefault(File.Exists);

    private static string List(Edition edition, List<int> numbers) =>
        string.Join(", ", numbers.Take(ListedCards).Select(n => $"{edition.Code}-{n:0000}"))
        + (numbers.Count > ListedCards ? $" … und {numbers.Count - ListedCards} weitere" : "");
}
