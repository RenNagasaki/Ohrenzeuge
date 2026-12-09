namespace Ohrenzeuge.Web.Print;

/// <summary>Inhalt der QR-Codes: {PublicBaseUrl}/c/{slug}/{card} (SPEC 8.3, 8.4). Nie mit Songangaben.</summary>
public static class CardLink
{
    public static string For(string baseUrl, string slug, int card) => $"{baseUrl.TrimEnd('/')}/c/{slug}/{card}";
}
