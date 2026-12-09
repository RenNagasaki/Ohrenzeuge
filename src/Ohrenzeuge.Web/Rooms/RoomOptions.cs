namespace Ohrenzeuge.Web.Rooms;

/// <summary>Abschnitt "App:Rooms": Grenzen für den Online-Multiplayer (SPEC 17.6, Missbrauchsschutz).</summary>
public sealed class RoomOptions
{
    public const string Section = "App:Rooms";

    /// <summary>Höchstens so viele Räume gleichzeitig auf dem Server.</summary>
    public int MaxRooms { get; set; } = 20;

    /// <summary>Höchstens so viele offene Räume, die von derselben IP eröffnet wurden.</summary>
    public int MaxRoomsPerIp { get; set; } = 3;

    /// <summary>Unbekannte Raumcodes je IP und Minute, danach 429.</summary>
    public int MaxUnknownCodesPerMinute { get; set; } = 10;

    /// <summary>Ein Raum ohne Aktivität endet nach dieser Zeit.</summary>
    public TimeSpan IdleTimeout { get; set; } = TimeSpan.FromMinutes(30);

    /// <summary>Ein Raum endet spätestens nach dieser Zeit.</summary>
    public TimeSpan MaxLifetime { get; set; } = TimeSpan.FromHours(6);

    /// <summary>So lange darf der Spielleiter getrennt sein, dann übernimmt der nächste verbundene Spieler.</summary>
    public TimeSpan HostGrace { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Vorlauf zwischen Ziehen und gemeinsamem Start (SPEC 17.5): Zeit für die Geräte, den Song vorzubereiten.
    /// Der Server wartet nicht auf sie; wer später fertig ist, startet sofort.
    /// </summary>
    public TimeSpan PlayLead { get; set; } = TimeSpan.FromSeconds(2);
}
