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

    [Theory]
    [InlineData("Band - Song.mp3")]
    [InlineData("cd1/07.MP3")]
    public void Audio_ValidPath_IsKeptWithAppleIdAsFallback(string path)
    {
        var (edition, errors) = EditionLoader.Parse(EditionJson(
            cards: $$"""[{ "card": 1, "title": "T", "artist": "A", "year": 2000, "audio": "{{path}}", "appleId": "123" }]"""));

        Assert.Empty(errors);
        Assert.Equal((path, "123"), (edition!.FindCard(1)!.Audio, edition.FindCard(1)!.AppleId));
    }

    [Theory]
    [InlineData("../anderes/song.mp3")]
    [InlineData("cd1/../../song.mp3")]
    [InlineData("/etc/song.mp3")]
    [InlineData("C:/musik/song.mp3")]
    [InlineData("cd1\\\\song.mp3")]
    [InlineData("song.flac")]
    [InlineData("cd1//song.mp3")]
    public void Audio_InvalidPath_IsReported(string path)
    {
        var (edition, errors) = EditionLoader.Parse(EditionJson(
            cards: $$"""[{ "card": 3, "title": "T", "artist": "A", "year": 2000, "audio": "{{path}}" }]"""));

        Assert.Null(edition);
        Assert.Contains(errors, e => e.StartsWith("Karte 3: audio"));
    }

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/watch?list=PL1&v=dQw4w9WgXcQ&t=42")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ?si=abc")]
    [InlineData("https://m.youtube.com/shorts/dQw4w9WgXcQ")]
    [InlineData("https://www.youtube-nocookie.com/embed/dQw4w9WgXcQ")]
    [InlineData("  dQw4w9WgXcQ ")]
    public void YouTube_KnownForms_GiveVideoId(string value)
    {
        var (edition, errors) = EditionLoader.Parse(EditionJson(
            cards: $$"""[{ "card": 1, "title": "T", "artist": "A", "year": 2000, "youtube": "{{value}}" }]"""));

        Assert.Empty(errors);
        Assert.Equal("dQw4w9WgXcQ", edition!.FindCard(1)!.YouTubeId);
    }

    [Theory]
    [InlineData("https://vimeo.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/watch?v=kurz")]
    [InlineData("https://www.youtube.com/channel/UC1234567890")]
    [InlineData("javascript:alert(1)")]
    [InlineData("dQw4w9WgXc!")]
    public void YouTube_Invalid_IsReported(string value)
    {
        var (edition, errors) = EditionLoader.Parse(EditionJson(
            cards: $$"""[{ "card": 4, "title": "T", "artist": "A", "year": 2000, "youtube": "{{value}}" }]"""));

        Assert.Null(edition);
        Assert.Contains(errors, e => e.StartsWith("Karte 4: youtube"));
    }

    [Theory]
    [InlineData("https://open.spotify.com/track/4uLU6hMCjMI75M1A2tKUQC")]
    [InlineData("https://open.spotify.com/intl-de/track/4uLU6hMCjMI75M1A2tKUQC?si=abc123")]
    [InlineData("spotify:track:4uLU6hMCjMI75M1A2tKUQC")]
    [InlineData(" 4uLU6hMCjMI75M1A2tKUQC ")]
    public void Spotify_KnownForms_GiveTrackId(string value)
    {
        var (edition, errors) = EditionLoader.Parse(EditionJson(
            cards: $$"""[{ "card": 1, "title": "T", "artist": "A", "year": 2000, "spotify": "{{value}}" }]"""));

        Assert.Empty(errors);
        Assert.Equal("4uLU6hMCjMI75M1A2tKUQC", edition!.FindCard(1)!.SpotifyId);
    }

    [Theory]
    [InlineData("https://open.spotify.com/album/4uLU6hMCjMI75M1A2tKUQC")]
    [InlineData("http://open.spotify.com/track/4uLU6hMCjMI75M1A2tKUQC")]
    [InlineData("https://evil.example/track/4uLU6hMCjMI75M1A2tKUQC")]
    [InlineData("spotify:album:4uLU6hMCjMI75M1A2tKUQC")]
    [InlineData("4uLU6hMCjMI75M1A2tKUQ")]
    public void Spotify_Invalid_IsReported(string value)
    {
        var (edition, errors) = EditionLoader.Parse(EditionJson(
            cards: $$"""[{ "card": 5, "title": "T", "artist": "A", "year": 2000, "spotify": "{{value}}" }]"""));

        Assert.Null(edition);
        Assert.Contains(errors, e => e.StartsWith("Karte 5: spotify"));
    }

    [Fact]
    public void Audio_SameFileTwice_IsReported()
    {
        var (edition, errors) = EditionLoader.Parse(EditionJson(cards: """
            [{ "card": 1, "title": "T", "artist": "A", "year": 2000, "audio": "a.mp3" },
             { "card": 2, "title": "T", "artist": "A", "year": 2000, "audio": "A.mp3" }]
            """));

        Assert.Null(edition);
        Assert.Contains(errors, e => e.Contains("Karte 2") && e.Contains("Karte 1"));
    }

    [Theory]
    [InlineData("", "Titel und Interpret")]
    [InlineData("\"bonusText\": \"  Interpret und Film/Serie \",", "Interpret und Film/Serie")]
    public void BonusText_DefaultsAndIsTrimmed(string extra, string expected)
    {
        var (edition, errors) = EditionLoader.Parse(EditionJson(extra: extra));

        Assert.Empty(errors);
        Assert.Equal(expected, edition!.BonusText);
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"ab\"")]
    [InlineData("\"Titel\nund Interpret\"")]
    [InlineData("\"Titel, Interpret, Album, Jahr und Komponist\"")]
    public void InvalidBonusText_IsReported(string value)
    {
        var (edition, errors) = EditionLoader.Parse(EditionJson(extra: $"\"bonusText\": {value},"));

        Assert.Null(edition);
        Assert.Contains(errors, e => e.Contains("bonusText"));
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
    public void Videospiele_LoadsWithoutErrors()
    {
        var (edition, errors) = EditionLoader.Parse(File.ReadAllText(TestPaths.VideospieleFile));

        Assert.Empty(errors);
        Assert.NotNull(edition);
        Assert.Equal("videospiele", edition.Slug);
        Assert.Equal("VS", edition.Code);
        Assert.Equal(478, edition.Cards.Count);
        Assert.Equal("Spieltitel", edition.BonusText);
        // Standard-Edition im Image: Musikdateien und Videos gibt es nur in der eigenen Edition des Servers.
        Assert.All(edition.Cards, c => Assert.Null(c.Audio));
        Assert.All(edition.Cards, c => Assert.Equal("Spiel", c.Type));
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
        Assert.Equal(602, edition.Cards.Count);
        Assert.Equal("Interpret und Film/Serie", edition.BonusText);

        var card4 = edition.FindCard(4);
        Assert.NotNull(card4);
        Assert.Equal("Where Is My Mind?", card4.Title);
        Assert.Equal(1988, card4.Year);       // Songjahr
        Assert.Equal(1999, card4.WorkYear);
        Assert.Equal(1999, card4.PlayYear);   // "yearFrom": "work": gespielt wird mit dem Film
        Assert.Equal("Fight Club", card4.Work);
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
    public void CustomEdition_WithSameSlug_ReplacesStandard()
    {
        var result = EditionLoader.LoadMany(
            [("a.json", EditionJson(slug: "eins", code: "EI")), ("b.json", EditionJson(slug: "zwei", code: "ZW"))],
            [("eigene/a.json", EditionJson(slug: "eins", code: "EI", color: "#112233"))]);

        Assert.Empty(result.Errors);
        Assert.Equal(["eins", "zwei"], result.Editions.Select(e => e.Slug));   // Position der Standard-Edition bleibt
        Assert.Equal("#112233", result.Editions[0].Color);
        Assert.Equal(["eins"], result.CustomSlugs);
        var warning = Assert.Single(result.Warnings);
        Assert.StartsWith("eigene/a.json:", warning);
        Assert.Contains("ersetzt die Standard-Edition \"eins\" (a.json)", warning);
    }

    [Fact]
    public void CustomEdition_WithStandardCode_IsSkipped()
    {
        var result = EditionLoader.LoadMany(
            [("kino-serie.json", EditionJson(slug: "kino-serie", code: "KS"))],
            [("eigene/kaese.json", EditionJson(slug: "kaese", code: "KS"))]);

        Assert.Equal("kino-serie", Assert.Single(result.Editions).Slug);
        Assert.Empty(result.CustomSlugs);
        Assert.Contains("eigene/kaese.json: code \"KS\" ist bereits durch kino-serie.json belegt.", result.Errors);
        Assert.Contains("eigene/kaese.json: Edition wird übersprungen.", result.Errors);
    }

    [Fact]
    public void ReplacingStandard_FreesItsCode()
    {
        var result = EditionLoader.LoadMany(
            [("a.json", EditionJson(slug: "eins", code: "KS"))],
            [("eigene/a.json", EditionJson(slug: "eins", code: "NE")), ("eigene/b.json", EditionJson(slug: "neu", code: "KS"))]);

        Assert.Empty(result.Errors);
        Assert.Equal([("eins", "NE"), ("neu", "KS")], result.Editions.Select(e => (e.Slug, e.Code)));
    }

    [Fact]
    public void Replacement_WithCodeOfOtherStandard_KeepsStandard()
    {
        var result = EditionLoader.LoadMany(
            [("a.json", EditionJson(slug: "eins", code: "EI")), ("b.json", EditionJson(slug: "zwei", code: "ZW"))],
            [("eigene/a.json", EditionJson(slug: "eins", code: "ZW", color: "#112233"))]);

        Assert.Equal("#E8B04A", result.Editions[0].Color);
        Assert.Empty(result.Warnings);
        Assert.Contains(result.Errors, e => e.StartsWith("eigene/a.json:") && e.Contains("code \"ZW\"") && e.Contains("b.json"));
    }

    [Fact]
    public void TwoCustomEditions_WithSameSlug_SecondIsSkipped()
    {
        var result = EditionLoader.LoadMany(
            [("a.json", EditionJson(slug: "eins", code: "EI"))],
            [("eigene/x.json", EditionJson(slug: "eins", code: "EI")), ("eigene/y.json", EditionJson(slug: "eins", code: "EI", color: "#112233"))]);

        Assert.Equal("#E8B04A", Assert.Single(result.Editions).Color);
        Assert.Single(result.Warnings);
        Assert.Contains(result.Errors, e => e.StartsWith("eigene/y.json:") && e.Contains("slug \"eins\"") && e.Contains("eigene/x.json"));
    }

    [Fact]
    public void LoadDirectories_ReadsBothFolders_AndToleratesMissingCustom()
    {
        var root = Directory.CreateTempSubdirectory("ohrenzeuge-loader-").FullName;
        try
        {
            var standard = Directory.CreateDirectory(Path.Combine(root, "standard")).FullName;
            var custom = Directory.CreateDirectory(Path.Combine(root, "custom")).FullName;
            File.WriteAllText(Path.Combine(standard, "eins.json"), EditionJson(slug: "eins", code: "EI"));
            File.WriteAllText(Path.Combine(custom, "kaputt.json"), "{");
            File.WriteAllText(Path.Combine(custom, "neu.json"), EditionJson(slug: "neu", code: "NE"));

            var both = EditionLoader.LoadDirectories(standard, custom);
            Assert.Equal(["eins", "neu"], both.Editions.Select(e => e.Slug));
            Assert.Equal(["neu"], both.CustomSlugs);
            Assert.Contains(both.Errors, e => e.StartsWith("eigene/kaputt.json:"));

            var missing = EditionLoader.LoadDirectories(standard, Path.Combine(root, "gibt-es-nicht"));
            Assert.Equal("eins", Assert.Single(missing.Editions).Slug);
            Assert.Empty(missing.Errors);

            // Ohne Standard-Ordner laden die eigenen trotzdem; der fehlende Ordner ist aber ein Fehler.
            var noStandard = EditionLoader.LoadDirectories(Path.Combine(root, "gibt-es-nicht"), custom);
            Assert.Equal("neu", Assert.Single(noStandard.Editions).Slug);
            Assert.Contains(noStandard.Errors, e => e.Contains("nicht gefunden"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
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
