using System.Net.Http.Json;
using System.Text.Json;

namespace Ohrenzeuge.Tests;

/// <summary>Standard-Editionen wie <see cref="OhrenzeugeFactory"/>, dazu ein Ordner mit eigenen Editionen (SPEC 4.5).</summary>
public sealed class CustomEditionsFactory : OhrenzeugeFactory
{
    protected override string CustomEditionsPath => Path.Combine(DataPath, "editions-custom");

    public CustomEditionsFactory()
    {
        Directory.CreateDirectory(CustomEditionsPath);
        // Ersetzt die Standard-Test-Edition (gleicher slug, andere Karten).
        File.WriteAllText(Path.Combine(CustomEditionsPath, "test-edition.json"), """
            { "slug": "test-edition", "code": "TE", "name": "Test-Edition (Server)", "color": "#4A90E2",
              "cards": [ { "card": 7, "title": "Server-Song", "artist": "Band", "year": 2001 } ] }
            """);
        File.WriteAllText(Path.Combine(CustomEditionsPath, "weihnachten.json"), """
            { "slug": "weihnachten", "code": "WE", "name": "Weihnachten", "color": "#B22222",
              "cards": [ { "card": 1, "title": "Song", "artist": "Chor", "year": 1990 } ] }
            """);
        // Kürzel der Standard-Edition „Kino & Serie“ mit anderem slug: wird übersprungen.
        File.WriteAllText(Path.Combine(CustomEditionsPath, "zz-kuerzel.json"), """
            { "slug": "kuerzel", "code": "KS", "name": "Doppeltes Kürzel", "color": "#000000",
              "cards": [ { "card": 1, "title": "Song", "artist": "Band", "year": 1990 } ] }
            """);
    }
}

public class CustomEditionsTests(CustomEditionsFactory factory) : IClassFixture<CustomEditionsFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Editions_CombineStandardAndCustom()
    {
        var json = await _client.GetFromJsonAsync<JsonElement>("/api/editions");
        var editions = json.EnumerateArray().ToDictionary(e => e.GetProperty("slug").GetString()!, e => e);

        Assert.Equal(["kino-serie", "test-edition", "weihnachten"], editions.Keys.Order());
        Assert.Equal("Test-Edition (Server)", editions["test-edition"].GetProperty("name").GetString());
        Assert.Equal("KS", editions["kino-serie"].GetProperty("code").GetString());

        var health = await _client.GetFromJsonAsync<JsonElement>("/healthz");
        Assert.Equal(3, health.GetProperty("editions").GetInt32());
    }

    [Fact]
    public async Task ReplacedEdition_ServesOnlyCustomCards()
    {
        var cards = await _client.GetFromJsonAsync<JsonElement>("/api/editions/test-edition/cards");

        Assert.Equal([7], cards.EnumerateArray().Select(c => c.GetProperty("card").GetInt32()));
    }
}
