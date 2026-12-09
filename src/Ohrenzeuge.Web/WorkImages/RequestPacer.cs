using System.Collections.Concurrent;
using System.Net;

namespace Ohrenzeuge.Web.WorkImages;

/// <summary>
/// Hält Mindestabstände zwischen Anfragen je Host ein (prozessweit, deshalb Singleton). Wikipedia drosselt
/// anonyme API-Zugriffe auf etwa 20 Anfragen pro Minute und antwortet sonst mit 429.
/// </summary>
public interface IRequestPacer
{
    /// <summary>Wartet, bis für diesen Host die nächste Anfrage erlaubt ist, und reserviert den Platz.</summary>
    Task WaitTurnAsync(string host, CancellationToken ct);

    /// <summary>Server hat gebremst (429): der Host bekommt bis dahin keine Anfrage mehr.</summary>
    void BackOff(string host, TimeSpan delay);
}

public sealed class RequestPacer(TimeProvider time) : IRequestPacer
{
    /// <summary>API von Wikipedia: 3 s Abstand, also 20 Anfragen pro Minute.</summary>
    public static readonly TimeSpan ApiInterval = TimeSpan.FromSeconds(3);

    /// <summary>Bilddateien (upload.wikimedia.org und eigene Adressen aus workImage).</summary>
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(1);

    private readonly ConcurrentDictionary<string, DateTimeOffset> _next = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    public static TimeSpan IntervalFor(string host) =>
        host.EndsWith(".wikipedia.org", StringComparison.OrdinalIgnoreCase) ? ApiInterval : DefaultInterval;

    public Task WaitTurnAsync(string host, CancellationToken ct)
    {
        var wait = Reserve(host);
        return wait > TimeSpan.Zero ? Task.Delay(wait, time, ct) : Task.CompletedTask;
    }

    /// <summary>Reserviert den nächsten freien Platz für den Host und liefert die Wartezeit bis dahin.</summary>
    internal TimeSpan Reserve(string host)
    {
        lock (_lock)
        {
            var now = time.GetUtcNow();
            var next = _next.GetValueOrDefault(host, now);
            var slot = next > now ? next : now;
            _next[host] = slot + IntervalFor(host);
            return slot - now;
        }
    }

    public void BackOff(string host, TimeSpan delay)
    {
        lock (_lock)
        {
            var until = time.GetUtcNow() + delay;
            if (!_next.TryGetValue(host, out var next) || next < until)
                _next[host] = until;
        }
    }
}

/// <summary>
/// HTTP-Handler für alle Zugriffe der Werkbild-Suche: Abstand je Host, bei 429 die Wartezeit aus Retry-After
/// einhalten und bis zu dreimal neu versuchen.
/// </summary>
public sealed class PoliteHttpHandler(IRequestPacer pacer, ILogger<PoliteHttpHandler>? logger = null) : DelegatingHandler
{
    public const int MaxRetries = 3;
    private static readonly TimeSpan DefaultBackOff = TimeSpan.FromSeconds(30);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var host = request.RequestUri!.Host;
        for (var attempt = 0; ; attempt++)
        {
            await pacer.WaitTurnAsync(host, ct);
            var response = await base.SendAsync(request, ct);
            if (response.StatusCode != HttpStatusCode.TooManyRequests || attempt >= MaxRetries)
                return response;

            var delay = response.Headers.RetryAfter?.Delta ?? DefaultBackOff;
            response.Dispose();
            logger?.LogWarning("Werkbilder: {Host} bremst (429), neuer Versuch in {Seconds} s.", host, (int)delay.TotalSeconds + 1);
            pacer.BackOff(host, delay + TimeSpan.FromSeconds(1));
        }
    }
}
