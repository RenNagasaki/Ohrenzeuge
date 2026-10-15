using Ohrenzeuge.Web.Editions;

namespace Ohrenzeuge.Tests;

public class EditionLoaderTests
{
    private static string EditionJson(
        string slug = "demo", string code = "DE", string color = "#E8B04A", string cards = """[{ "card": 1, "title": "T", "artist": "A", "year": 2000 }]""",
        string extra = "") =>
        $$"""{ "slug": "{{slug}}", "code": "{{code}}", "name": "Demo", "color": "{{color}}", {{extra}} "cards": {{cards}} }""";

    private const string WorkCards = """[{ "card": 1, "title": "T", "artist": "A", "year": 1939, "work": "W", "workYear": 1994 }]""";

    [Theory]
    [InlineData("", 1939)]
    [InlineData("\"yearFrom\": \"song\",", 1939)]
    [InlineData("\"yearFrom\": \"work\",", 1994)]
    public void YearFrom_ChoosesPlayYear(string extra, int playYear)
    {
        var (edition, errors) = EditionLoader.Parse(EditionJson(cards: WorkCards, extra: extra));

        Assert.Empty(errors);
        var card = edition!.FindCard(1)!;
        Assert.Equal((1939, 1994, playYear), (card.Year, card.WorkYear, card.PlayYear));
    }

    [Fact]
    public void YearFromWork_NeedsWorkYearOnEveryCard()
    {
        var (edition, errors) = EditionLoader.Parse(EditionJson(extra: "\"yearFrom\": \"work\","));

        Assert.Null(edition);
        Assert.Contains(errors, e => e.Contains("Karte 1") && e.Contains("workYear"));
    }

    [Fact]
    public void InvalidYearFrom_IsReported()
    {
        var (edition, errors) = EditionLoader.Parse(EditionJson(extra: "\"yearFrom\": \"film\","));

        Assert.Null(edition);
        Assert.Contains(errors, e => e.Contains("yearFrom") && e.Contains("film"));
    }

    [Fact]
    public void KinoSerie_LoadsWithoutErrors()
    {
        var (edition, errors) = EditionLoader.Parse(File.ReadAllText(TestPaths.KinoSerieFile));

        Assert.Empty(errors);
        Assert.NotNull(edition);
        Assert.Equal("kino-serie", edition.Slug);
        Assert.Equal("KS", edition.Code);
        Assert.Equal("#E8B04A", edition.Color);
        Assert.Equal(1028, edition.Cards.Count);

        var card2 = edition.FindCard(2);
        Assert.NotNull(card2);
        Assert.Equal("If I Didn't Care", card2.Title);
        Assert.Equal(1939, card2.Year);       // Songjahr
        Assert.Equal(1994, card2.WorkYear);
        Assert.Equal(1994, card2.PlayYear);   // "yearFrom": "work": gespielt wird mit dem Film
        Assert.Equal("Die Verurteilten", card2.Work);
    }

    [Fact]
    public void EditionWithoutWork_Loads()
    {
        var result = EditionLoader.LoadDirectory(TestPaths.TestEditions);

        Assert.Empty(result.Errors);
        var edition = Assert.Single(result.Editions);
        Assert.Equal(3, edition.Cards.Count);
        Assert.All(edition.Cards, c => Assert.Null(c.Work));
        Assert.All(edition.Cards, c => Assert.Null(c.Type));
        Assert.All(edition.Cards, c => Assert.Null(c.WorkYear));
        Assert.True(edition.FindCard(2)!.Cast);
        Assert.Equal("1440833098", edition.FindCard(42)!.AppleId);
        Assert.Null(edition.FindCard(3));
    }

    [Fact]
    public void DuplicateCardNumbers_SkipEdition()
    {
        var json = EditionJson(cards: """
            [{ "card": 1, "title": "A", "artist": "X", "year": 2000 },
             { "card": 1, "title": "B", "artist": "Y", "year": 2001 }]
            """);

        var (edition, errors) = EditionLoader.Parse(json);

        Assert.Null(edition);
        Assert.Contains(errors, e => e.Contains("Kartennummer 1 ist doppelt"));
    }

    [Theory]
    [InlineData("""{ "title": "T", "artist": "A", "year": 2000 }""", "card")]
    [InlineData("""{ "card": 1, "artist": "A", "year": 2000 }""", "title")]
    [InlineData("""{ "card": 1, "title": "T", "year": 2000 }""", "artist")]
    [InlineData("""{ "card": 1, "title": "T", "artist": "  " , "year": 2000 }""", "artist")]
    [InlineData("""{ "card": 1, "title": "T", "artist": "A" }""", "year")]
    public void MissingCardField_IsReported(string card, string field)
    {
        var (edition, errors) = EditionLoader.Parse(EditionJson(cards: $"[{card}]"));

        Assert.Null(edition);
        Assert.Contains(errors, e => e.Contains("Pflichtfeld fehlt") && e.Contains(field));
    }

    [Fact]
    public void WorkImage_IsOptionalAndLoaded()
    {
        var (edition, errors) = EditionLoader.Parse(EditionJson(cards: """
            [{ "card": 1, "title": "T", "artist": "A", "year": 2000, "work": "W", "workImage": " https://example.org/poster.jpg " },
             { "card": 2, "title": "T", "artist": "A", "year": 2000 }]
            """));

        Assert.Empty(errors);
        Assert.Equal("https://example.org/poster.jpg", edition!.FindCard(1)!.WorkImage);
        Assert.Null(edition.FindCard(2)!.WorkImage);
    }

    [Theory]
    [InlineData("http://example.org/poster.jpg")]
    [InlineData("poster.jpg")]
    [InlineData("/images/poster.jpg")]
    [InlineData("javascript:alert(1)")]
    public void InvalidWorkImage_IsReported(string url)
    {
        var (edition, errors) = EditionLoader.Parse(EditionJson(cards:
            $$"""[{ "card": 7, "title": "T", "artist": "A", "year": 2000, "workImage": "{{url}}" }]"""));

        Assert.Null(edition);
        Assert.Contains(errors, e => e.StartsWith("Karte 7: workImage"));
    }

    [Theory]
    [InlineData("gold")]
    [InlineData("#E8B04")]
    [InlineData("#GGGGGG")]
    [InlineData("")]
    public void InvalidColor_IsReported(string color)
    {
        var (edition, errors) = EditionLoader.Parse(EditionJson(color: color));

        Assert.Null(edition);
        Assert.Contains(errors, e => e.Contains("color"));
    }

    [Theory]
    [InlineData("Kino-Serie", "KS", "slug")]
    [InlineData("kino serie", "KS", "slug")]
    [InlineData("kino-serie", "K", "code")]
    [InlineData("kino-serie", "ks", "code")]
    [InlineData("kino-serie", "KSKS", "code")]
    public void InvalidSlugOrCode_IsReported(string slug, string code, string field)
    {
        var (edition, errors) = EditionLoader.Parse(EditionJson(slug: slug, code: code));

        Assert.Null(edition);
        Assert.Contains(errors, e => e.StartsWith(field));
    }

    [Fact]
    public void MissingEditionFields_AreReported()
    {
        var (edition, errors) = EditionLoader.Parse("""{ "cards": [] }""");

        Assert.Null(edition);
        Assert.Contains(errors, e => e.Contains("\"slug\""));
        Assert.Contains(errors, e => e.Contains("\"code\""));
        Assert.Contains(errors, e => e.Contains("\"name\""));
        Assert.Contains(errors, e => e.Contains("\"color\""));
        Assert.Contains(errors, e => e.Contains("keine Karten"));
    }

    [Fact]
    public void InvalidJson_IsReported()
    {
        var (edition, errors) = EditionLoader.Parse("{ nicht json");

        Assert.Null(edition);
        Assert.Contains(errors, e => e.Contains("ungültiges JSON"));
    }

    [Fact]
    public void DuplicateSlug_SkipsSecondEdition_OthersStillLoad()
    {
        var result = EditionLoader.LoadMany([
            ("a.json", EditionJson(slug: "demo", code: "DA")),
            ("b.json", EditionJson(slug: "demo", code: "DB")),
            ("c.json", EditionJson(slug: "other", code: "OT")),
        ]);

        Assert.Equal(["demo", "other"], result.Editions.Select(e => e.Slug));
        Assert.Equal("DA", result.Editions[0].Code);
        Assert.Contains(result.Errors, e => e.StartsWith("b.json:") && e.Contains("slug \"demo\"") && e.Contains("a.json"));
        Assert.Contains(result.Errors, e => e == "b.json: Edition wird übersprungen.");
    }

    [Fact]
    public void DuplicateCode_SkipsSecondEdition()
    {
        var result = EditionLoader.LoadMany([
            ("a.json", EditionJson(slug: "eins", code: "KS")),
            ("b.json", EditionJson(slug: "zwei", code: "KS")),
        ]);

        Assert.Equal("eins", Assert.Single(result.Editions).Slug);
        Assert.Contains(result.Errors, e => e.StartsWith("b.json:") && e.Contains("code \"KS\""));
    }

    [Fact]
    public void BrokenEdition_DoesNotBlockValidOne()
    {
        var result = EditionLoader.LoadMany([
            ("kaputt.json", "{"),
            ("gut.json", EditionJson()),
        ]);

        Assert.Equal("demo", Assert.Single(result.Editions).Slug);
        Assert.Contains(result.Errors, e => e.StartsWith("kaputt.json:"));
    }

    [Fact]
    public void MissingDirectory_IsReported()
    {
        var result = EditionLoader.LoadDirectory(Path.Combine(Path.GetTempPath(), "gibt-es-nicht-" + Guid.NewGuid()));

        Assert.Empty(result.Editions);
        Assert.Contains(result.Errors, e => e.Contains("nicht gefunden"));
    }

    [Fact]
    public void CardsAreSortedByNumber()
    {
        var (edition, _) = EditionLoader.Parse(EditionJson(cards: """
            [{ "card": 7, "title": "A", "artist": "X", "year": 2000 },
             { "card": 3, "title": "B", "artist": "Y", "year": 2001 }]
            """));

        Assert.Equal([3, 7], edition!.Cards.Select(c => c.Number));
    }
}
