using System.Collections.Concurrent;
using System.Net;

namespace Ohrenzeuge.Web.Overrides;

public interface IPinAttemptLimiter
{
    /// <summary>Restliche Sperrzeit für diese Adresse, <c>null</c> = nicht gesperrt.</summary>
    TimeSpan? Blocked(IPAddress? client);

    void Failed(IPAddress? client);

    void Succeeded(IPAddress? client);

    /// <summary>Wie <see cref="Blocked(IPAddress?)"/>, aber mit eigenem Schlüssel (z. B. Name einer Favoritenliste).</summary>
    TimeSpan? Blocked(string key);

    void Failed(string key);

    void Succeeded(string key);
}

/// <summary>
/// Bremst das Durchprobieren der Admin-PIN: Nach <see cref="MaxFailures"/> falschen Versuchen innerhalb von
/// <see cref="Window"/> ist die Adresse bis zum Ende des Zeitfensters gesperrt. Nur im Speicher; ein Neustart hebt
/// Sperren auf. Die Adresse ist die des Besuchers, sobald die Forwarded Headers stimmen (App:TrustedProxies).
/// Andere Grenzen über den zweiten Konstruktor (Favoriten: neue Listen je Tag, SPEC 19.1).
/// </summary>
public sealed class PinAttemptLimiter(TimeProvider time, int maxFailures, TimeSpan window) : IPinAttemptLimiter
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    public PinAttemptLimiter(TimeProvider time) : this(time, MaxFailures, Window)
    {
    }

    private readonly ConcurrentDictionary<string, Attempts> _attempts = new();

    private sealed record Attempts(DateTimeOffset WindowStart, int Failures);

    public TimeSpan? Blocked(IPAddress? client) => Blocked(Key(client));

    public void Failed(IPAddress? client) => Failed(Key(client));

    public void Succeeded(IPAddress? client) => Succeeded(Key(client));

    public TimeSpan? Blocked(string key)
    {
        var now = time.GetUtcNow();
        if (!_attempts.TryGetValue(key, out var a) || a.Failures < maxFailures)
            return null;
        var left = a.WindowStart + window - now;
        return left > TimeSpan.Zero ? left : null;
    }

    public void Failed(string key)
    {
        var now = time.GetUtcNow();
        Prune(now);
        _attempts.AddOrUpdate(key, _ => new Attempts(now, 1),
            (_, a) => now - a.WindowStart >= window ? new Attempts(now, 1) : a with { Failures = a.Failures + 1 });
    }

    public void Succeeded(string key) => _attempts.TryRemove(key, out _);

    private void Prune(DateTimeOffset now)
    {
        foreach (var (key, a) in _attempts)
            if (now - a.WindowStart >= window)
                _attempts.TryRemove(key, out _);
    }

    private static string Key(IPAddress? client) => client?.ToString() ?? "unbekannt";
}
