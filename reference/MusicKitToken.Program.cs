// MusicKitToken
// Erzeugt den Developer-Token (JWT, ES256) für MusicKit JS und schreibt ihn auf Wunsch direkt in config.js.
// Kommt ohne NuGet-Pakete aus.
//
// Aufruf:
//   dotnet run -- --team TEAMID --key KEYID --p8 AuthKey_KEYID.p8 [--origin https://name.github.io] [--days 180] [--out ..\HittingStar-App\config.js]

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

var opts = ParseArgs(args);
string? team = opts.GetValueOrDefault("team");
string? keyId = opts.GetValueOrDefault("key");
string? p8Path = opts.GetValueOrDefault("p8");
if (team is null || keyId is null || p8Path is null)
{
    Console.WriteLine("Aufruf: dotnet run -- --team TEAMID --key KEYID --p8 AuthKey_KEYID.p8 [--origin https://...] [--days 180] [--out config.js]");
    return 1;
}
if (!File.Exists(p8Path))
{
    Console.WriteLine($"Schlüsseldatei nicht gefunden: {p8Path}");
    return 1;
}

// Apple erlaubt höchstens 15.777.000 Sekunden (rund 182 Tage)
int days = int.TryParse(opts.GetValueOrDefault("days"), out var d) ? d : 180;
long lifetime = Math.Min((long)days * 86400, 15_777_000);

var pem = File.ReadAllLines(p8Path)
    .Select(l => l.Trim())
    .Where(l => l.Length > 0 && !l.StartsWith("-----"));
using var ec = ECDsa.Create();
ec.ImportPkcs8PrivateKey(Convert.FromBase64String(string.Concat(pem)), out _);

long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
var header = new Dictionary<string, object> { ["alg"] = "ES256", ["kid"] = keyId, ["typ"] = "JWT" };
var payload = new Dictionary<string, object> { ["iss"] = team, ["iat"] = now, ["exp"] = now + lifetime };
if (opts.TryGetValue("origin", out var origin) && origin.Length > 0)
    payload["origin"] = new[] { origin.TrimEnd('/') };

string signingInput = B64Url(JsonSerializer.SerializeToUtf8Bytes(header)) + "." + B64Url(JsonSerializer.SerializeToUtf8Bytes(payload));
// SignData liefert das IEEE-P1363-Format (r||s), genau das erwartet ein JWT
byte[] signature = ec.SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256);
string token = signingInput + "." + B64Url(signature);

var expires = DateTimeOffset.FromUnixTimeSeconds(now + lifetime).ToLocalTime();
Console.WriteLine($"Token gültig bis {expires:dd.MM.yyyy HH:mm}");

if (opts.TryGetValue("out", out var outPath))
{
    var js = $$"""
        // Erzeugt von MusicKitToken am {{DateTime.Now:dd.MM.yyyy}}, gültig bis {{expires:dd.MM.yyyy}}
        window.HS_CONFIG = {
          developerToken: "{{token}}",
          storefront: "de",
          appName: "HittingStar"
        };

        """;
    File.WriteAllText(outPath, js);
    Console.WriteLine($"config.js geschrieben: {Path.GetFullPath(outPath)}");
}
else
{
    Console.WriteLine();
    Console.WriteLine(token);
}
return 0;

static string B64Url(byte[] bytes) =>
    Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

static Dictionary<string, string> ParseArgs(string[] a)
{
    var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (int i = 0; i < a.Length; i++)
    {
        if (!a[i].StartsWith("--")) continue;
        var key = a[i][2..];
        var value = i + 1 < a.Length && !a[i + 1].StartsWith("--") ? a[++i] : "";
        result[key] = value;
    }
    return result;
}
