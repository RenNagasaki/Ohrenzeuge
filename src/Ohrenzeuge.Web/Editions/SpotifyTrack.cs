using System.Text.RegularExpressions;

namespace Ohrenzeuge.Web.Editions;

/// <summary>
/// Feld <c>spotify</c> einer Karte (SPEC 4.1, 19.4): Track-ID aus <c>https://open.spotify.com/track/…</c> (auch mit
/// Sprachpfad <c>/intl-de/</c> und <c>?si=…</c>), <c>spotify:track:…</c> oder die nackte 22-stellige ID.
/// Nur für den Link in der Favoritenliste, nie zum Abspielen.
/// </summary>
public static partial class SpotifyTrack
{
    [GeneratedRegex("^[A-Za-z0-9]{22}$")]
    private static partial Regex IdPattern();

    private const string UriPrefix = "spotify:track:";

    /// <summary>Die Track-ID oder <c>null</c>, wenn der Wert keinen Spotify-Track bezeichnet.</summary>
    public static string? ParseId(string value)
    {
        var v = value.Trim();
        string? id = null;
        if (v.StartsWith(UriPrefix, StringComparison.Ordinal))
            id = v[UriPrefix.Length..];
        else if (!v.Contains(':'))
            id = v;
        else if (Uri.TryCreate(v, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
                 && uri.Host.ToLowerInvariant() is "open.spotify.com" or "play.spotify.com")
        {
            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments is [var first, ..] && first.StartsWith("intl-", StringComparison.Ordinal))
                segments = segments[1..];
            if (segments is ["track", var s])
                id = s;
        }
        return id is not null && IdPattern().IsMatch(id) ? id : null;
    }

    public static string Url(string id) => $"https://open.spotify.com/track/{id}";
}
