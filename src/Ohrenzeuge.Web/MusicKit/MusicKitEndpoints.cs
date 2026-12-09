using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Configuration;

namespace Ohrenzeuge.Web.MusicKit;

public sealed record MusicKitTokenDto(string Token, DateTimeOffset ExpiresAt, string Storefront);

public static class MusicKitEndpoints
{
    public static IEndpointRouteBuilder MapMusicKitEndpoints(this IEndpointRouteBuilder app)
    {
        // Cache-Control: no-store setzt die /api-Middleware in Program.cs.
        app.MapGet("/api/musickit/token", (IMusicKitTokenService tokens, IOptions<AppOptions> appOptions) =>
        {
            var result = tokens.GetToken();
            return result.Token is { } t
                ? Results.Ok(new MusicKitTokenDto(t.Token, t.ExpiresAt, appOptions.Value.Storefront))
                : Results.Json(new { error = result.Error }, statusCode: StatusCodes.Status503ServiceUnavailable);
        });

        return app;
    }
}
