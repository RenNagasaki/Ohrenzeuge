namespace Ohrenzeuge.Web.Configuration;

/// <summary>Abschnitt "App" der Konfiguration (siehe docs/SPEC.md, Abschnitt 6).</summary>
public sealed class AppOptions
{
    public const string Section = "App";

    /// <summary>Semikolon-getrennte Origins für den origin-Claim im MusicKit-Token.</summary>
    public string AllowedOrigins { get; set; } = "";

    /// <summary>Basis-URL, die in die QR-Codes gedruckt wird.</summary>
    public string PublicBaseUrl { get; set; } = "";

    /// <summary>Ordner mit den Standard-Editionen (im Image fest eingebaut); relativ zum Content-Root.</summary>
    public string EditionsPath { get; set; } = "data/editions";

    /// <summary>
    /// Optionaler Ordner mit eigenen Editionen dieses Servers (SPEC 4.5); leer = keine. Gleicher slug ersetzt eine
    /// Standard-Edition. Im Image <c>/data/editions-custom</c>; relativ zum Content-Root.
    /// </summary>
    public string CustomEditionsPath { get; set; } = "";

    /// <summary>Ordner für veränderliche Daten (overrides.json); relativ zum Content-Root.</summary>
    public string DataPath { get; set; } = "/data";

    /// <summary>Optional; schützt Schreibzugriffe.</summary>
    public string? AdminPin { get; set; }

    /// <summary>
    /// Ordner mit eigenen MP3-Dateien, je Edition ein Unterordner <c>{slug}/</c> (SPEC 18.4); leer = keine.
    /// Im Image <c>/data/audio</c>; relativ zum Content-Root.
    /// </summary>
    public string AudioPath { get; set; } = "";

    /// <summary>
    /// So lange wartet eine Anfrage an <c>/api</c> oder <c>/hub</c> auf das Einlesen der Musikdateien, bevor sie
    /// 503 bekommt (der Scan läuft im Hintergrund, damit <c>/healthz</c> sofort antwortet).
    /// </summary>
    public TimeSpan AudioScanWait { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Musik-Code für eigene Musikdateien (SPEC 18.1); leer = Dateien gesperrt, alles über Apple.</summary>
    public string? MusicCode { get; set; }

    /// <summary>Titelbilder der Werke beim Start auf Wikipedia suchen und unter DataPath/work-images ablegen.</summary>
    public bool WorkImageLookup { get; set; } = true;

    /// <summary>Kantenlänge der gedruckten Karten in mm (quadratisch); bestimmt, wie viele auf einen A4-Bogen passen.</summary>
    public double CardSizeMm { get; set; } = 60;

    /// <summary>
    /// Proxys, deren X-Forwarded-For/-Proto gelten (Adressen oder CIDR-Netze, Semikolon-getrennt); Loopback immer.
    /// Im Container das Netz des Reverse Proxys davor, siehe docs/BETRIEB.md.
    /// </summary>
    public string TrustedProxies { get; set; } = "";

    /// <summary>Apple-Music-Land.</summary>
    public string Storefront { get; set; } = "de";

    public IReadOnlyList<string> GetAllowedOrigins() =>
        AllowedOrigins
            .Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(o => o.TrimEnd('/'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
}
