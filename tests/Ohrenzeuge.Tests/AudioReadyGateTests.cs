using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Ohrenzeuge.Web.Audio;
using Ohrenzeuge.Web.Editions;

namespace Ohrenzeuge.Tests;

/// <summary>Musikdateien, deren Einlesen erst auf Zuruf fertig wird.</summary>
public sealed class PendingAudioLibrary : IAudioLibrary
{
    public TaskCompletionSource Scan { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task Ready => Scan.Task;
    public string? Root => "/audio";
    public AudioTrack? Find(string slug, int card) => null;
    public int CountFiles(Edition edition) => 0;
}

/// <summary>Einlesen der Musikdateien im Hintergrund: der Server antwortet auf /healthz sofort, /api wartet.</summary>
public class PendingAudioFactory : OhrenzeugeFactory
{
    public PendingAudioLibrary Library { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:AudioScanWait"] = "00:00:00.3",
        }));
        builder.ConfigureTestServices(services => services.AddSingleton<IAudioLibrary>(Library));
    }
}

public class AudioReadyGateTests(PendingAudioFactory factory) : IClassFixture<PendingAudioFactory>
{
    [Fact]
    public async Task WhileScanning_HealthAnswersAndApiGets503_ThenApiWorks()
    {
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/healthz")).StatusCode);

        var pending = await client.GetAsync("/api/editions");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, pending.StatusCode);
        Assert.Equal("10", pending.Headers.GetValues("Retry-After").Single());
        var body = await pending.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(AudioReadyGate.Error, body.GetProperty("error").GetString());

        var waiting = client.GetAsync("/api/editions");
        factory.Library.Scan.SetResult();
        Assert.Equal(HttpStatusCode.OK, (await waiting).StatusCode);
    }
}
