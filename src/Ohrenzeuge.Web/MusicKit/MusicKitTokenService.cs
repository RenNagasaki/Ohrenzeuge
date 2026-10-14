using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Configuration;

namespace Ohrenzeuge.Web.MusicKit;

public sealed class MusicKitTokenService(
    IOptions<MusicKitOptions> musicKitOptions,
    IOptions<AppOptions> appOptions,
    IHostEnvironment env,
    TimeProvider time,
    ILogger<MusicKitTokenService> logger) : IMusicKitTokenService
{
    /// <summary>Unterhalb dieser Restlaufzeit wird neu signiert.</summary>
    public static readonly TimeSpan RenewBefore = TimeSpan.FromHours(24);

    private readonly Lock _lock = new();
    private MusicKitToken? _cached;

    public MusicKitTokenResult GetToken()
    {
        lock (_lock)
        {
            var now = time.GetUtcNow();
            if (_cached is not null && _cached.ExpiresAt - now >= RenewBefore)
                return MusicKitTokenResult.Ok(_cached);

            var result = Sign(now);
            if (result.Token is not null)
                _cached = result.Token;
            return result;
        }
    }

    private MusicKitTokenResult Sign(DateTimeOffset now)
    {
        var o = musicKitOptions.Value;
        if (string.IsNullOrWhiteSpace(o.TeamId) || string.IsNullOrWhiteSpace(o.KeyId) || string.IsNullOrWhiteSpace(o.PrivateKeyPath))
        {
            logger.LogWarning("MusicKit ist nicht konfiguriert (MusicKit:TeamId, MusicKit:KeyId, MusicKit:PrivateKeyPath).");
            return MusicKitTokenResult.Fail(
                "Der Apple-Music-Schlüssel ist auf dem Server nicht eingerichtet (MusicKit:TeamId, MusicKit:KeyId, MusicKit:PrivateKeyPath).");
        }

        var keyPath = ContentPaths.Resolve(env.ContentRootPath, o.PrivateKeyPath);
        if (!File.Exists(keyPath))
        {
            logger.LogWarning("MusicKit-Schlüsseldatei nicht gefunden: {Path}", keyPath);
            return MusicKitTokenResult.Fail("Die Schlüsseldatei für Apple Music wurde auf dem Server nicht gefunden.");
        }

        try
        {
            using var key = MusicKitTokenSigner.ImportPrivateKey(File.ReadAllText(keyPath));
            var lifetime = TimeSpan.FromDays(Math.Max(2, o.TokenLifetimeDays));
            var origins = appOptions.Value.GetAllowedOrigins();
            var token = MusicKitTokenSigner.CreateToken(key, o.TeamId.Trim(), o.KeyId.Trim(), origins, now, lifetime);
            var exp = now.AddSeconds(Math.Min((long)lifetime.TotalSeconds, MusicKitTokenSigner.MaxLifetimeSeconds));
            logger.LogInformation("MusicKit-Token signiert, gültig bis {ExpiresAt:u}", exp);
            return MusicKitTokenResult.Ok(new MusicKitToken(token, exp));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or IOException)
        {
            logger.LogError(ex, "MusicKit-Schlüssel konnte nicht gelesen werden: {Path}", keyPath);
            return MusicKitTokenResult.Fail("Der Apple-Music-Schlüssel auf dem Server ist ungültig.");
        }
    }
}
