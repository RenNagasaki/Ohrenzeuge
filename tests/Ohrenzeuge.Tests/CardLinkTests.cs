using System.Net;

namespace Ohrenzeuge.Tests;

/// <summary>Kartenlinks aus den QR-Codes (SPEC 8.4): /c/{slug}/{card} liefert die App aus.</summary>
public class CardLinkTests(OhrenzeugeFactory factory) : IClassFixture<OhrenzeugeFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Theory]
    [InlineData("/c/kino-serie/42")]
    [InlineData("/c/kino-serie/0042/")]
    [InlineData("/c/test-edition/1?ref=qr")]
    [InlineData("/c/gibt-es-nicht/1")]   // unbekannte Edition meldet das Frontend
    [InlineData("/c/kino-serie")]        // kaputter Link ebenso
    public async Task CardLink_ServesIndexHtml(string path)
    {
        var response = await _client.GetAsync(path);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(await _client.GetStringAsync("/index.html"), html);
        Assert.Equal("no-cache", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task IndexHtml_ResolvesRelativePathsFromRoot()
    {
        // Ohne <base href="/"> lädt /c/kino-serie/42 style.css und app.js unter /c/kino-serie/ und bricht.
        var html = await _client.GetStringAsync("/c/kino-serie/42");

        var baseAt = html.IndexOf("<base href=\"/\">", StringComparison.Ordinal);
        Assert.True(baseAt >= 0, "index.html braucht <base href=\"/\">");
        Assert.True(baseAt < html.IndexOf("href=\"manifest.webmanifest\"", StringComparison.Ordinal), "<base> muss vor dem ersten relativen Pfad stehen");
    }

    [Fact]
    public async Task CardLink_DoesNotRevealTheSong()
    {
        // Karte 1 von „Kino & Serie“ (End Title, Thomas Newman): Die ausgelieferte Seite ist für jede Karte gleich und nennt keinen Song.
        var html = await _client.GetStringAsync("/c/kino-serie/1");

        Assert.DoesNotContain("End Title", html);
        Assert.DoesNotContain("Thomas Newman", html);
    }

    [Fact]
    public async Task OtherUnknownPaths_StayNotFound()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/x/kino-serie/42")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/c/kino-serie/42")).StatusCode);
    }
}
