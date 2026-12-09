namespace Ohrenzeuge.Web.Overrides;

/// <summary>Herkunft einer gespeicherten Zuordnung. "manual" hat immer Vorrang vor "auto".</summary>
public enum AppleIdSource
{
    Auto,
    Manual,
}

/// <summary>Gespeicherte Zuordnung Karte → Apple-Music-Song-ID.</summary>
public sealed record AppleIdOverride(string AppleId, AppleIdSource Source);

public static class AppleIdSources
{
    public const string Auto = "auto";
    public const string Manual = "manual";

    public static string ToApi(this AppleIdSource source) => source == AppleIdSource.Manual ? Manual : Auto;

    public static bool TryParse(string? value, out AppleIdSource source)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case Auto: source = AppleIdSource.Auto; return true;
            case Manual: source = AppleIdSource.Manual; return true;
            default: source = default; return false;
        }
    }
}
