using System.Text.RegularExpressions;

namespace Ohrenzeuge.Web.Editions;

/// <summary>
/// Feld <c>youtube</c> einer Karte (SPEC 4.1): Video-ID aus einer YouTube-Adresse (<c>watch?v=</c>, <c>youtu.be/</c>,
/// <c>/embed/</c>, <c>/shorts/</c>, <c>/live/</c>) oder die nackte ID. Die App bettet nur die ID ein, nie die Adresse.
/// </summary>
public static partial class YouTubeVideo
{
    [GeneratedRegex("^[A-Za-z0-9_-]{11}$")]
    private static partial Regex IdPattern();

    private static readonly string[] Hosts = ["youtube.com", "www.youtube.com", "m.youtube.com", "music.youtube.com",
        "youtube-nocookie.com", "www.youtube-nocookie.com"];

    /// <summary>Die Video-ID oder <c>null</c>, wenn der Wert kein YouTube-Video bezeichnet.</summary>
    public static string? ParseId(string value)
    {
        var v = value.Trim();
        if (IdPattern().IsMatch(v)) return v;
        if (!Uri.TryCreate(v, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            return null;

        var host = uri.Host.ToLowerInvariant();
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        string? id = null;
        if (host is "youtu.be" or "www.youtu.be")
            id = segments.FirstOrDefault();
        else if (Hosts.Contains(host))
        {
            if (segments is ["watch"])
                id = QueryValue(uri.Query, "v");
            else if (segments is ["embed" or "shorts" or "live" or "v", var s, ..])
                id = s;
        }
        return id is not null && IdPattern().IsMatch(id) ? id : null;
    }

    private static string? QueryValue(string query, string key)
    {
        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var i = pair.IndexOf('=');
            if (i > 0 && pair[..i] == key) return Uri.UnescapeDataString(pair[(i + 1)..]);
        }
        return null;
    }
}
