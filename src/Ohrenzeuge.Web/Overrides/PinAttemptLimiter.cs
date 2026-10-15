using System.Collections.Concurrent;
using System.Net;

namespace Ohrenzeuge.Web.Overrides;

public interface IPinAttemptLimiter
{
    /// <summary>Restliche Sperrzeit für diese Adresse, <c>null</c> = nicht gesperrt.</summary>
    TimeSpan? Blocked(IPAddress? client);

    void Failed(IPAddress? client);

    void Succeeded(IPAddress? client);
}

/// <summary>
/// Bremst das Durchprobieren der Admin-PIN: Nach <see cref="MaxFailures"/> falschen Versuchen innerhalb von
/// <see cref="Window"/> ist die Adresse bis zum Ende des Zeitfensters gesperrt. Nur im Speicher; ein Neustart hebt
/// Sperren auf. Die Adresse ist die des Besuchers, sobald die Forwarded Headers stimmen (App:TrustedProxies).
/// </summary>
public sealed class PinAttemptLimiter(TimeProvider time) : IPinAttemptLimiter
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    private readonly ConcurrentDictionary<string, Attempts> _attempts = new();

    private sealed record Attempts(DateTimeOffset WindowStart, int Failures);

    public TimeSpan? Blocked(IPAddress? client)
    {
        var now = time.GetUtcNow();
        if (!_attempts.TryGetValue(Key(client), out var a) || a.Failures < MaxFailures)
            return null;
        var left = a.WindowStart + Window - now;
        return left > TimeSpan.Zero ? left : null;
    }

    public void Failed(IPAddress? client)
    {
        var now = time.GetUtcNow();
        Prune(now);
        _attempts.AddOrUpdate(Key(client), _ => new Attempts(now, 1),
            (_, a) => now - a.WindowStart >= Window ? new Attempts(now, 1) : a with { Failures = a.Failures + 1 });
    }

    public void Succeeded(IPAddress? client) => _attempts.TryRemove(Key(client), out _);

    private void Prune(DateTimeOffset now)
    {
        foreach (var (key, a) in _attempts)
            if (now - a.WindowStart >= Window)
                _attempts.TryRemove(key, out _);
    }

    private static string Key(IPAddress? client) => client?.ToString() ?? "unbekannt";
}
