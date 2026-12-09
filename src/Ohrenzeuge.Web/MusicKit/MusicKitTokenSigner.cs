using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Ohrenzeuge.Web.MusicKit;

/// <summary>
/// Signiert den MusicKit-Developer-Token als ES256-JWT (übernommen aus reference/MusicKitToken.Program.cs).
/// Ohne externe JWT-Bibliothek: SignData liefert bereits das für JWT nötige IEEE-P1363-Format (r||s).
/// </summary>
public static class MusicKitTokenSigner
{
    /// <summary>Höchstgültigkeit laut Apple.</summary>
    public const long MaxLifetimeSeconds = 15_777_000;

    /// <summary>Liest einen PKCS#8-Schlüssel im PEM-Format (Inhalt einer .p8-Datei).</summary>
    public static ECDsa ImportPrivateKey(string p8Content)
    {
        var base64 = string.Concat(p8Content
            .Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith("-----", StringComparison.Ordinal)));
        var ec = ECDsa.Create();
        try
        {
            ec.ImportPkcs8PrivateKey(Convert.FromBase64String(base64), out _);
            return ec;
        }
        catch
        {
            ec.Dispose();
            throw;
        }
    }

    public static string CreateToken(
        ECDsa key, string teamId, string keyId, IReadOnlyList<string> origins, DateTimeOffset issuedAt, TimeSpan lifetime)
    {
        var iat = issuedAt.ToUnixTimeSeconds();
        var exp = iat + Math.Min((long)lifetime.TotalSeconds, MaxLifetimeSeconds);

        var header = new Dictionary<string, object> { ["alg"] = "ES256", ["kid"] = keyId };
        var payload = new Dictionary<string, object> { ["iss"] = teamId, ["iat"] = iat, ["exp"] = exp };
        if (origins.Count > 0)
            payload["origin"] = origins;

        var signingInput = Base64Url(JsonSerializer.SerializeToUtf8Bytes(header)) + "." +
                           Base64Url(JsonSerializer.SerializeToUtf8Bytes(payload));
        var signature = key.SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256);
        return signingInput + "." + Base64Url(signature);
    }

    public static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
