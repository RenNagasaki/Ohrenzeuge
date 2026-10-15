using Ohrenzeuge.Web.Configuration;

namespace Ohrenzeuge.Web.Hosting;

/// <summary>Adresse für QR-Codes und geteilte Links (Karten, Räume).</summary>
public static class PublicUrl
{
    /// <summary><c>App:PublicBaseUrl</c>, ohne sie die Adresse, unter der die Anfrage gerade ankommt (hinter dem Proxy per Forwarded Headers).</summary>
    public static string Base(AppOptions options, HttpRequest request) =>
        (options.PublicBaseUrl is { Length: > 0 } configured
            ? configured
            : $"{request.Scheme}://{request.Host}{request.PathBase}").TrimEnd('/');
}
