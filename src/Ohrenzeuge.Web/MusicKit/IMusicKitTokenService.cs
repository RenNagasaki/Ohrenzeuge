namespace Ohrenzeuge.Web.MusicKit;

public sealed record MusicKitToken(string Token, DateTimeOffset ExpiresAt);

/// <summary>Entweder ein Token oder eine deutsche Fehlermeldung für das Frontend.</summary>
public sealed record MusicKitTokenResult(MusicKitToken? Token, string? Error)
{
    public static MusicKitTokenResult Ok(MusicKitToken token) => new(token, null);
    public static MusicKitTokenResult Fail(string error) => new(null, error);
}

/// <summary>Gibt den Developer-Token aus und signiert ihn erst neu, wenn er weniger als 24 h gültig ist.</summary>
public interface IMusicKitTokenService
{
    MusicKitTokenResult GetToken();
}
