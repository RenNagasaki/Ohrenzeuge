using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Ohrenzeuge.Tests;

/// <summary>
/// Eigene Edition „musik“ mit MP3-Dateien (SPEC 18): 1 mit Tags und Bild, 2 im Unterordner mit Cover-Datei daneben,
/// 3 Datei fehlt (Apple-ID als Rückfall), 4 nur Apple-ID, 5 keine MP3, 6 mit Bild (nur für das Übernehmen).
/// </summary>
public class MusicFactory : OhrenzeugeFactory
{
    public const string Code = "geheim-123";
    public const string SecretTitle = "Geheimer Titel";

    protected override string CustomEditionsPath => Path.Combine(DataPath, "editions-custom");
    protected override string AudioPath => Path.Combine(DataPath, "audio");
    protected override string MusicCode => Code;

    public Mp3Builder Card1 { get; } = new Mp3Builder()
        .Text("TIT2", SecretTitle).Text("TPE1", "Geheime Band").Text("TALB", "Ein Album").Text("TYER", "1994")
        .Picture(Mp3Builder.Jpeg).Ape(SecretTitle).Id3v1(SecretTitle);

    public MusicFactory()
    {
        Directory.CreateDirectory(CustomEditionsPath);
        File.WriteAllText(Path.Combine(CustomEditionsPath, "musik.json"), """
            { "slug": "musik", "code": "MU", "name": "Musik", "color": "#4A90E2",
              "cards": [
                { "card": 1, "title": "Eins", "artist": "Band", "year": 1990, "audio": "Geheime Band - Geheimer Titel.mp3" },
                { "card": 2, "title": "Zwei", "artist": "Band", "year": 1991, "audio": "cd1/02.mp3" },
                { "card": 3, "title": "Drei", "artist": "Band", "year": 1992, "audio": "fehlt.mp3", "appleId": "333" },
                { "card": 4, "title": "Vier", "artist": "Band", "year": 1993, "appleId": "444" },
                { "card": 5, "title": "Fünf", "artist": "Band", "year": 1994, "audio": "kaputt.mp3" },
                { "card": 6, "title": "Sechs", "artist": "Band", "year": 1995, "audio": "06.mp3" }
              ] }
            """);
        var folder = Path.Combine(AudioPath, "musik");
        Card1.WriteTo(Path.Combine(folder, "Geheime Band - Geheimer Titel.mp3"));
        new Mp3Builder().Frames(50).WriteTo(Path.Combine(folder, "cd1", "02.mp3"));
        File.WriteAllBytes(Path.Combine(folder, "cd1", "02.jpg"), Mp3Builder.Jpeg);
        File.WriteAllText(Path.Combine(folder, "kaputt.mp3"), "keine MP3");
        new Mp3Builder().Picture(Mp3Builder.Png).WriteTo(Path.Combine(folder, "06.mp3"));
    }
}

public class MusicApiTests(MusicFactory factory) : IClassFixture<MusicFactory>
{
    private async Task<HttpClient> UnlockedClient()
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/music/unlock", new { code = MusicFactory.Code });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    [Fact]
    public async Task Unlock_SetsCookie()
    {
        var client = factory.CreateClient();
        var before = await client.GetFromJsonAsync<JsonElement>("/api/music");
        Assert.True(before.GetProperty("configured").GetBoolean());
        Assert.False(before.GetProperty("unlocked").GetBoolean());

        var wrong = await client.PostAsJsonAsync("/api/music/unlock", new { code = "falsch" });
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Contains("falsch", (await wrong.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());

        var right = await client.PostAsJsonAsync("/api/music/unlock", new { code = MusicFactory.Code });
        Assert.Equal(HttpStatusCode.OK, right.StatusCode);
        var cookie = Assert.Single(right.Headers.GetValues("Set-Cookie"), c => c.StartsWith("oz-music-access="));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/;", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(right.Headers.GetValues("Set-Cookie"), c => c.StartsWith("oz-music=;") && c.Contains("path=/api"));

        var after = await client.GetFromJsonAsync<JsonElement>("/api/music");
        Assert.True(after.GetProperty("unlocked").GetBoolean());
    }

    [Fact]
    public async Task ForgedCookie_IsRejected()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Cookie", "oz-music-access=gefaelscht");

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/editions/musik/cards/1/audio")).StatusCode);
    }

    [Fact]
    public async Task Audio_WithoutCode_Is401()
    {
        var response = await factory.CreateClient().GetAsync("/api/editions/musik/cards/1/audio");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("Musik-Code", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Audio_IsServedWithoutTags()
    {
        var client = await UnlockedClient();

        var response = await client.GetAsync("/api/editions/musik/cards/1/audio");
        var body = await response.Content.ReadAsByteArrayAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("audio/mpeg", response.Content.Headers.ContentType?.MediaType);
        Assert.Null(response.Content.Headers.ContentDisposition);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(factory.Card1.AudioBytes(), body);
        var text = Encoding.Latin1.GetString(body);
        Assert.DoesNotContain("ID3", text);
        Assert.DoesNotContain("TAG", text);
        Assert.DoesNotContain("APETAGEX", text);
    }

    [Fact]
    public async Task Audio_AnswersRangeRequests()
    {
        var client = await UnlockedClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/editions/musik/cards/1/audio");
        request.Headers.Range = new RangeHeaderValue(1000, 1099);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
        Assert.Equal(factory.Card1.AudioBytes()[1000..1100], await response.Content.ReadAsByteArrayAsync());
        Assert.Equal(factory.Card1.AudioBytes().Length, response.Content.Headers.ContentRange?.Length);
    }

    [Fact]
    public async Task Audio_MissingOrBrokenFile_Is404()
    {
        var client = await UnlockedClient();

        foreach (var card in new[] { 3, 4, 5 })
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/editions/musik/cards/{card}/audio")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/editions/musik/cards/99/audio")).StatusCode);
    }

    [Fact]
    public async Task Cards_ReportAudioOnlyWithCode()
    {
        var locked = await factory.CreateClient().GetFromJsonAsync<JsonElement>("/api/editions/musik/cards");
        Assert.All(locked.EnumerateArray(), c => Assert.False(c.GetProperty("hasAudio").GetBoolean()));

        var cards = (await (await UnlockedClient()).GetFromJsonAsync<JsonElement>("/api/editions/musik/cards"))
            .EnumerateArray().ToDictionary(c => c.GetProperty("card").GetInt32());
        Assert.True(cards[1].GetProperty("hasAudio").GetBoolean());
        Assert.Equal(100 * Mp3Builder.FrameLength * 8 * 1000 / 128000, cards[1].GetProperty("durationMs").GetInt32());
        Assert.True(cards[2].GetProperty("hasCover").GetBoolean());
        Assert.False(cards[3].GetProperty("hasAudio").GetBoolean());   // Datei fehlt: Apple
        Assert.Equal("333", cards[3].GetProperty("appleId").GetString());
        Assert.Equal(JsonValueKind.Null, cards[3].GetProperty("durationMs").ValueKind);
        Assert.False(cards[5].GetProperty("hasAudio").GetBoolean());   // keine MP3
        Assert.All(cards.Values, c => Assert.DoesNotContain(c.EnumerateObject(), p => p.Name == "audio"));
    }

    [Fact]
    public async Task Editions_CountFilesAndPlayable()
    {
        static JsonElement Musik(JsonElement all) => all.EnumerateArray().Single(e => e.GetProperty("slug").GetString() == "musik");

        var locked = Musik(await factory.CreateClient().GetFromJsonAsync<JsonElement>("/api/editions"));
        var unlocked = Musik(await (await UnlockedClient()).GetFromJsonAsync<JsonElement>("/api/editions"));

        Assert.Equal(3, locked.GetProperty("fileCount").GetInt32());       // 1, 2, 6
        Assert.Equal(2, locked.GetProperty("playableCount").GetInt32());   // nur Apple: 3, 4
        Assert.Equal(5, unlocked.GetProperty("playableCount").GetInt32()); // 1, 2, 3, 4, 6
    }

    [Fact]
    public async Task Details_ComeFromTags()
    {
        var client = await UnlockedClient();

        var one = await client.GetFromJsonAsync<JsonElement>("/api/editions/musik/cards/1/details");
        Assert.Equal("Ein Album", one.GetProperty("album").GetString());
        Assert.Equal(1994, one.GetProperty("releaseYear").GetInt32());

        var two = await client.GetFromJsonAsync<JsonElement>("/api/editions/musik/cards/2/details");
        Assert.Equal(JsonValueKind.Null, two.GetProperty("album").ValueKind);   // keine Tags: Gerät fragt Apple
        Assert.Equal("api/editions/musik/cards/2/cover", two.GetProperty("cover").GetString());

        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/editions/musik/cards/1/details")).StatusCode);
    }

    [Fact]
    public async Task Cover_SidecarFileIsServed()
    {
        var response = await (await UnlockedClient()).GetAsync("/api/editions/musik/cards/2/cover");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/jpeg", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Mp3Builder.Jpeg, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task ExtractCovers_TakesEmbeddedPictures()
    {
        var client = await UnlockedClient();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/editions/musik/cards/6/cover")).StatusCode);

        var result = await (await client.PostAsync("/api/editions/musik/covers/extract", null)).Content.ReadFromJsonAsync<JsonElement>();

        // Nur dieser Test übernimmt: 1 und 6 aus den Tags, 2 hat schon eine Cover-Datei.
        Assert.Equal(2, result.GetProperty("extracted").GetInt32());
        Assert.Equal(1, result.GetProperty("existing").GetInt32());
        Assert.Equal(0, result.GetProperty("noPicture").GetInt32());
        var six = await client.GetAsync("/api/editions/musik/cards/6/cover");
        Assert.Equal("image/png", six.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Mp3Builder.Png, await six.Content.ReadAsByteArrayAsync());
        Assert.True(File.Exists(Path.Combine(factory.DataPath, "covers", "musik", "6.png")));

        var again = await (await client.PostAsync("/api/editions/musik/covers/extract", null)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, again.GetProperty("extracted").GetInt32());
        Assert.Equal(3, again.GetProperty("existing").GetInt32());
    }
}

public class MusicWithoutCodeTests(OhrenzeugeFactory factory) : IClassFixture<OhrenzeugeFactory>
{
    [Fact]
    public async Task Unlock_WithoutConfiguredCode_Is503()
    {
        var client = factory.CreateClient();

        var status = await client.GetFromJsonAsync<JsonElement>("/api/music");
        var response = await client.PostAsJsonAsync("/api/music/unlock", new { code = "egal" });

        Assert.False(status.GetProperty("configured").GetBoolean());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}
