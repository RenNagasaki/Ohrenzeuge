using System.Text.Json;

namespace Ohrenzeuge.Web.Configuration;

/// <summary>
/// JSON-Dateien im Daten-Volume (overrides.json, favorites.json): atomar schreiben (temporäre Datei, dann umbenennen)
/// und eine unlesbare Datei zur Rettung von Hand beiseitelegen statt sie zu überschreiben.
/// </summary>
public static class AtomicJsonFile
{
    public static void Write<T>(string path, T value, JsonSerializerOptions options)
    {
        var temp = path + $".{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, value, options);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    /// <summary>Verschiebt <paramref name="path"/> nach <c>{name}.kaputt-{Zeit}.json</c> daneben und liefert den neuen Pfad.</summary>
    public static string SetAside(string path)
    {
        var backup = Path.Combine(Path.GetDirectoryName(path)!,
            $"{Path.GetFileNameWithoutExtension(path)}.kaputt-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json");
        File.Move(path, backup);
        return backup;
    }
}
