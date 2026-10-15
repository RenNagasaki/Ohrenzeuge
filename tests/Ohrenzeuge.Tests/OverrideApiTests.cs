using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ohrenzeuge.Web.Overrides;

namespace Ohrenzeuge.Tests;

/// <summary>Wie <see cref="OhrenzeugeFactory"/>, aber mit gesetzter Admin-PIN.</summary>
public sealed class PinProtectedFactory : OhrenzeugeFactory
{
    public const string Pin = "4711";

    protected override string AdminPin => Pin;
}

// Eigene Fixture je Klasse = eigener Datenordner. Die Tests einer Klasse nutzen verschiedene Karten.
public class OverrideApiTests(OhrenzeugeFactory factory) : IClassFixture<OhrenzeugeFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    private static string Url(string slug, int card) => $"/api/editions/{slug}/cards/{card}/apple-id";

    private async Task<JsonElement> GetCard(string slug, int card)
    {
        var cards = await _client.GetFromJsonAsync<JsonElement>($"/api/editions/{slug}/cards");
        return cards.EnumerateArray().Single(c => c.GetProperty("card").GetInt32() == card);
    }

    [Fact]
    public async Task Put_IsMergedIntoCards()
    {
        var response = await _client.PutAsJsonAsync(Url("kino-serie", 10), new { appleId = "1000000010", source = "auto" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("1000000010", body.GetProperty("appleId").GetString());
        Assert.Equal("auto", body.GetProperty("appleIdSource").GetString());

        var card = await GetCard("kino-serie", 10);
        Assert.Equal("1000000010", card.GetProperty("appleId").GetString());
        Assert.Equal("auto", card.GetProperty("appleIdSource").GetString());
        Assert.True(File.Exists(Path.Combine(factory.DataPath, JsonFileOverrideStore.FileName)));
    }

    [Fact]
    public async Task CardsWithoutOverride_HaveNullSource()
    {
        var card = await GetCard("kino-serie", 1);

        Assert.Equal(JsonValueKind.Null, card.GetProperty("appleIdSource").ValueKind);
    }

    [Fact]
    public async Task Auto_DoesNotReplaceManual_Returns409WithCurrent()
    {
        await _client.PutAsJsonAsync(Url("kino-serie", 11), new { appleId = "111", source = "manual" });

        var response = await _client.PutAsJsonAsync(Url("kino-serie", 11), new { appleId = "222", source = "auto" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("manuelle Zuordnung", body.GetProperty("error").GetString());
        Assert.Equal("111", body.GetProperty("appleId").GetString());
        Assert.Equal("111", (await GetCard("kino-serie", 11)).GetProperty("appleId").GetString());
    }

    [Fact]
    public async Task Manual_ReplacesAuto()
    {
        await _client.PutAsJsonAsync(Url("kino-serie", 12), new { appleId = "111", source = "auto" });
        await _client.PutAsJsonAsync(Url("kino-serie", 12), new { appleId = "333", source = "manual" });

        var card = await GetCard("kino-serie", 12);
        Assert.Equal("333", card.GetProperty("appleId").GetString());
        Assert.Equal("manual", card.GetProperty("appleIdSource").GetString());
    }

    [Fact]
    public async Task SameNumber_InOtherEdition_IsUnaffected()
    {
        await _client.PutAsJsonAsync(Url("kino-serie", 2), new { appleId = "999", source = "manual" });

        var card = await GetCard("test-edition", 2);
        Assert.Equal(JsonValueKind.Null, card.GetProperty("appleId").ValueKind);
    }

    [Fact]
    public async Task Delete_FallsBackToEditionAppleId()
    {
        await _client.PutAsJsonAsync(Url("test-edition", 42), new { appleId = "555", source = "manual" });
        Assert.Equal("555", (await GetCard("test-edition", 42)).GetProperty("appleId").GetString());

        var response = await _client.DeleteAsync(Url("test-edition", 42));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("1440833098", body.GetProperty("appleId").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("appleIdSource").ValueKind);
        Assert.Equal("1440833098", (await GetCard("test-edition", 42)).GetProperty("appleId").GetString());
    }

    [Fact]
    public async Task Delete_WithoutOverride_IsOk()
    {
        var response = await _client.DeleteAsync(Url("kino-serie", 13));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("kino-serie", 99999, "gibt es nicht")]
    [InlineData("gibt-es-nicht", 1, "gibt es nicht")]
    public async Task Put_UnknownCardOrEdition_Returns404(string slug, int card, string expected)
    {
        var response = await _client.PutAsJsonAsync(Url(slug, card), new { appleId = "1", source = "manual" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(expected, body.GetProperty("error").GetString());
    }

    [Theory]
    [InlineData(null, "manual")]
    [InlineData("", "manual")]
    [InlineData("12 34", "manual")]
    [InlineData("<script>", "manual")]
    [InlineData("123", null)]
    [InlineData("123", "irgendwas")]
    public async Task Put_InvalidBody_Returns400(string? appleId, string? source)
    {
        var response = await _client.PutAsJsonAsync(Url("kino-serie", 14), new { appleId, source });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.TryGetProperty("error", out _));
    }

    [Fact]
    public async Task WithoutPinConfigured_NoHeaderNeeded()
    {
        var response = await _client.PutAsJsonAsync(Url("kino-serie", 15), new { appleId = "1", source = "manual" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}

public class AdminPinTests(PinProtectedFactory factory) : IClassFixture<PinProtectedFactory>
{
    private const string Url = "/api/editions/kino-serie/cards/20/apple-id";

    private readonly HttpClient _client = factory.CreateClient();

    private static HttpRequestMessage Request(HttpMethod method, string? pin)
    {
        var request = new HttpRequestMessage(method, Url);
        if (method == HttpMethod.Put)
            request.Content = JsonContent.Create(new { appleId = "123", source = "manual" });
        if (pin is not null)
            request.Headers.Add(AdminPinFilter.HeaderName, pin);
        return request;
    }

    public static TheoryData<string> Methods => ["PUT", "DELETE"];

    [Theory]
    [MemberData(nameof(Methods))]
    public async Task MissingPin_Returns401(string method)
    {
        var response = await _client.SendAsync(Request(new HttpMethod(method), null));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("Admin-PIN", body.GetProperty("error").GetString());
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public async Task WrongPin_Returns401(string method)
    {
        var response = await _client.SendAsync(Request(new HttpMethod(method), "0000"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("falsch", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task CorrectPin_AllowsWrites()
    {
        var put = await _client.SendAsync(Request(HttpMethod.Put, PinProtectedFactory.Pin));
        var delete = await _client.SendAsync(Request(HttpMethod.Delete, PinProtectedFactory.Pin));

        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Equal(HttpStatusCode.OK, delete.StatusCode);
    }

    [Fact]
    public async Task Reads_NeedNoPin()
    {
        var response = await _client.GetAsync("/api/editions/kino-serie/cards");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}

/// <summary>Eigene Fixture, weil die Zähler sonst von den Schreibtests der anderen Klassen abhängen.</summary>
public class PlayableCountTests(OhrenzeugeFactory factory) : IClassFixture<OhrenzeugeFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    private async Task<int> Playable(string slug)
    {
        var json = await _client.GetFromJsonAsync<JsonElement>("/api/editions");
        return json.EnumerateArray().Single(e => e.GetProperty("slug").GetString() == slug).GetProperty("playableCount").GetInt32();
    }

    [Fact]
    public async Task CountsEditionIdsAndOverrides_NotRemovedOnes()
    {
        Assert.Equal(0, await Playable("kino-serie"));
        Assert.Equal(1, await Playable("test-edition"));   // Karte 42 hat eine appleId in der Datei

        await _client.PutAsJsonAsync("/api/editions/test-edition/cards/1/apple-id", new { appleId = "1", source = "auto" });
        await _client.PutAsJsonAsync("/api/editions/test-edition/cards/42/apple-id", new { appleId = "2", source = "manual" });
        Assert.Equal(2, await Playable("test-edition"));   // 42 zählt nur einmal

        await _client.DeleteAsync("/api/editions/test-edition/cards/1/apple-id");
        Assert.Equal(1, await Playable("test-edition"));
        Assert.Equal(0, await Playable("kino-serie"));     // gleiche Nummer, andere Edition
    }
}
