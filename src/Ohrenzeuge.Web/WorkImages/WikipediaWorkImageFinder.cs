using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Ohrenzeuge.Web.WorkImages;

public sealed record WorkImageHit(string ImageUrl, string PageUrl);

/// <summary>Sucht Titelbilder zu Werken.</summary>
public interface IWorkImageFinder
{
    /// <summary>Treffer je Werkschlüssel; Werke ohne sicheren Treffer fehlen im Ergebnis.</summary>
    Task<IReadOnlyDictionary<string, WorkImageHit>> FindAsync(IReadOnlyList<WorkRef> works, CancellationToken ct);
}

/// <summary>
/// Titelbild über Wikipedia, ohne API-Schlüssel:
/// 1. deutsche Wikipedia nach dem (deutschen) Werktitel durchsuchen,
/// 2. über den Sprachlink zum englischen Artikel (nur die englische Wikipedia führt Filmposter und Spielcover),
/// 3. dessen Seitenbild nehmen, sonst das Bild aus der Infobox (z. B. Titel-Logos von Serien).
/// Ein Artikel zählt nur, wenn seine Kurzbeschreibung zum Typ passt („1994 film by …“) und genannte Jahre zum
/// Werkjahr passen. So landet beim Werk „Batman (TV)“ nicht das Poster des Batman-Films.
/// </summary>
public sealed partial class WikipediaWorkImageFinder(IHttpClientFactory http, ILogger<WikipediaWorkImageFinder> logger) : IWorkImageFinder
{
    public const string ClientName = "work-images";
    private const string DeApi = "https://de.wikipedia.org/w/api.php";
    private const string EnApi = "https://en.wikipedia.org/w/api.php";
    private const int ThumbWidth = 500;

    private enum Kind { Film, Series, Game, Unknown }

    public async Task<IReadOnlyDictionary<string, WorkImageHit>> FindAsync(IReadOnlyList<WorkRef> works, CancellationToken ct)
    {
        var client = http.CreateClient(ClientName);
        var hits = new Dictionary<string, WorkImageHit>();
        if (works.Count == 0) return hits;

        // 1. Deutsche Wikipedia durchsuchen.
        var deTitles = new Dictionary<string, IReadOnlyList<string>>();
        foreach (var w in works)
        {
            var term = Join(SearchTitle(w.Work), w.Year?.ToString(CultureInfo.InvariantCulture), GermanSearchWord(w.Type));
            deTitles[w.Key] = PickSearchResults(await SearchAsync(client, DeApi, term, ct), w.Work)
                .Concat(GuessGermanTitles(w)).Distinct().ToArray();
        }

        // 2. Sprachlinks zur englischen Wikipedia, für alle Werke in einer Anfrage.
        var enByDe = await LangLinksAsync(client, deTitles.Values.SelectMany(t => t).Distinct().ToArray(), ct);
        var enTitles = works.ToDictionary(w => w.Key,
            w => (IReadOnlyList<string>)deTitles[w.Key].Select(t => enByDe.GetValueOrDefault(t)).OfType<string>().Distinct().ToArray());

        // 3. Beschreibung und Seitenbild aller englischen Kandidaten, in einer Anfrage.
        var needInfobox = new Dictionary<string, string>();   // Werk → englischer Artikel ohne Seitenbild
        var open = await PickPagesAsync(client, works, enTitles, hits, needInfobox, ct);

        // Kein passender Artikel über die deutsche Wikipedia: englisch suchen, dann noch einmal prüfen.
        if (open.Count > 0)
        {
            var enSearch = new Dictionary<string, IReadOnlyList<string>>();
            foreach (var w in open)
            {
                var term = Join(SearchTitle(w.Work), w.Year?.ToString(CultureInfo.InvariantCulture), EnglishSearchWord(w.Type));
                enSearch[w.Key] = (await SearchAsync(client, EnApi, term, ct)).Except(enTitles[w.Key]).Take(3).ToArray();
            }
            await PickPagesAsync(client, open, enSearch, hits, needInfobox, ct);
        }

        // 4. Ohne Seitenbild: Bild aus der Infobox.
        if (needInfobox.Count > 0)
        {
            var files = new Dictionary<string, string>();
            foreach (var (key, title) in needInfobox)
            {
                if (await InfoboxImageAsync(client, title, ct) is { } file) files[key] = file;
            }

            var urls = await ImageUrlsAsync(client, files.Values.Distinct().ToArray(), ct);
            foreach (var (key, file) in files)
            {
                if (urls.GetValueOrDefault(file) is { } url) hits[key] = new(url, PageUrl(needInfobox[key]));
            }
        }

        logger.LogDebug("Werkbilder: {Hits} von {Count} Werken auf Wikipedia gefunden.", hits.Count, works.Count);
        return hits;
    }

    /// <summary>Erster passender Artikel je Werk; liefert die Werke ohne passenden Artikel.</summary>
    private static async Task<List<WorkRef>> PickPagesAsync(HttpClient client, IReadOnlyList<WorkRef> works,
        Dictionary<string, IReadOnlyList<string>> candidates, Dictionary<string, WorkImageHit> hits,
        Dictionary<string, string> needInfobox, CancellationToken ct)
    {
        var pages = await PageInfoAsync(client, candidates.Values.SelectMany(t => t).Distinct().ToArray(), ct);
        var open = new List<WorkRef>();
        foreach (var w in works)
        {
            var page = candidates[w.Key].Select(t => pages.GetValueOrDefault(t)).OfType<PageInfo>().FirstOrDefault(p => Matches(w, p.Description));
            if (page is null) open.Add(w);
            else if (page.Thumbnail is not null) hits[w.Key] = new(page.Thumbnail, PageUrl(page.Title));
            else needInfobox[w.Key] = page.Title;
        }
        return open;
    }

    /* ---------- Bewertung ---------- */

    private static Kind KindOf(string? type) => type?.Trim().ToLowerInvariant() switch
    {
        "film" or "kinofilm" or "spielfilm" or "movie" => Kind.Film,
        "serie" or "fernsehserie" or "tv-serie" or "miniserie" or "anime" or "cartoon" or "zeichentrickserie" => Kind.Series,
        "spiel" or "videospiel" or "computerspiel" or "game" => Kind.Game,
        _ => Kind.Unknown,
    };

    private static string? GermanSearchWord(string? type) => KindOf(type) switch
    {
        Kind.Series when string.Equals(type, "Serie", StringComparison.OrdinalIgnoreCase) => "Fernsehserie",
        _ => type,
    };

    private static string EnglishSearchWord(string? type) => KindOf(type) switch
    {
        Kind.Film => "film",
        Kind.Series => "television series",
        Kind.Game => "video game",
        _ => "",
    };

    [GeneratedRegex(@"\b(film|movie)\b", RegexOptions.IgnoreCase)]
    private static partial Regex FilmPattern();

    [GeneratedRegex(@"television|\btv\b|series|sitcom|anime|animated|cartoon|soap opera", RegexOptions.IgnoreCase)]
    private static partial Regex SeriesPattern();

    [GeneratedRegex(@"\bgame\b", RegexOptions.IgnoreCase)]
    private static partial Regex GamePattern();

    [GeneratedRegex(@"\b(film|movie|television|tv|series|sitcom|anime|animated|cartoon|game)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AnyWorkPattern();

    [GeneratedRegex(@"\b(1[89]\d\d|20\d\d)\b")]
    private static partial Regex YearPattern();

    /// <summary>Passt die Kurzbeschreibung des englischen Artikels zum Werk?</summary>
    internal static bool Matches(WorkRef work, string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return false;
        var typeOk = KindOf(work.Type) switch
        {
            Kind.Film => FilmPattern().IsMatch(description),
            Kind.Series => SeriesPattern().IsMatch(description),
            Kind.Game => GamePattern().IsMatch(description),
            _ => AnyWorkPattern().IsMatch(description),
        };
        if (!typeOk) return false;
        if (work.Year is not { } year) return true;

        // Nennt die Beschreibung Jahre, muss eines höchstens 1 Jahr vom Werkjahr abweichen (Remakes!).
        var years = YearPattern().Matches(description).Select(m => int.Parse(m.Value, CultureInfo.InvariantCulture)).ToArray();
        return years.Length == 0 || years.Any(y => Math.Abs(y - year) <= 1);
    }

    [GeneratedRegex(@"\s*\([^)]*\)\s*$")]
    private static partial Regex TrailingParenthesis();

    /// <summary>Klammerzusätze aus den Daten („Batman (TV)“, „… (1971)“) stören die Suche.</summary>
    internal static string SearchTitle(string work) => TrailingParenthesis().Replace(work, "").Trim() is { Length: > 0 } t ? t : work;

    /// <summary>
    /// Übliche Artikeltitel der deutschen Wikipedia („Friends“, „Friends (Fernsehserie)“), falls die Volltextsuche
    /// den Artikel selbst nicht liefert. Nicht existierende Titel kosten nichts, sie laufen in derselben Anfrage mit.
    /// </summary>
    internal static IEnumerable<string> GuessGermanTitles(WorkRef w)
    {
        var title = SearchTitle(w.Work);
        yield return title;
        var suffix = KindOf(w.Type) switch
        {
            Kind.Film => "Film",
            Kind.Series => "Fernsehserie",
            Kind.Game => "Computerspiel",
            _ => null,
        };
        if (suffix is null) yield break;
        yield return $"{title} ({suffix})";
        if (w.Year is { } year) yield return $"{title} ({year.ToString(CultureInfo.InvariantCulture)})";
    }

    /// <summary>Artikel, deren Titel (ohne Klammerzusatz) dem Werk entspricht, zuerst; sonst die ersten zwei.</summary>
    internal static IReadOnlyList<string> PickSearchResults(IReadOnlyList<string> titles, string work)
    {
        var wanted = Normalize(SearchTitle(work));
        var exact = titles.Where(t => Normalize(SearchTitle(t)) == wanted).Take(3).ToArray();
        return exact.Length > 0 ? exact : titles.Take(2).ToArray();
    }

    private static string Normalize(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s.Replace("ß", "ss").Normalize(NormalizationForm.FormD).ToLowerInvariant())
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
        }
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    [GeneratedRegex(@"^\|\s*image\s*=\s*(?<file>[^|\n]+)", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex InfoboxImagePattern();

    /// <summary>Dateiname aus „| image = Foo.svg“ in der Infobox, ohne „File:“ und Wiki-Klammern.</summary>
    internal static string? ParseInfoboxImage(string wikitext)
    {
        var m = InfoboxImagePattern().Match(wikitext);
        if (!m.Success) return null;
        var file = m.Groups["file"].Value.Trim().Trim('[', ']').Trim();
        var colon = file.IndexOf(':');
        if (colon > 0 && file[..colon] is "File" or "Image" or "Datei") file = file[(colon + 1)..].Trim();
        return file.Length > 0 && file.Contains('.') ? file : null;
    }

    private static string Join(params string?[] parts) => string.Join(' ', parts.Where(p => !string.IsNullOrWhiteSpace(p)));

    private static string PageUrl(string title) => "https://en.wikipedia.org/wiki/" + Uri.EscapeDataString(title.Replace(' ', '_'));

    /* ---------- Wikipedia-API ---------- */

    private sealed record PageInfo(string Title, string? Description, string? Thumbnail);

    private static async Task<JsonElement> GetAsync(HttpClient client, string api, IEnumerable<(string Key, string Value)> query, CancellationToken ct)
    {
        var url = api + "?format=json&formatversion=2&" +
                  string.Join('&', query.Select(q => $"{q.Key}={Uri.EscapeDataString(q.Value)}"));
        using var response = await client.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        return doc.RootElement.Clone();
    }

    private static async Task<IReadOnlyList<string>> SearchAsync(HttpClient client, string api, string term, CancellationToken ct)
    {
        var json = await GetAsync(client, api, [("action", "query"), ("list", "search"), ("srsearch", term), ("srlimit", "5")], ct);
        return json.TryGetProperty("query", out var q) && q.TryGetProperty("search", out var s)
            ? s.EnumerateArray().Select(h => h.GetProperty("title").GetString()!).ToArray()
            : [];
    }

    /// <summary>Löst angefragte Titel über „normalized“ und „redirects“ zum tatsächlichen Seitentitel auf.</summary>
    private static Func<string, string> TitleResolver(JsonElement query)
    {
        var map = new Dictionary<string, string>();
        foreach (var name in new[] { "normalized", "redirects" })
        {
            if (!query.TryGetProperty(name, out var list)) continue;
            foreach (var e in list.EnumerateArray())
                map[e.GetProperty("from").GetString()!] = e.GetProperty("to").GetString()!;
        }

        return title =>
        {
            for (var i = 0; i < 5 && map.TryGetValue(title, out var next); i++) title = next;
            return title;
        };
    }

    private static IEnumerable<JsonElement> Pages(JsonElement query) =>
        query.TryGetProperty("pages", out var pages) ? pages.EnumerateArray() : [];

    private static async Task<Dictionary<string, string>> LangLinksAsync(HttpClient client, string[] deTitles, CancellationToken ct)
    {
        var result = new Dictionary<string, string>();
        foreach (var chunk in deTitles.Chunk(50))
        {
            var json = await GetAsync(client, DeApi, [("action", "query"), ("prop", "langlinks"), ("lllang", "en"), ("lllimit", "max"),
                ("redirects", "1"), ("titles", string.Join('|', chunk))], ct);
            if (!json.TryGetProperty("query", out var q)) continue;
            var resolve = TitleResolver(q);
            var en = Pages(q)
                .Where(p => p.TryGetProperty("langlinks", out var l) && l.GetArrayLength() > 0)
                .ToDictionary(p => p.GetProperty("title").GetString()!, p => p.GetProperty("langlinks")[0].GetProperty("title").GetString()!);
            foreach (var t in chunk)
            {
                if (en.TryGetValue(resolve(t), out var link)) result[t] = link;
            }
        }
        return result;
    }

    private static async Task<Dictionary<string, PageInfo>> PageInfoAsync(HttpClient client, string[] enTitles, CancellationToken ct)
    {
        var result = new Dictionary<string, PageInfo>();
        foreach (var chunk in enTitles.Chunk(50))
        {
            var json = await GetAsync(client, EnApi, [("action", "query"), ("prop", "pageimages|description"), ("piprop", "thumbnail"),
                ("pithumbsize", ThumbWidth.ToString(CultureInfo.InvariantCulture)), ("pilicense", "any"), ("pilimit", "max"),
                ("redirects", "1"), ("titles", string.Join('|', chunk))], ct);
            if (!json.TryGetProperty("query", out var q)) continue;
            var resolve = TitleResolver(q);
            var pages = Pages(q)
                .Where(p => !p.TryGetProperty("missing", out _))
                .Select(p => new PageInfo(
                    p.GetProperty("title").GetString()!,
                    p.TryGetProperty("description", out var d) ? d.GetString() : null,
                    p.TryGetProperty("thumbnail", out var th) ? th.GetProperty("source").GetString() : null))
                .ToDictionary(p => p.Title);
            foreach (var t in chunk)
            {
                if (pages.TryGetValue(resolve(t), out var page)) result[t] = page;
            }
        }
        return result;
    }

    private async Task<string?> InfoboxImageAsync(HttpClient client, string title, CancellationToken ct)
    {
        var json = await GetAsync(client, EnApi, [("action", "query"), ("prop", "revisions"), ("rvprop", "content"), ("rvslots", "main"),
            ("rvsection", "0"), ("redirects", "1"), ("titles", title)], ct);
        var text = json.TryGetProperty("query", out var q)
            ? Pages(q).SelectMany(p => p.TryGetProperty("revisions", out var r) ? r.EnumerateArray() : [])
                .Select(r => r.GetProperty("slots").GetProperty("main").GetProperty("content").GetString())
                .FirstOrDefault()
            : null;
        var file = text is null ? null : ParseInfoboxImage(text);
        if (file is null) logger.LogDebug("Werkbilder: kein Infobox-Bild in {Title}.", title);
        return file;
    }

    private static async Task<Dictionary<string, string>> ImageUrlsAsync(HttpClient client, string[] files, CancellationToken ct)
    {
        var result = new Dictionary<string, string>();
        foreach (var chunk in files.Chunk(50))
        {
            var json = await GetAsync(client, EnApi, [("action", "query"), ("prop", "imageinfo"), ("iiprop", "url"),
                ("iiurlwidth", ThumbWidth.ToString(CultureInfo.InvariantCulture)), ("titles", string.Join('|', chunk.Select(f => "File:" + f)))], ct);
            if (!json.TryGetProperty("query", out var q)) continue;
            var resolve = TitleResolver(q);
            var urls = Pages(q)
                .Where(p => p.TryGetProperty("imageinfo", out var ii) && ii.GetArrayLength() > 0)
                .ToDictionary(p => p.GetProperty("title").GetString()!, p =>
                {
                    var ii = p.GetProperty("imageinfo")[0];
                    return (ii.TryGetProperty("thumburl", out var t) ? t.GetString() : ii.GetProperty("url").GetString())!;
                });
            foreach (var f in chunk)
            {
                if (urls.TryGetValue(resolve("File:" + f), out var url)) result[f] = url;
            }
        }
        return result;
    }
}
