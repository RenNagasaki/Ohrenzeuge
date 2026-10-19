using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Ohrenzeuge.Web.Favorites;

/// <summary>Cookie <c>oz-favorites</c> (SPEC 19.1): Das Gerät bleibt bei seiner Favoritenliste angemeldet.</summary>
public interface IFavoriteAccess
{
    /// <summary>Listen-ID aus einem gültigen Cookie, sonst <c>null</c>. Ob es die Liste noch gibt, prüft der Aufrufer.</summary>
    string? ListId(HttpContext context);

    void IssueCookie(HttpContext context, string listId);

    void ClearCookie(HttpContext context);
}

/// <summary>
/// Inhalt: Ausstellzeit und Listen-ID, geschützt über ASP.NET Data Protection (dieselben Schlüssel wie das Musik-Cookie).
/// Eine gelöschte Liste macht das Cookie wertlos, weil ihre ID nie wieder vergeben wird.
/// </summary>
public sealed class FavoriteAccess(IDataProtectionProvider protection, TimeProvider time) : IFavoriteAccess
{
    public const string CookieName = "oz-favorites";
    public const string CookiePath = "/api/favorites";
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(365);

    private readonly IDataProtector _protector = protection.CreateProtector("Ohrenzeuge.FavoritesCookie.v1");

    public string? ListId(HttpContext context)
    {
        if (!context.Request.Cookies.TryGetValue(CookieName, out var cookie))
            return null;
        try
        {
            var parts = _protector.Unprotect(cookie).Split('|');
            return parts.Length == 2
                   && long.TryParse(parts[0], out var issued)
                   && time.GetUtcNow() - DateTimeOffset.FromUnixTimeSeconds(issued) < Lifetime
                ? parts[1]
                : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    public void IssueCookie(HttpContext context, string listId) =>
        context.Response.Cookies.Append(CookieName, _protector.Protect($"{time.GetUtcNow().ToUnixTimeSeconds()}|{listId}"),
            Options(context, Lifetime));

    public void ClearCookie(HttpContext context) => context.Response.Cookies.Delete(CookieName, Options(context, null));

    private static CookieOptions Options(HttpContext context, TimeSpan? maxAge) => new()
    {
        HttpOnly = true,
        Secure = context.Request.IsHttps,
        SameSite = SameSiteMode.Strict,
        Path = CookiePath,
        MaxAge = maxAge,
        IsEssential = true,
    };
}
