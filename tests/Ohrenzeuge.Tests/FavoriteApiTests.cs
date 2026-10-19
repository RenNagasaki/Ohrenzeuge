using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Ohrenzeuge.Web.Favorites;
using Ohrenzeuge.Web.Overrides;

namespace Ohrenzeuge.Tests;

/// <summary>
/// Edition „fav“: Karte 1 mit allen Links, Karte 2 ohne. Im Testserver haben alle Clients dieselbe IP; die Grenze für
/// neue Listen gilt deshalb nur in <see cref="FavoriteCreateLimitFactory"/>.
/// </summary>
public class FavoriteFactory : OhrenzeugeFactory
{
    protected override string CustomEditionsPath => Path.Combine(DataPath, "editions-custom");

    protected virtual bool LimitNewLists => false;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        if (!LimitNewLists)
            builder.ConfigureTestServices(services => services.AddKeyedSingleton<IPinAttemptLimiter>(
                FavoriteEndpoints.CreateLimiterKey, (_, _) => new PinAttemptLimiter(TimeProvider.System, 1_000, TimeSpan.FromDays(1))));
    }

    public FavoriteFactory()
    {
        Directory.CreateDirectory(CustomEditionsPath);
        File.WriteAllText(Path.Combine(CustomEditionsPath, "fav.json"), """
            { "slug": "fav", "code": "FA", "name": "Favoriten-Test", "color": "#FF0066", "yearFrom": "work",
              "cards": [
                { "card": 1, "title": "Eins", "artist": "Band", "year": 1990, "work": "Werk", "type": "Film", "workYear": 1989,
                  "appleId": "111", "youtube": "https://youtu.be/dQw4w9WgXcQ",
                  "spotify": "https://open.spotify.com/intl-de/track/4uLU6hMCjMI75M1A2tKUQC?si=x" },
                { "card": 2, "title": "Zwei", "artist": "Band", "year": 1991, "workYear": 1991 }
              ] }
            """);
    }
}

public class FavoriteApiTests(FavoriteFactory factory) : IClassFixture<FavoriteFactory>
{
    private static object Login(string name, string pin, bool create = false) => new { name, pin, create };

    private async Task<HttpClient> SignedIn(string name, string pin = "1234")
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/favorites/login", Login(name, pin, create: true));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    private static async Task<JsonElement[]> Items(HttpClient client)
    {
        var json = await client.GetFromJsonAsync<JsonElement>("/api/favorites");
        return [.. json.GetProperty("items").EnumerateArray()];
    }

    [Fact]
    public async Task Login_UnknownName_WithoutCreate_Is404Unknown()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/favorites/login", Login("Niemand", "1234"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(json.GetProperty("unknown").GetBoolean());
    }

    [Theory]
    [InlineData("", "1234")]
    [InlineData("Ein Name, der viel zu lang ist", "1234")]
    [InlineData("Jan", "123")]
    [InlineData("Jan", "")]
    public async Task Login_InvalidInput_Is400(string name, string pin)
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/favorites/login", Login(name, pin, create: true));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task WithoutCookie_Is401()
    {
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/favorites")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsync("/api/favorites/fav/1", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync("/api/favorites/fav/1")).StatusCode);
    }

    [Fact]
    public async Task Heart_SetTwice_ListNewestFirst_LinksOnlyWhereKnown()
    {
        var client = await SignedIn("Anna");

        Assert.Equal(HttpStatusCode.OK, (await client.PutAsync("/api/favorites/fav/1", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsync("/api/favorites/FAV/1", null)).StatusCode);
        var second = await client.PutAsync("/api/favorites/fav/2", null);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var items = await Items(client);
        Assert.Equal([2, 1], items.Select(i => i.GetProperty("card").GetInt32()));
        var one = items[1];
        Assert.Equal(("Eins", 1989, "FA", "#FF0066", "Werk", true), (one.GetProperty("title").GetString(),
            one.GetProperty("year").GetInt32(), one.GetProperty("code").GetString(), one.GetProperty("color").GetString(),
            one.GetProperty("work").GetString(), one.GetProperty("current").GetBoolean()));
        Assert.Equal("https://music.apple.com/de/song/111", one.GetProperty("appleMusicUrl").GetString());
        Assert.Equal("https://www.youtube.com/watch?v=dQw4w9WgXcQ", one.GetProperty("youTubeUrl").GetString());
        Assert.Equal("https://open.spotify.com/track/4uLU6hMCjMI75M1A2tKUQC", one.GetProperty("spotifyUrl").GetString());
        var two = items[0];
        Assert.Equal(JsonValueKind.Null, two.GetProperty("appleMusicUrl").ValueKind);
        Assert.Equal(JsonValueKind.Null, two.GetProperty("youTubeUrl").ValueKind);
        Assert.Equal(JsonValueKind.Null, two.GetProperty("spotifyUrl").ValueKind);
    }

    [Fact]
    public async Task Heart_UnknownCard_Is404()
    {
        var client = await SignedIn("Bert");

        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsync("/api/favorites/fav/99", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsync("/api/favorites/gibt-es-nicht/1", null)).StatusCode);
    }

    [Fact]
    public async Task Remove_IsIdempotent()
    {
        var client = await SignedIn("Carla");
        await client.PutAsync("/api/favorites/fav/2", null);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/favorites/fav/2")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/favorites/fav/2")).StatusCode);
        Assert.Empty(await Items(client));
    }

    [Fact]
    public async Task SecondDevice_SeesSameList_OnlyWithRightPin()
    {
        var phone = await SignedIn("Dora", "geheim");
        await phone.PutAsync("/api/favorites/fav/1", null);

        var pc = factory.CreateClient();
        var wrong = await pc.PostAsJsonAsync("/api/favorites/login", Login("dora", "falsch"));
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await pc.GetAsync("/api/favorites")).StatusCode);

        // Anlegen mit vorhandenem Namen ist eine normale Anmeldung (keine zweite Liste).
        var right = await pc.PostAsJsonAsync("/api/favorites/login", Login(" DORA ", "geheim", create: true));
        Assert.Equal(HttpStatusCode.OK, right.StatusCode);
        var json = await right.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(("Dora", 1), (json.GetProperty("name").GetString(), json.GetProperty("count").GetInt32()));
        Assert.Equal(1, Assert.Single(await Items(pc)).GetProperty("card").GetInt32());
    }

    [Fact]
    public async Task Logout_OnlyThisDevice()
    {
        var phone = await SignedIn("Emil");
        var pc = factory.CreateClient();
        await pc.PostAsJsonAsync("/api/favorites/login", Login("Emil", "1234"));

        Assert.Equal(HttpStatusCode.NoContent, (await phone.PostAsync("/api/favorites/logout", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await phone.GetAsync("/api/favorites")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await pc.GetAsync("/api/favorites")).StatusCode);
    }

    [Fact]
    public async Task DeleteList_NeedsPin_ThenAllDevicesAreOut()
    {
        var phone = await SignedIn("Frida");
        var pc = factory.CreateClient();
        await pc.PostAsJsonAsync("/api/favorites/login", Login("Frida", "1234"));

        var wrong = await phone.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/favorites")
            { Content = JsonContent.Create(new { pin = "9999" }) });
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);

        var right = await phone.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/favorites")
            { Content = JsonContent.Create(new { pin = "1234" }) });
        Assert.Equal(HttpStatusCode.NoContent, right.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await pc.GetAsync("/api/favorites")).StatusCode);
        var again = await factory.CreateClient().PostAsJsonAsync("/api/favorites/login", Login("Frida", "1234"));
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
    }

    [Fact]
    public async Task ForgedCookie_Is401()
    {
        var client = factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/favorites");
        request.Headers.Add("Cookie", $"{FavoriteAccess.CookieName}=gefaelscht");

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(request)).StatusCode);
    }
}

/// <summary>Eigene Fixture: Im Testserver haben alle Clients dieselbe IP, die Sperre träfe sonst andere Tests.</summary>
public class FavoriteRateLimitTests(FavoriteFactory factory) : IClassFixture<FavoriteFactory>
{
    [Fact]
    public async Task FiveWrongPins_BlockEvenTheRightOne()
    {
        var owner = factory.CreateClient();
        await owner.PostAsJsonAsync("/api/favorites/login", new { name = "Gesa", pin = "1234", create = true });

        var guesser = factory.CreateClient();
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await guesser.PostAsJsonAsync("/api/favorites/login", new { name = "Gesa", pin = $"000{i}" })).StatusCode);

        var blocked = await guesser.PostAsJsonAsync("/api/favorites/login", new { name = "Gesa", pin = "1234" });
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.True(blocked.Headers.Contains("Retry-After"));
    }
}

public class FavoriteCreateLimitFactory : FavoriteFactory
{
    protected override bool LimitNewLists => true;
}

public class FavoriteCreateLimitTests(FavoriteCreateLimitFactory factory) : IClassFixture<FavoriteCreateLimitFactory>
{
    [Fact]
    public async Task SixthNewList_FromSameAddress_Is429()
    {
        var client = factory.CreateClient();
        for (var i = 0; i < FavoriteEndpoints.MaxCreatedPerDay; i++)
            Assert.Equal(HttpStatusCode.OK,
                (await client.PostAsJsonAsync("/api/favorites/login", new { name = $"Liste {i}", pin = "1234", create = true })).StatusCode);

        var sixth = await client.PostAsJsonAsync("/api/favorites/login", new { name = "Liste 6", pin = "1234", create = true });
        Assert.Equal(HttpStatusCode.TooManyRequests, sixth.StatusCode);

        // Anmelden bei einer vorhandenen Liste geht weiter.
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync("/api/favorites/login", new { name = "Liste 0", pin = "1234" })).StatusCode);
    }
}
