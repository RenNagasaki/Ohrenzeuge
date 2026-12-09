using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Ohrenzeuge.Tests;

/// <summary>Startet die App mit beiden Editionsordnern zusammengelegt in einem Temp-Ordner.</summary>
public class OhrenzeugeFactory : WebApplicationFactory<Program>
{
    private readonly string _editions = Directory.CreateTempSubdirectory("ohrenzeuge-editions-").FullName;

    /// <summary>Ordner für overrides.json dieser Instanz.</summary>
    public string DataPath => Path.Combine(_editions, "data");

    /// <summary>Leer = kein PIN-Schutz.</summary>
    protected virtual string AdminPin => "";

    /// <summary>Ordner für eigene Editionen; leer = keiner.</summary>
    protected virtual string CustomEditionsPath => "";

    /// <summary>Ordner für eigene Musikdateien; leer = keiner.</summary>
    protected virtual string AudioPath => "";

    /// <summary>Musik-Code; leer = Dateien gesperrt.</summary>
    protected virtual string MusicCode => "";

    public OhrenzeugeFactory()
    {
        File.Copy(TestPaths.KinoSerieFile, Path.Combine(_editions, "kino-serie.json"));
        foreach (var file in Directory.GetFiles(TestPaths.TestEditions, "*.json"))
            File.Copy(file, Path.Combine(_editions, Path.GetFileName(file)));
        File.WriteAllText(Path.Combine(_editions, "zz-kaputt.json"), "{ kein json");

        // Ein bereits abgelegtes Werkbild (Karte 1 und 2: „Die Verurteilten“).
        var images = Path.Combine(DataPath, "work-images", "files");
        Directory.CreateDirectory(images);
        File.WriteAllBytes(Path.Combine(images, "film-die-verurteilten-1994.jpg"), [0xFF, 0xD8, 0xFF]);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Zuletzt hinzugefügt, gewinnt also auch gegen user-secrets des Entwicklers.
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:EditionsPath"] = _editions,
            ["App:CustomEditionsPath"] = CustomEditionsPath,
            ["App:DataPath"] = DataPath,
            ["App:AdminPin"] = AdminPin,
            ["App:AudioPath"] = AudioPath,
            ["App:MusicCode"] = MusicCode,
            ["App:WorkImageLookup"] = "false",   // Tests gehen nie ins Netz
            ["App:Storefront"] = "de",
            ["MusicKit:TeamId"] = "",
            ["MusicKit:KeyId"] = "",
            ["MusicKit:PrivateKeyPath"] = "",
        }));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_editions))
            Directory.Delete(_editions, recursive: true);
    }
}

public class ApiTests(OhrenzeugeFactory factory) : IClassFixture<OhrenzeugeFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Healthz_ReportsLoadedEditions()
    {
        var json = await _client.GetFromJsonAsync<JsonElement>("/healthz");

        Assert.Equal("ok", json.GetProperty("status").GetString());
        Assert.Equal(2, json.GetProperty("editions").GetInt32());   // die kaputte Datei fehlt
    }

    [Fact]
    public async Task Editions_ListsSummariesWithoutCards()
    {
        var response = await _client.GetAsync("/api/editions");
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var ks = json.EnumerateArray().Single(e => e.GetProperty("slug").GetString() == "kino-serie");
        Assert.Equal("KS", ks.GetProperty("code").GetString());
        Assert.Equal("Kino & Serie", ks.GetProperty("name").GetString());
        Assert.Equal("#E8B04A", ks.GetProperty("color").GetString());
        Assert.Equal(602, ks.GetProperty("cardCount").GetInt32());
        Assert.Equal("Interpret und Film/Serie", ks.GetProperty("bonusText").GetString());
        Assert.False(ks.TryGetProperty("cards", out _));
        var test = json.EnumerateArray().Single(e => e.GetProperty("slug").GetString() == "test-edition");
        Assert.Equal("Titel und Interpret", test.GetProperty("bonusText").GetString());   // Standard ohne Feld
    }

    [Fact]
    public async Task Cards_ReturnsCardsOfEdition()
    {
        var json = await _client.GetFromJsonAsync<JsonElement>("/api/editions/kino-serie/cards");

        Assert.Equal(602, json.GetArrayLength());
        var first = json[0];
        Assert.Equal(1, first.GetProperty("card").GetInt32());
        Assert.Equal("End Title", first.GetProperty("title").GetString());
        Assert.Equal("Thomas Newman", first.GetProperty("artist").GetString());
        Assert.Equal(1994, first.GetProperty("year").GetInt32());
        Assert.Equal(1988, json[3].GetProperty("year").GetInt32());       // Songjahr, für die Apple-Suche
        Assert.Equal(1999, json[3].GetProperty("playYear").GetInt32());   // Werkjahr, weil "yearFrom": "work"
        Assert.Equal("Die Verurteilten", first.GetProperty("work").GetString());
        Assert.Equal(JsonValueKind.Null, first.GetProperty("appleId").ValueKind);
        Assert.Matches(@"^work-images/film-die-verurteilten-1994\.jpg\?v=\d+$", first.GetProperty("workImage").GetString());
        Assert.Equal(JsonValueKind.Null, json[2].GetProperty("workImage").ValueKind);   // Werk ohne Bild
    }

    [Fact]
    public async Task WorkImage_IsServedWithCacheHeader()
    {
        var cards = await _client.GetFromJsonAsync<JsonElement>("/api/editions/kino-serie/cards");

        var response = await _client.GetAsync("/" + cards[0].GetProperty("workImage").GetString());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/jpeg", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal([0xFF, 0xD8, 0xFF], await response.Content.ReadAsByteArrayAsync());
        Assert.Contains("max-age", response.Headers.CacheControl?.ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/work-images/../work-images/sources.json")).StatusCode);
    }

    [Fact]
    public async Task Cards_EditionWithoutWork()
    {
        var json = await _client.GetFromJsonAsync<JsonElement>("/api/editions/test-edition/cards");

        Assert.Equal([1, 2, 42], json.EnumerateArray().Select(c => c.GetProperty("card").GetInt32()));
        Assert.All(json.EnumerateArray(), c => Assert.Equal(JsonValueKind.Null, c.GetProperty("work").ValueKind));
        Assert.Equal("1440833098", json[2].GetProperty("appleId").GetString());
        Assert.Equal("dQw4w9WgXcQ", json[0].GetProperty("youTubeId").GetString());
        Assert.Equal(JsonValueKind.Null, json[1].GetProperty("youTubeId").ValueKind);
    }

    [Fact]
    public async Task Cards_UnknownEdition_Returns404WithGermanError()
    {
        var response = await _client.GetAsync("/api/editions/gibt-es-nicht/cards");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("gibt es nicht", json.GetProperty("error").GetString());
    }

    [Fact]
    public async Task UnknownApiPath_ReturnsJsonError()
    {
        var response = await _client.GetAsync("/api/unbekannt");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(json.TryGetProperty("error", out _));
    }

    [Fact]
    public async Task Token_WithoutKey_Returns503WithGermanError()
    {
        var response = await _client.GetAsync("/api/musickit/token");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("nicht eingerichtet", json.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Root_ServesOhrenzeugeFrontend()
    {
        var html = await _client.GetStringAsync("/");

        Assert.Contains("<title>Ohrenzeuge</title>", html);
        Assert.DoesNotContain("HittingStar", html);
        Assert.DoesNotContain("config.js", html);
    }
}
