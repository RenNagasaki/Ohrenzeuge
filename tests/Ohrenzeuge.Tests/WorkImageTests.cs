using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Configuration;
using Ohrenzeuge.Web.Editions;
using Ohrenzeuge.Web.WorkImages;

namespace Ohrenzeuge.Tests;

public class WorkRefTests
{
    [Theory]
    [InlineData("Die Verurteilten", "Film", 1994, "film-die-verurteilten-1994")]
    [InlineData("Dawson's Creek", "Serie", 1998, "serie-dawson-s-creek-1998")]
    [InlineData("Wickie und die starken Männer", "Serie", 1974, "serie-wickie-und-die-starken-manner-1974")]
    [InlineData("Die große Liebe", null, null, "die-grosse-liebe")]
    [InlineData("Batman (TV)", "Serie", 1966, "serie-batman-tv-1966")]
    public void KeyFor_IsFileAndUrlSafe(string work, string? type, int? year, string expected) =>
        Assert.Equal(expected, WorkRef.KeyFor(work, type, year));

    [Fact]
    public void Collect_GroupsCardsByWork_AndTakesManualUrl()
    {
        Card C(int n, string? work, string? image = null) => new(n, "T", "A", 2000, work, "Film", 1994, false, null, image);
        var edition = new Edition("e", "ED", "E", null, "#000000",
            [C(1, "Die Verurteilten"), C(2, "Die Verurteilten", "https://example.org/p.jpg"), C(3, null), C(4, "Grease")]);

        var works = WorkRef.Collect([edition]);

        Assert.Equal(2, works.Count);
        var shawshank = works.Single(w => w.Work == "Die Verurteilten");
        Assert.Equal("https://example.org/p.jpg", shawshank.ManualUrl);
        Assert.Null(works.Single(w => w.Work == "Grease").ManualUrl);
    }

    [Theory]
    [InlineData("Titanic", "Film", 1997, "Film „Titanic“ (1997)")]
    [InlineData("Die große Liebe", null, null, "„Die große Liebe“")]
    public void Describe_IsReadableForTheLog(string work, string? type, int? year, string expected) =>
        Assert.Equal(expected, WorkImageSyncService.Describe(new WorkRef("k", work, type, year)));
}

public sealed class FileWorkImageStoreTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("ohrenzeuge-images-").FullName;

    private FileWorkImageStore NewStore() => new(_root, NullLogger<FileWorkImageStore>.Instance);

    [Fact]
    public async Task Save_MakesImageAvailable_WithVersionedRelativeUrl()
    {
        var store = NewStore();
        Assert.False(store.Has("film-x-2000"));
        Assert.Null(store.GetUrl("film-x-2000"));

        await store.SaveAsync("film-x-2000", [1, 2, 3], "image/jpeg", "https://example.org/x.jpg");

        Assert.True(store.Has("film-x-2000"));
        Assert.Matches(@"^work-images/film-x-2000\.jpg\?v=\d+$", store.GetUrl("film-x-2000"));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(Path.Combine(store.FilesDirectory, "film-x-2000.jpg")));
    }

    [Fact]
    public async Task SourcesAndFiles_SurviveRestart()
    {
        await NewStore().SaveAsync("film-x-2000", [1], "image/png", "https://example.org/x.png");

        var store = NewStore();

        Assert.True(store.Has("film-x-2000"));
        Assert.Equal("https://example.org/x.png", store.GetSource("film-x-2000"));
    }

    [Fact]
    public void ManuallyPlacedFile_CountsAsPresent_WithUnknownSource()
    {
        Directory.CreateDirectory(Path.Combine(_root, "files"));
        File.WriteAllBytes(Path.Combine(_root, "files", "serie-y-1990.webp"), [9]);
        File.WriteAllText(Path.Combine(_root, "files", "notiz.txt"), "kein Bild");

        var store = NewStore();

        Assert.True(store.Has("serie-y-1990"));
        Assert.Null(store.GetSource("serie-y-1990"));
        Assert.False(store.Has("notiz"));
    }

    [Fact]
    public async Task SaveWithOtherFormat_ReplacesOldFile()
    {
        var store = NewStore();
        await store.SaveAsync("film-x-2000", [1], "image/png", "https://a");
        await store.SaveAsync("film-x-2000", [2], "image/jpeg", "https://b");

        Assert.Equal(["film-x-2000.jpg"], Directory.GetFiles(store.FilesDirectory).Select(Path.GetFileName));
        Assert.Equal("https://b", store.GetSource("film-x-2000"));
    }

    [Theory]
    [InlineData("text/html", "film-x-2000")]
    [InlineData("image/svg+xml", "film-x-2000")]
    [InlineData("image/png", "../boese")]
    public async Task Save_RejectsUnsupportedTypesAndBadKeys(string type, string key) =>
        await Assert.ThrowsAsync<ArgumentException>(() => NewStore().SaveAsync(key, [1], type, "https://x"));

    [Fact]
    public void CorruptSourcesFile_IsTolerated()
    {
        File.WriteAllText(Path.Combine(_root, "sources.json"), "{ kaputt");

        var store = NewStore();

        Assert.Null(store.GetSource("film-x-2000"));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}

public class WikipediaMatchingTests
{
    private static WorkRef W(string work, string? type, int? year) => new(WorkRef.KeyFor(work, type, year), work, type, year);

    [Theory]
    [InlineData("Film", 1994, "1994 film by Frank Darabont", true)]
    [InlineData("Film", 2002, "Film by Rob Marshall", true)]                     // ohne Jahr: nur Typ zählt
    [InlineData("Film", 1971, "2005 film by Tim Burton", false)]                 // Remake
    [InlineData("Film", 1994, "American television sitcom (1994–2004)", false)]
    [InlineData("Serie", 1994, "American television sitcom (1994–2004)", true)]
    [InlineData("Serie", 1990, "American drama television series (1990–91, 2017)", true)]
    [InlineData("Serie", 1966, "Film directed by Leslie H. Martinson", false)]   // „Batman (TV)“ ist nicht der Film
    [InlineData("Serie", 1974, "Animated television series", true)]
    [InlineData("Anime", 1998, "Japanese anime television series", true)]
    [InlineData("Spiel", 1998, "1998 video game", true)]
    [InlineData("Spiel", 1998, "1998 film", false)]
    [InlineData("Film", 1994, "American actor (born 1958)", false)]
    [InlineData("Film", 1994, null, false)]
    public void Matches_ChecksTypeAndYear(string type, int year, string? description, bool expected) =>
        Assert.Equal(expected, WikipediaWorkImageFinder.Matches(W("X", type, year), description));

    [Theory]
    [InlineData("Batman (TV)", "Batman")]
    [InlineData("Charlie und die Schokoladenfabrik (1971)", "Charlie und die Schokoladenfabrik")]
    [InlineData("Grease", "Grease")]
    [InlineData("(Nur Klammer)", "(Nur Klammer)")]
    public void SearchTitle_DropsTrailingParenthesis(string work, string expected) =>
        Assert.Equal(expected, WikipediaWorkImageFinder.SearchTitle(work));

    [Fact]
    public void PickSearchResults_PrefersExactTitles()
    {
        Assert.Equal(["Grease (Film)", "Grease"],
            WikipediaWorkImageFinder.PickSearchResults(["John Travolta", "Grease (Film)", "Grease", "Grease 2"], "Grease"));
        Assert.Equal(["Friends/Episodenliste", "David Schwimmer"],
            WikipediaWorkImageFinder.PickSearchResults(["Friends/Episodenliste", "David Schwimmer", "Courteney Cox"], "Friends"));
    }

    [Fact]
    public void GuessGermanTitles_AddsTypicalDisambiguations()
    {
        Assert.Equal(["Friends", "Friends (Fernsehserie)", "Friends (1994)"],
            WikipediaWorkImageFinder.GuessGermanTitles(W("Friends", "Serie", 1994)));
        Assert.Equal(["Weihnachtslied"], WikipediaWorkImageFinder.GuessGermanTitles(W("Weihnachtslied", null, null)));
    }

    [Theory]
    [InlineData("{{Infobox television\n| image              = Twin Peaks title.svg\n| genre = x", "Twin Peaks title.svg")]
    [InlineData("{{Infobox film\n|image=[[File:Poster.jpg]]\n", "Poster.jpg")]
    [InlineData("{{Infobox film\n| image = \n| caption = x", null)]
    [InlineData("Kein Infobox-Bild", null)]
    public void ParseInfoboxImage_ReadsFileName(string wikitext, string? expected) =>
        Assert.Equal(expected, WikipediaWorkImageFinder.ParseInfoboxImage(wikitext));
}

public class WikipediaFinderTests
{
    [Fact]
    public async Task FindsPosterViaGermanArticleAndLangLink()
    {
        var wiki = new FakeWikipedia();
        wiki.DeSearch["Die Verurteilten"] = ["Die Verurteilten"];
        wiki.DeLangLinks["Die Verurteilten"] = "The Shawshank Redemption";
        wiki.EnPages["The Shawshank Redemption"] = ("1994 film by Frank Darabont", "https://upload.test/shawshank.jpg");

        var hits = await Find(wiki, ("Die Verurteilten", "Film", 1994));

        var hit = Assert.Single(hits).Value;
        Assert.Equal("https://upload.test/shawshank.jpg", hit.ImageUrl);
        Assert.Equal("https://en.wikipedia.org/wiki/The_Shawshank_Redemption", hit.PageUrl);
    }

    [Fact]
    public async Task UsesInfoboxImage_WhenArticleHasNoPageImage()
    {
        var wiki = new FakeWikipedia();
        wiki.DeSearch["Twin Peaks"] = ["Twin Peaks"];
        wiki.DeLangLinks["Twin Peaks"] = "Twin Peaks";
        wiki.EnPages["Twin Peaks"] = ("American drama television series (1990–91, 2017)", null);
        wiki.Wikitext["Twin Peaks"] = "{{Infobox television\n| image = Twin Peaks title.svg\n";
        wiki.FileUrls["File:Twin Peaks title.svg"] = "https://upload.test/tp.png";

        var hits = await Find(wiki, ("Twin Peaks", "Serie", 1990));

        Assert.Equal("https://upload.test/tp.png", Assert.Single(hits).Value.ImageUrl);
    }

    [Fact]
    public async Task FindsArticleByGuessedTitle_WhenSearchMissesIt()
    {
        var wiki = new FakeWikipedia();
        wiki.DeSearch["Friends"] = ["Friends/Episodenliste", "David Schwimmer"];
        wiki.DeLangLinks["Friends/Episodenliste"] = "List of Friends episodes";
        wiki.DeLangLinks["Friends (Fernsehserie)"] = "Friends";
        wiki.EnPages["List of Friends episodes"] = ("Wikimedia list article", null);
        wiki.EnPages["Friends"] = ("American television sitcom (1994–2004)", "https://upload.test/friends.png");

        var hits = await Find(wiki, ("Friends", "Serie", 1994));

        Assert.Equal("https://upload.test/friends.png", Assert.Single(hits).Value.ImageUrl);
    }

    [Fact]
    public async Task RejectsWrongType_ThenFallsBackToEnglishSearch()
    {
        var wiki = new FakeWikipedia();
        wiki.DeSearch["Batman"] = ["Batman hält die Welt in Atem"];
        wiki.DeLangLinks["Batman hält die Welt in Atem"] = "Batman (1966 film)";
        wiki.EnPages["Batman (1966 film)"] = ("Film directed by Leslie H. Martinson", "https://upload.test/film.jpg");
        wiki.EnSearch["Batman"] = ["Batman (TV series)"];
        wiki.EnPages["Batman (TV series)"] = ("American television series (1966–1968)", "https://upload.test/series.png");

        var hits = await Find(wiki, ("Batman (TV)", "Serie", 1966));

        Assert.Equal("https://upload.test/series.png", Assert.Single(hits).Value.ImageUrl);
    }

    [Fact]
    public async Task NoMatchingArticle_NoHit()
    {
        var wiki = new FakeWikipedia();
        wiki.DeSearch["Unbekannt"] = ["Irgendwer"];
        wiki.DeLangLinks["Irgendwer"] = "Somebody";
        wiki.EnPages["Somebody"] = ("German actor (born 1950)", "https://upload.test/person.jpg");

        Assert.Empty(await Find(wiki, ("Unbekannt", "Film", 1994)));
    }

    [Fact]
    public async Task SeveralWorks_ShareBatchedRequests()
    {
        var wiki = new FakeWikipedia();
        foreach (var (de, en) in new[] { ("Grease", "Grease (film)"), ("Matrix", "The Matrix") })
        {
            wiki.DeSearch[de] = [de];
            wiki.DeLangLinks[de] = en;
            wiki.EnPages[en] = ("1978 film", $"https://upload.test/{de}.jpg");
        }
        wiki.EnPages["The Matrix"] = ("1999 film by the Wachowskis", "https://upload.test/Matrix.jpg");

        var hits = await Find(wiki, ("Grease", "Film", 1978), ("Matrix", "Film", 1999));

        Assert.Equal(2, hits.Count);
        // 2 Suchen + 1 Sprachlinks + 1 Seiteninfo
        Assert.Equal(4, wiki.Requests.Count);
    }

    private static async Task<IReadOnlyDictionary<string, WorkImageHit>> Find(FakeWikipedia wiki, params (string Work, string Type, int Year)[] works)
    {
        var finder = new WikipediaWorkImageFinder(new FakeHttpClientFactory(wiki), NullLogger<WikipediaWorkImageFinder>.Instance);
        return await finder.FindAsync(works.Select(w => new WorkRef(WorkRef.KeyFor(w.Work, w.Type, w.Year), w.Work, w.Type, w.Year)).ToArray(), default);
    }
}

public class RequestPacingTests
{
    [Fact]
    public void Reserve_SpacesRequestsPerHost()
    {
        var pacer = new RequestPacer(new FixedTimeProvider());

        Assert.Equal(TimeSpan.Zero, pacer.Reserve("de.wikipedia.org"));
        Assert.Equal(RequestPacer.ApiInterval, pacer.Reserve("de.wikipedia.org"));
        Assert.Equal(RequestPacer.ApiInterval * 2, pacer.Reserve("de.wikipedia.org"));
        Assert.Equal(TimeSpan.Zero, pacer.Reserve("upload.wikimedia.org"));
        Assert.Equal(RequestPacer.DefaultInterval, pacer.Reserve("upload.wikimedia.org"));
    }

    [Fact]
    public void BackOff_PushesNextSlot()
    {
        var pacer = new RequestPacer(new FixedTimeProvider());
        pacer.BackOff("en.wikipedia.org", TimeSpan.FromSeconds(40));

        Assert.Equal(TimeSpan.FromSeconds(40), pacer.Reserve("en.wikipedia.org"));
    }

    [Fact]
    public async Task Handler_RetriesAfter429_WithRetryAfter()
    {
        var pacer = new RecordingPacer();
        var calls = 0;
        var handler = new PoliteHttpHandler(pacer)
        {
            InnerHandler = new LambdaHandler(_ =>
            {
                if (++calls < 3)
                {
                    var busy = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                    busy.Headers.RetryAfter = new(TimeSpan.FromSeconds(44));
                    return busy;
                }
                return new HttpResponseMessage(HttpStatusCode.OK);
            }),
        };

        var response = await new HttpClient(handler).GetAsync("https://de.wikipedia.org/w/api.php");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, pacer.Turns);
        Assert.Equal([TimeSpan.FromSeconds(45), TimeSpan.FromSeconds(45)], pacer.BackOffs);
    }

    [Fact]
    public async Task Handler_GivesUpAfterMaxRetries()
    {
        var handler = new PoliteHttpHandler(new RecordingPacer())
        {
            InnerHandler = new LambdaHandler(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests)),
        };

        var response = await new HttpClient(handler).GetAsync("https://de.wikipedia.org/w/api.php");

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
    }

    private sealed class RecordingPacer : IRequestPacer
    {
        public int Turns { get; private set; }
        public List<TimeSpan> BackOffs { get; } = [];

        public Task WaitTurnAsync(string host, CancellationToken ct)
        {
            Turns++;
            return Task.CompletedTask;
        }

        public void BackOff(string host, TimeSpan delay) => BackOffs.Add(delay);
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 10, 14, 12, 0, 0, TimeSpan.Zero);
    }
}

public sealed class WorkImageSyncTests : IDisposable
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47];
    private readonly string _root = Directory.CreateTempSubdirectory("ohrenzeuge-sync-").FullName;
    private readonly FakeFinder _finder = new();
    private readonly Dictionary<string, (string Type, byte[] Data)> _web = [];
    private readonly List<string> _downloads = [];

    [Fact]
    public async Task MissingImages_AreSearchedAndSaved()
    {
        _finder.Hits["film-grease-1978"] = new("https://upload.test/grease.png", "https://en.wikipedia.org/wiki/Grease_(film)");
        _web["https://upload.test/grease.png"] = ("image/png", Png);

        var (result, store) = await Sync(Card(1, "Grease", 1978), Card(2, "Matrix", 1999));

        Assert.Equal(new WorkImageSyncResult(2, 0, 1, 1), result);
        Assert.Equal(["film-grease-1978", "film-matrix-1999"], _finder.Searched.Order());
        Assert.True(store.Has("film-grease-1978"));
        Assert.Equal("https://upload.test/grease.png", store.GetSource("film-grease-1978"));
    }

    [Fact]
    public async Task PresentImages_AreNeverSearchedAgain()
    {
        await NewStore().SaveAsync("film-grease-1978", Png, "image/png", "https://alt");

        var (result, _) = await Sync(Card(1, "Grease", 1978));

        Assert.Empty(_finder.Searched);
        Assert.Empty(_downloads);
        Assert.Equal(new WorkImageSyncResult(1, 1, 0, 0), result);
    }

    [Fact]
    public async Task ManualUrl_WinsOverSearch_AndIsLoadedOnlyOnce()
    {
        _web["https://example.org/poster.png"] = ("image/png", Png);
        var card = Card(1, "Grease", 1978, "https://example.org/poster.png");

        await Sync(card);
        await Sync(card);

        Assert.Empty(_finder.Searched);
        Assert.Equal(["https://example.org/poster.png"], _downloads);
        Assert.Equal("https://example.org/poster.png", NewStore().GetSource("film-grease-1978"));
    }

    [Fact]
    public async Task ChangedManualUrl_ReplacesImageFromSearch()
    {
        await NewStore().SaveAsync("film-grease-1978", Png, "image/png", "https://upload.test/alt.png");
        _web["https://example.org/neu.jpg"] = ("image/jpeg", [1, 2]);

        await Sync(Card(1, "Grease", 1978, "https://example.org/neu.jpg"));

        var store = NewStore();
        Assert.Equal("https://example.org/neu.jpg", store.GetSource("film-grease-1978"));
        Assert.Contains("film-grease-1978.jpg", store.GetUrl("film-grease-1978"));
    }

    [Fact]
    public async Task BrokenManualUrl_FallsBackToSearch()
    {
        _finder.Hits["film-grease-1978"] = new("https://upload.test/grease.png", "p");
        _web["https://upload.test/grease.png"] = ("image/png", Png);

        var (result, store) = await Sync(Card(1, "Grease", 1978, "https://example.org/404.jpg"));

        Assert.Equal(["film-grease-1978"], _finder.Searched);
        Assert.Equal("https://upload.test/grease.png", store.GetSource("film-grease-1978"));
        Assert.Equal(0, result.Missing);
    }

    [Fact]
    public async Task NonImageResponse_IsNotSaved()
    {
        _finder.Hits["film-grease-1978"] = new("https://upload.test/page.html", "p");
        _web["https://upload.test/page.html"] = ("text/html", Encoding.UTF8.GetBytes("<html>"));

        var (result, store) = await Sync(Card(1, "Grease", 1978));

        Assert.False(store.Has("film-grease-1978"));
        Assert.Equal(1, result.Missing);
    }

    [Fact]
    public async Task CardsWithoutWork_AreIgnored()
    {
        var (result, _) = await Sync(new Card(1, "T", "A", 2000, null, null, null, false, null));

        Assert.Equal(0, result.Works);
        Assert.Empty(_finder.Searched);
    }

    private static Card Card(int n, string work, int year, string? image = null) =>
        new(n, "T", "A", year, work, "Film", year, false, null, image);

    private FileWorkImageStore NewStore() => new(_root, NullLogger<FileWorkImageStore>.Instance);

    private async Task<(WorkImageSyncResult, FileWorkImageStore)> Sync(params Card[] cards)
    {
        var store = NewStore();
        var catalog = new FixedCatalog(new Edition("e", "ED", "E", null, "#000000", cards));
        var http = new FakeHttpClientFactory(new LambdaHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            _downloads.Add(url);
            if (!_web.TryGetValue(url, out var file)) return new HttpResponseMessage(HttpStatusCode.NotFound);
            var content = new ByteArrayContent(file.Data);
            content.Headers.ContentType = new(file.Type);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        }));
        var service = new WorkImageSyncService(catalog, store, _finder, http, Options.Create(new AppOptions()),
            NullLogger<WorkImageSyncService>.Instance);
        return (await service.SyncAsync(default), store);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private sealed class FakeFinder : IWorkImageFinder
    {
        public Dictionary<string, WorkImageHit> Hits { get; } = [];
        public List<string> Searched { get; } = [];

        public Task<IReadOnlyDictionary<string, WorkImageHit>> FindAsync(IReadOnlyList<WorkRef> works, CancellationToken ct)
        {
            Searched.AddRange(works.Select(w => w.Key));
            return Task.FromResult<IReadOnlyDictionary<string, WorkImageHit>>(
                works.Where(w => Hits.ContainsKey(w.Key)).ToDictionary(w => w.Key, w => Hits[w.Key]));
        }
    }

    private sealed class FixedCatalog(params Edition[] editions) : IEditionCatalog
    {
        public IReadOnlyList<Edition> Editions { get; } = editions;
        public Edition? Find(string slug) => Editions.FirstOrDefault(e => e.Slug == slug);
    }
}

/* ---------- Testhelfer ---------- */

internal sealed class LambdaHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
        Task.FromResult(respond(request));
}

internal sealed class FakeHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
}

/// <summary>Nachbau der Wikipedia-API-Antworten (formatversion=2), soweit der Finder sie nutzt.</summary>
internal sealed class FakeWikipedia : HttpMessageHandler
{
    public Dictionary<string, string[]> DeSearch { get; } = [];                       // Suchbegriff beginnt mit … → Titel
    public Dictionary<string, string[]> EnSearch { get; } = [];
    public Dictionary<string, string> DeLangLinks { get; } = [];                      // deutscher Titel → englischer
    public Dictionary<string, (string? Description, string? Thumb)> EnPages { get; } = [];
    public Dictionary<string, string> Wikitext { get; } = [];
    public Dictionary<string, string> FileUrls { get; } = [];
    public List<string> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var uri = request.RequestUri!;
        Requests.Add(uri.ToString());
        var q = uri.Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2))
            .ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
        var de = uri.Host.StartsWith("de.", StringComparison.Ordinal);
        var titles = q.TryGetValue("titles", out var t) ? t.Split('|') : [];

        JsonNode query;
        if (q.GetValueOrDefault("list") == "search")
        {
            var index = de ? DeSearch : EnSearch;
            var hit = index.FirstOrDefault(kv => q["srsearch"].StartsWith(kv.Key, StringComparison.Ordinal)).Value ?? [];
            query = new JsonObject { ["search"] = new JsonArray(hit.Select(h => (JsonNode)new JsonObject { ["title"] = h }).ToArray()) };
        }
        else
        {
            var pages = titles.Select(title => Page(title, q.GetValueOrDefault("prop") ?? "", de)).ToArray();
            query = new JsonObject { ["pages"] = new JsonArray(pages) };
        }

        var json = new JsonObject { ["query"] = query }.ToJsonString();
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
    }

    private JsonNode Page(string title, string prop, bool de)
    {
        var page = new JsonObject { ["title"] = title };
        if (de)
        {
            if (DeLangLinks.TryGetValue(title, out var en))
                page["langlinks"] = new JsonArray(new JsonObject { ["lang"] = "en", ["title"] = en });
            else
                page["missing"] = true;
        }
        else if (prop.Contains("pageimages") && EnPages.TryGetValue(title, out var info))
        {
            if (info.Description is not null) page["description"] = info.Description;
            if (info.Thumb is not null) page["thumbnail"] = new JsonObject { ["source"] = info.Thumb };
        }
        else if (prop == "revisions" && Wikitext.TryGetValue(title, out var text))
        {
            page["revisions"] = new JsonArray(new JsonObject { ["slots"] = new JsonObject { ["main"] = new JsonObject { ["content"] = text } } });
        }
        else if (prop == "imageinfo" && FileUrls.TryGetValue(title, out var url))
        {
            page["imageinfo"] = new JsonArray(new JsonObject { ["thumburl"] = url, ["url"] = url });
        }
        else
        {
            page["missing"] = true;
        }
        return page;
    }
}
