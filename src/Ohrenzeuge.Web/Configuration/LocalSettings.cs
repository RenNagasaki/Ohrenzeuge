using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Json;

namespace Ohrenzeuge.Web.Configuration;

/// <summary>
/// Optionale, gitignorte Datei für lokale Geheimnisse (Alternative zu dotnet user-secrets).
/// Wird vor den Umgebungsvariablen einsortiert: Sie schlägt appsettings.json und user-secrets,
/// Umgebungsvariablen (Docker) und Kommandozeile gewinnen aber weiterhin.
/// Maßgeblich ist die LETZTE Umgebungsvariablen-Quelle: WebApplicationBuilder hat ganz vorn schon
/// die präfixierten Quellen DOTNET_ und ASPNETCORE_; davor einsortiert würde appsettings.json die Datei überschreiben.
/// </summary>
public static class LocalSettings
{
    public const string FileName = "appsettings.Local.json";

    public static IConfigurationBuilder AddLocalSettings(this IConfigurationBuilder builder, string path = FileName)
    {
        var source = new JsonConfigurationSource { Path = path, Optional = true, ReloadOnChange = true };
        var envIndex = builder.Sources.ToList().FindLastIndex(s => s is EnvironmentVariablesConfigurationSource);
        if (envIndex < 0) builder.Sources.Add(source);
        else builder.Sources.Insert(envIndex, source);
        return builder;
    }
}
