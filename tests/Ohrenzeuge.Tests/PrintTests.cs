using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ohrenzeuge.Web.Print;

namespace Ohrenzeuge.Tests;

public class CardSheetLayoutTests
{
    [Fact]
    public void Default_FitsThreeByFourCentered()
    {
        var layout = CardSheetLayout.For(60);

        Assert.Equal((3, 4), (layout.Columns, layout.Rows));
        Assert.Equal(12, layout.CardsPerSheet);
        Assert.Equal(15, layout.OriginX, 3);      // (210 - 180) / 2
        Assert.Equal(28.5, layout.OriginY, 3);    // (297 - 240) / 2
    }

    [Fact]
    public void SmallerCards_FitMorePerSheet()
    {
        var layout = CardSheetLayout.For(50);

        Assert.Equal((3, 5), (layout.Columns, layout.Rows));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(200)]
    [InlineData(double.NaN)]
    public void InvalidSize_Throws(double size) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => CardSheetLayout.For(size));

    [Fact]
    public void Back_MirrorsColumnsForLongEdgeDuplex()
    {
        var layout = CardSheetLayout.For(60);

        // Platz 0 steht vorn oben links, hinten oben rechts; die Zeile bleibt gleich.
        Assert.Equal((0, 0), (layout.ColumnOf(0, back: false), layout.RowOf(0)));
        Assert.Equal(2, layout.ColumnOf(0, back: true));
        Assert.Equal(1, layout.ColumnOf(4, back: true));
        Assert.Equal(1, layout.RowOf(4));

        // Gespiegelt an der Seitenmitte: Vorder- und Rückseite liegen beim Wenden übereinander.
        for (var slot = 0; slot < layout.CardsPerSheet; slot++)
        {
            var (frontX, frontY) = layout.Position(slot, back: false);
            var (backX, backY) = layout.Position(slot, back: true);
            Assert.Equal(CardSheetLayout.PageWidth - frontX - layout.CardSize, backX, 6);
            Assert.Equal(frontY, backY);
        }
    }

    [Fact]
    public void CropMarks_OneMarkPerCutLineOnBothEnds()
    {
        var svg = CardPdfRenderer.CropMarksSvg(CardSheetLayout.For(60));

        // 4 senkrechte Schnittlinien oben und unten, 5 waagerechte links und rechts.
        Assert.Equal(2 * 4 + 2 * 5, Regex.Matches(svg, "M").Count);
        Assert.Contains("viewBox=\"0 0 210 297\"", svg);
        Assert.Contains("M15 21L15 27", svg);   // erste Marke: oberhalb von x = 15 mm, 1,5 mm Abstand zum Raster
    }
}

public class WorkKickerYearTests
{
    [Theory]
    [InlineData(1939, 1994, false, "1994")]        // Songjahr groß, Werkjahr klein
    [InlineData(1994, 1994, false, null)]          // gleich: nicht doppelt
    [InlineData(1939, 1994, true, "Song 1939")]    // Werkjahr groß, Songjahr klein
    [InlineData(1994, 1994, true, null)]
    [InlineData(1994, null, false, null)]
    public void ShowsTheOtherYearOnlyWhenItDiffers(int year, int? workYear, bool fromWork, string? expected)
    {
        var card = new Ohrenzeuge.Web.Editions.Card(1, "T", "A", year, "W", "Film", workYear, false, null, YearFromWork: fromWork);

        Assert.Equal(expected, CardFaces.WorkKickerYear(card));
    }
}

public class PrintColorsTests
{
    [Fact]
    public void EnsureContrast_DarkensGoldForWhitePaper()
    {
        var text = PrintColors.EnsureContrast("#E8B04A", PrintColors.Paper, 4.5, PrintColors.Ink);

        Assert.NotEqual("#E8B04A", text);
        Assert.True(PrintColors.ContrastRatio(text, PrintColors.Paper) >= 4.5);
    }

    [Fact]
    public void EnsureContrast_KeepsColorThatIsAlreadyReadable() =>
        Assert.Equal("#1A3C8C", PrintColors.EnsureContrast("#1A3C8C", PrintColors.Paper, 4.5, PrintColors.Ink));

    [Fact]
    public void EnsureContrast_InvalidColorFallsBack() =>
        Assert.Equal(PrintColors.Ink, PrintColors.EnsureContrast("gold", PrintColors.Paper, 3, PrintColors.Ink));

    [Fact]
    public void DecadeTint_DiffersBetweenNeighbouringDecadesAndCoversOldYears()
    {
        Assert.Equal(PrintColors.DecadeTint(1990), PrintColors.DecadeTint(1999));
        Assert.NotEqual(PrintColors.DecadeTint(1989), PrintColors.DecadeTint(1990));
        Assert.Equal(PrintColors.DecadeTint(1787), PrintColors.DecadeTint(1949));
        Assert.Equal(PrintColors.DecadeTint(2020), PrintColors.DecadeTint(2031));
    }

    [Fact]
    public void DecadeTints_StayLightEnoughForInk()
    {
        for (var year = 1940; year <= 2030; year += 10)
            Assert.True(PrintColors.ContrastRatio(PrintColors.DecadeTint(year), PrintColors.Ink) >= 12, $"Jahr {year}");
    }
}

public class QrSvgTests
{
    [Fact]
    public void CardLink_ContainsOnlyEditionAndNumber()
    {
        Assert.Equal("https://oz.example/c/kino-serie/42", CardLink.For("https://oz.example/", "kino-serie", 42));
        Assert.Equal("https://oz.example/c/test-edition/1", CardLink.For("https://oz.example", "test-edition", 1));
    }

    [Fact]
    public void Render_IsSquareSvgWithoutQuietZone()
    {
        var svg = QrSvg.Render("https://oz.example/c/kino-serie/42");

        // Version 3 (29 Module) reicht für diese Länge bei Fehlerkorrektur M; die Ruhezone ist abgeschnitten.
        Assert.StartsWith("<svg", svg);
        Assert.Contains("viewBox=\"0 0 29 29\"", svg);
        // Das Positionsmuster oben links beginnt im ersten Modul.
        Assert.Contains("d=\"M0 0h1v1h-1z", svg);
    }
}

public class PrintApiTests(OhrenzeugeFactory factory) : IClassFixture<OhrenzeugeFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Pdf_HasFrontAndBackSheetPerTwelveCards()
    {
        var response = await _client.GetAsync("/api/editions/kino-serie/cards.pdf?from=1&to=13");
        var pdf = await response.Content.ReadAsByteArrayAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("inline", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("\"ohrenzeuge-kino-serie-0001-0013.pdf\"", response.Content.Headers.ContentDisposition?.FileName);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.Equal(4, PageCount(pdf));    // 13 Karten = 2 Bögen, je Vorder- und Rückseite
    }

    [Fact]
    public async Task Pdf_RulesAddPageAndBlankBack()
    {
        var withRules = await _client.GetByteArrayAsync("/api/editions/test-edition/cards.pdf?rules=1");
        var without = await _client.GetByteArrayAsync("/api/editions/test-edition/cards.pdf");

        Assert.Equal(2, PageCount(without));   // Edition ohne work: 3 Karten auf einem Bogen
        Assert.Equal(4, PageCount(withRules));
    }

    [Fact]
    public async Task Pdf_FileNameNamesFirstAndLastPrintedCard()
    {
        // Bereich über Lücken hinweg: Die Test-Edition hat 1, 2 und 42.
        var response = await _client.GetAsync("/api/editions/test-edition/cards.pdf?from=2&to=100");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("\"ohrenzeuge-test-edition-0002-0042.pdf\"", response.Content.Headers.ContentDisposition?.FileName);
    }

    [Theory]
    [InlineData("/api/editions/gibt-es-nicht/cards.pdf", HttpStatusCode.NotFound, "gibt es nicht")]
    [InlineData("/api/editions/kino-serie/cards.pdf?from=abc", HttpStatusCode.BadRequest, "Kartennummern")]
    [InlineData("/api/editions/kino-serie/cards.pdf?from=-1", HttpStatusCode.BadRequest, "Kartennummern")]
    [InlineData("/api/editions/kino-serie/cards.pdf?from=20&to=10", HttpStatusCode.BadRequest, "größer")]
    [InlineData("/api/editions/kino-serie/cards.pdf?from=5000", HttpStatusCode.BadRequest, "keine Karten")]
    public async Task Pdf_ErrorsAsGermanJson(string url, HttpStatusCode status, string message)
    {
        var response = await _client.GetAsync(url);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(status, response.StatusCode);
        Assert.Contains(message, json.GetProperty("error").GetString());
    }

    // Seitenzahl aus dem Seitenbaum: der größte /Count-Wert ist der des Wurzelknotens.
    private static int PageCount(byte[] pdf) =>
        Regex.Matches(Encoding.Latin1.GetString(pdf), @"/Count (\d+)").Max(m => int.Parse(m.Groups[1].Value));
}

public class CardImageApiTests(OhrenzeugeFactory factory) : IClassFixture<OhrenzeugeFactory>
{
    // 1 × 1 Pixel, rot.
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Zip_HasFrontAndBackFolderWithOneSquarePngPerSide()
    {
        var response = await _client.PostAsync("/api/editions/test-edition/cards.zip", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/zip", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("\"ohrenzeuge-test-edition-bilder.zip\"", response.Content.Headers.ContentDisposition?.FileName);

        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(await response.Content.ReadAsByteArrayAsync()));
        Assert.Equal(
            ["Back/TE001-Back.png", "Back/TE002-Back.png", "Back/TE042-Back.png",
             "Front/TE001-Front.png", "Front/TE002-Front.png", "Front/TE042-Front.png"],
            zip.Entries.Select(e => e.FullName).Order());
        foreach (var entry in zip.Entries)
            Assert.Equal((896, 896), PngSize(entry));
    }

    [Fact]
    public async Task Zip_HonoursRangeAndBackgrounds()
    {
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(TinyPng), "front", "hintergrund.png");
        form.Add(new ByteArrayContent(TinyPng), "back", "hintergrund.png");

        var response = await _client.PostAsync("/api/editions/test-edition/cards.zip?from=2&to=2", form);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(await response.Content.ReadAsByteArrayAsync()));
        Assert.Equal(["Back/TE002-Back.png", "Front/TE002-Front.png"], zip.Entries.Select(e => e.FullName).Order());
    }

    [Fact]
    public async Task Zip_RejectsBackgroundThatIsNoImage()
    {
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("kein Bild")), "back", "notiz.txt");

        var response = await _client.PostAsync("/api/editions/test-edition/cards.zip", form);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Rückseite", json.GetProperty("error").GetString());
    }

    [Theory]
    [InlineData("/api/editions/gibt-es-nicht/cards.zip", HttpStatusCode.NotFound, "gibt es nicht")]
    [InlineData("/api/editions/test-edition/cards.zip?from=50&to=10", HttpStatusCode.BadRequest, "größer")]
    [InlineData("/api/editions/test-edition/cards.zip?from=100", HttpStatusCode.BadRequest, "keine Karten")]
    public async Task Zip_ErrorsAsGermanJson(string url, HttpStatusCode status, string message)
    {
        var response = await _client.PostAsync(url, null);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(status, response.StatusCode);
        Assert.Contains(message, json.GetProperty("error").GetString());
    }

    // Breite und Höhe aus dem IHDR-Block (Bytes 16–23, big-endian).
    private static (int, int) PngSize(System.IO.Compression.ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        var head = new byte[24];
        stream.ReadExactly(head);
        Assert.Equal("PNG", Encoding.ASCII.GetString(head, 1, 3));
        return (System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(16)),
            System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(20)));
    }
}

public class CardImagePinTests(PinProtectedFactory factory) : IClassFixture<PinProtectedFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Zip_NeedsAdminPinWhenSet()
    {
        var without = await _client.PostAsync("/api/editions/test-edition/cards.zip?from=1&to=1", null);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/editions/test-edition/cards.zip?from=1&to=1");
        request.Headers.Add("X-Admin-Pin", PinProtectedFactory.Pin);
        var with = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, without.StatusCode);
        Assert.Equal(HttpStatusCode.OK, with.StatusCode);
    }
}

public class CardImageNamesTests
{
    private static Ohrenzeuge.Web.Editions.Edition Edition(params int[] numbers) =>
        new("ks", "KS", "Kino", null, "#E8B04A",
            numbers.Select(n => new Ohrenzeuge.Web.Editions.Card(n, "T", "A", 2000, null, null, null, false, null)).ToArray());

    [Fact]
    public void ThreeDigitsAtLeast_MoreWhenTheEditionNeedsThem()
    {
        Assert.Equal("Front/KS001-Front.png", CardImageNames.For(Edition(1, 602), 1, CardImageNames.Digits(Edition(1, 602)), CardImageNames.Front));
        Assert.Equal("Back/KS0042-Back.png", CardImageNames.For(Edition(1, 1028), 42, CardImageNames.Digits(Edition(1, 1028)), CardImageNames.Back));
    }
}
