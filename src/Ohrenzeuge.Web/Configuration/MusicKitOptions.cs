namespace Ohrenzeuge.Web.Configuration;

/// <summary>Abschnitt "MusicKit" der Konfiguration. Werte kommen aus user-secrets bzw. Umgebungsvariablen.</summary>
public sealed class MusicKitOptions
{
    public const string Section = "MusicKit";

    public string? TeamId { get; set; }
    public string? KeyId { get; set; }

    /// <summary>Pfad zur .p8-Datei; relativ zum Content-Root.</summary>
    public string? PrivateKeyPath { get; set; }

    public int TokenLifetimeDays { get; set; } = 7;
}
