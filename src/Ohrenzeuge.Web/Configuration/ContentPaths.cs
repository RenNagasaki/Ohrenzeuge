namespace Ohrenzeuge.Web.Configuration;

/// <summary>Löst konfigurierte Pfade auf: absolute bleiben, relative gelten ab dem Content-Root.</summary>
public static class ContentPaths
{
    public static string Resolve(string contentRoot, string path) =>
        Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(contentRoot, path));
}
