namespace Ohrenzeuge.Web.Hosting;

/// <summary>
/// Cache-Control für die Dateien aus wwwroot (SPEC 10). Die Dateinamen tragen keine Version, deshalb
/// prüfen Browser und Proxys App-Hülle und Skripte bei jedem Abruf neu (per ETag, meist 304).
/// Sonst könnte nach einem Update eine neue index.html mit einem alten app.js zusammentreffen.
/// </summary>
public static class StaticCachePolicy
{
    public const string Revalidate = "no-cache";
    public const string Icons = "public, max-age=86400";

    public static string For(string requestPath) =>
        requestPath.StartsWith("/icons/", StringComparison.OrdinalIgnoreCase) ? Icons : Revalidate;
}
