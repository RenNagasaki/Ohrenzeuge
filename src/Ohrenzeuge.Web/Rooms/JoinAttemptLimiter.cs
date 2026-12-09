using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.Options;

namespace Ohrenzeuge.Web.Rooms;

public interface IJoinAttemptLimiter
{
    /// <summary>Restliche Sperrzeit für diese Adresse, <c>null</c> = nicht gesperrt.</summary>
    TimeSpan? Blocked(IPAddress? client);

    /// <summary>Ein unbekannter (oder ungültiger) Raumcode von dieser Adresse.</summary>
    void UnknownCode(IPAddress? client);
}

/// <summary>
/// Bremst das Durchprobieren von Raumcodes (SPEC 17.6): Nach <see cref="RoomOptions.MaxUnknownCodesPerMinute"/>
/// unbekannten Codes innerhalb einer Minute ist die Adresse bis zum Ende dieser Minute gesperrt. Muster wie
/// <see cref="Overrides.PinAttemptLimiter"/>; nur im Speicher.
/// </summary>
public sealed class JoinAttemptLimiter(TimeProvider time, IOptions<RoomOptions> options) : IJoinAttemptLimiter
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<string, Attempts> _attempts = new();

    private sealed record Attempts(DateTimeOffset WindowStart, int Count);

    public TimeSpan? Blocked(IPAddress? client)
    {
        if (!_attempts.TryGetValue(Key(client), out var a) || a.Count < options.Value.MaxUnknownCodesPerMinute)
            return null;
        var left = a.WindowStart + Window - time.GetUtcNow();
        return left > TimeSpan.Zero ? left : null;
    }

    public void UnknownCode(IPAddress? client)
    {
        var now = time.GetUtcNow();
        foreach (var (key, old) in _attempts)
            if (now - old.WindowStart >= Window)
                _attempts.TryRemove(key, out _);
        _attempts.AddOrUpdate(Key(client), _ => new Attempts(now, 1),
            (_, a) => now - a.WindowStart >= Window ? new Attempts(now, 1) : a with { Count = a.Count + 1 });
    }

    private static string Key(IPAddress? client) => client?.ToString() ?? "unbekannt";
}
