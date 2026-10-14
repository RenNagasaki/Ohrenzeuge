using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Configuration;

namespace Ohrenzeuge.Web.Overrides;

/// <summary>Ist App:AdminPin gesetzt, brauchen Schreibzugriffe den Header X-Admin-Pin, sonst 401.</summary>
public sealed class AdminPinFilter(IOptionsMonitor<AppOptions> options) : IEndpointFilter
{
    public const string HeaderName = "X-Admin-Pin";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var pin = options.CurrentValue.AdminPin;
        if (string.IsNullOrWhiteSpace(pin))
            return await next(context);

        var sent = context.HttpContext.Request.Headers[HeaderName].ToString();
        if (sent.Length == 0)
            return Unauthorized("Für Änderungen ist die Admin-PIN nötig.");

        // Vergleich in konstanter Zeit, damit die Antwortzeit nichts über die PIN verrät.
        var ok = CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(sent.Trim()), Encoding.UTF8.GetBytes(pin.Trim()));
        return ok ? await next(context) : Unauthorized("Die Admin-PIN ist falsch.");
    }

    private static IResult Unauthorized(string error) =>
        Results.Json(new { error }, statusCode: StatusCodes.Status401Unauthorized);
}
