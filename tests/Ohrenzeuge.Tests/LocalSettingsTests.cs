using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Ohrenzeuge.Web.Configuration;

namespace Ohrenzeuge.Tests;

public sealed class LocalSettingsTests : IDisposable
{
    private const string EnvPrefix = "OZ_LOCALSETTINGS_TEST_";

    private readonly string _dir = Directory.CreateTempSubdirectory("ohrenzeuge-local-").FullName;

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(EnvPrefix + "MusicKit__KeyId", null);
        Directory.Delete(_dir, recursive: true);
    }

    private IConfiguration Build(string? localJson)
    {
        if (localJson is not null)
            File.WriteAllText(Path.Combine(_dir, LocalSettings.FileName), localJson);

        return new ConfigurationBuilder()
            .SetBasePath(_dir)
            .AddInMemoryCollection(new Dictionary<string, string?> { ["MusicKit:TeamId"] = "aus-appsettings", ["MusicKit:KeyId"] = "aus-appsettings" })
            .AddEnvironmentVariables(EnvPrefix)
            .AddLocalSettings()
            .Build();
    }

    [Fact]
    public void LocalFile_OverridesBaseSettings()
    {
        var config = Build("""{ "MusicKit": { "TeamId": "lokal" } }""");

        Assert.Equal("lokal", config["MusicKit:TeamId"]);
    }

    [Fact]
    public void EnvironmentVariables_StillWinOverLocalFile()
    {
        Environment.SetEnvironmentVariable(EnvPrefix + "MusicKit__KeyId", "aus-env");

        var config = Build("""{ "MusicKit": { "KeyId": "lokal" } }""");

        Assert.Equal("aus-env", config["MusicKit:KeyId"]);
    }

    // Regression: WebApplicationBuilder hat vorn schon DOTNET_-/ASPNETCORE_-Quellen. Die lokale Datei
    // muss trotzdem nach appsettings.json landen, sonst überschreiben dessen leere Werte sie.
    [Fact]
    public void LocalFile_OverridesAppSettings_InRealWebApplicationBuilder()
    {
        File.WriteAllText(Path.Combine(_dir, "appsettings.json"), """{ "MusicKit": { "TeamId": "" } }""");
        File.WriteAllText(Path.Combine(_dir, LocalSettings.FileName), """{ "MusicKit": { "TeamId": "lokal" } }""");

        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { ContentRootPath = _dir });
        builder.Configuration.AddLocalSettings();

        Assert.Equal("lokal", builder.Configuration["MusicKit:TeamId"]);
    }

    [Fact]
    public void MissingFile_IsFine()
    {
        var config = Build(null);

        Assert.Equal("aus-appsettings", config["MusicKit:TeamId"]);
    }
}
