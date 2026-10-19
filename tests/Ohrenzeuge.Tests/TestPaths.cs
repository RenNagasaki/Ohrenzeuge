namespace Ohrenzeuge.Tests;

internal static class TestPaths
{
    /// <summary>Repository-Wurzel (Ordner mit Ohrenzeuge.sln).</summary>
    public static string RepoRoot { get; } = FindRepoRoot();

    /// <summary>Echte Editionen aus data/editions.</summary>
    public static string RealEditions => Path.Combine(RepoRoot, "data", "editions");

    public static string KinoSerieFile => Path.Combine(RealEditions, "kino-serie.json");

    public static string VideospieleFile => Path.Combine(RealEditions, "videospiele.json");

    /// <summary>Test-Edition (ohne work), ins Ausgabeverzeichnis kopiert.</summary>
    public static string TestEditions => Path.Combine(AppContext.BaseDirectory, "TestData", "editions");

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Ohrenzeuge.sln")))
                return dir.FullName;
        }

        throw new InvalidOperationException("Ohrenzeuge.sln nicht gefunden.");
    }
}
