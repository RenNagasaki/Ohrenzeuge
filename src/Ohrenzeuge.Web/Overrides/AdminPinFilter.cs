using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Configuration;

namespace Ohrenzeuge.Web.Overrides;

/// <summary>
/// Ist App:AdminPin gesetzt, brauchen Schreibzugriffe den Header X-Admin-Pin, sonst 401.
/// Nach zu vielen falschen PINs antwortet er für diese Adresse eine Weile mit 429 (<see cref="PinAttemptLimiter"/>).
/// </summary>
public sealed class AdminPinFilter(IOptionsMonitor<AppOptions> options, IPinAttemptLimiter limiter) : IEndpointFilter
{
    public const string HeaderName = "X-Admin-Pin";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var pin = options.CurrentValue.AdminPin;
        if (string.IsNullOrWhiteSpace(pin))
            return await next(context);

        var http = context.HttpContext;
        var client = http.Connection.RemoteIpAddress;
        if (limiter.Blocked(client) is { } left)
        {
            var minutes = (int)Math.Ceiling(left.TotalMinutes);
            http.Response.Headers.RetryAfter = ((int)Math.Ceiling(left.TotalSeconds)).ToString();
            return Results.Json(new { error = $"Zu viele falsche PINs. Bitte in {minutes} {(minutes == 1 ? "Minute" : "Minuten")} erneut versuchen." },
                statusCode: StatusCodes.Status429TooManyRequests);
        }

        var sent = http.Request.Headers[HeaderName].ToString();
        if (sent.Length == 0)
            return Unauthorized("Für Änderungen ist die Admin-PIN nötig.");

        // Vergleich in konstanter Zeit, damit die Antwortzeit nichts über die PIN verrät.
        var ok = CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(sent.Trim()), Encoding.UTF8.GetBytes(pin.Trim()));
        if (!ok)
        {
            limiter.Failed(client);
            return Unauthorized("Die Admin-PIN ist falsch.");
        }
        limiter.Succeeded(client);
        return await next(context);
    }

    private static IResult Unauthorized(string error) =>
        Results.Json(new { error }, statusCode: StatusCodes.Status401Unauthorized);
}
