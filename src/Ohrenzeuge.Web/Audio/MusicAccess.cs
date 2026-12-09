using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Configuration;

namespace Ohrenzeuge.Web.Audio;

/// <summary>Musik-Code und Cookie (SPEC 18.1): Ohne gültiges Cookie gelten eigene Musikdateien als nicht vorhanden.</summary>
public interface IMusicAccess
{
    /// <summary><c>App:MusicCode</c> ist gesetzt. Sonst sind die Dateien gesperrt (nicht offen).</summary>
    bool Configured { get; }

    bool IsUnlocked(HttpContext context);

    bool CheckCode(string code);

    void IssueCookie(HttpContext context);
}

/// <summary>
/// Das Cookie trägt Ausstellzeit und einen Fingerabdruck des Musik-Codes, geschützt über ASP.NET Data Protection.
/// Ein neuer Musik-Code macht damit alle alten Cookies ungültig. HttpOnly und SameSite=Strict; ein Cookie statt
/// Header, weil ein &lt;audio&gt;-Element keine eigenen Header schickt.
/// </summary>
public sealed class MusicAccess(IOptionsMonitor<AppOptions> options, IDataProtectionProvider protection, TimeProvider time)
    : IMusicAccess
{
    public const string CookieName = "oz-music-access";

    /// <summary>Cookie bis 11b: nur unter /api, erreichte den Raum-Hub nicht. Wird beim Freischalten gelöscht.</summary>
    private const string OldCookieName = "oz-music";
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(180);

    private readonly IDataProtector _protector = protection.CreateProtector("Ohrenzeuge.MusicCookie.v1");

    private string? Code => string.IsNullOrWhiteSpace(options.CurrentValue.MusicCode) ? null : options.CurrentValue.MusicCode.Trim();

    public bool Configured => Code is not null;

    public bool CheckCode(string code) =>
        Code is { } expected
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(code.Trim()), Encoding.UTF8.GetBytes(expected));

    public bool IsUnlocked(HttpContext context)
    {
        if (Code is not { } code || !context.Request.Cookies.TryGetValue(CookieName, out var cookie))
            return false;
        try
        {
            var parts = _protector.Unprotect(cookie).Split('|');
            return parts.Length == 2
                && long.TryParse(parts[0], out var issued)
                && time.GetUtcNow() - DateTimeOffset.FromUnixTimeSeconds(issued) < Lifetime
                && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(parts[1]), Encoding.ASCII.GetBytes(Fingerprint(code)));
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    public void IssueCookie(HttpContext context)
    {
        var value = _protector.Protect($"{time.GetUtcNow().ToUnixTimeSeconds()}|{Fingerprint(Code!)}");
        context.Response.Cookies.Append(CookieName, value, new CookieOptions
        {
            HttpOnly = true,
            Secure = context.Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = "/",   // auch für den Raum-Hub (/hub/rooms): room.files hängt am Cookie des Eröffnenden
            MaxAge = Lifetime,
            IsEssential = true,
        });
        context.Response.Cookies.Delete(OldCookieName, new CookieOptions { Path = "/api" });
    }

    private static string Fingerprint(string code) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(code)), 0, 16);
}
