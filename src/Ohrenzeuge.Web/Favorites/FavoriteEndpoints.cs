using Microsoft.AspNetCore.Mvc;
using Ohrenzeuge.Web.Editions;
using Ohrenzeuge.Web.Overrides;
using Ohrenzeuge.Web.Rooms;

namespace Ohrenzeuge.Web.Favorites;

public sealed record FavoriteLoginRequest(string? Name, string? Pin, bool Create);

public sealed record FavoriteDeleteRequest(string? Pin);

/// <summary>Favoriten (SPEC 19.4): Anmelden mit Name und PIN, Herz setzen und entfernen, Liste abrufen und löschen.</summary>
public static class FavoriteEndpoints
{
    /// <summary>Falsche PINs je Besucher-IP.</summary>
    public const string IpLimiterKey = "favorites-ip";

    /// <summary>Falsche PINs je Name, gegen Raten von vielen Adressen aus.</summary>
    public const string NameLimiterKey = "favorites-name";

    /// <summary>Neue Listen je Besucher-IP und Tag.</summary>
    public const string CreateLimiterKey = "favorites-create";

    public const int MaxCreatedPerDay = 5;

    public static IServiceCollection AddFavorites(this IServiceCollection services)
    {
        services.AddSingleton<IFavoriteStore, JsonFileFavoriteStore>();
        services.AddSingleton<IFavoriteAccess, FavoriteAccess>();
        services.AddKeyedSingleton<IPinAttemptLimiter, PinAttemptLimiter>(IpLimiterKey);
        services.AddKeyedSingleton<IPinAttemptLimiter, PinAttemptLimiter>(NameLimiterKey);
        services.AddKeyedSingleton<IPinAttemptLimiter>(CreateLimiterKey, (sp, _) =>
            new PinAttemptLimiter(sp.GetRequiredService<TimeProvider>(), MaxCreatedPerDay, TimeSpan.FromDays(1)));
        return services;
    }

    public static IEndpointRouteBuilder MapFavoriteEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/favorites");

        api.MapPost("/login", async (FavoriteLoginRequest? body, HttpContext http, IFavoriteStore store, IFavoriteAccess access,
            [FromKeyedServices(IpLimiterKey)] IPinAttemptLimiter ipLimiter,
            [FromKeyedServices(NameLimiterKey)] IPinAttemptLimiter nameLimiter,
            [FromKeyedServices(CreateLimiterKey)] IPinAttemptLimiter createLimiter, CancellationToken ct) =>
        {
            if (RoomManager.NormalizeName(body?.Name) is not { } name)
                return Error($"Bitte einen Namen mit 1 bis {RoomManager.MaxNameLength} Zeichen eingeben.", StatusCodes.Status400BadRequest);
            if (FavoritePin.Normalize(body!.Pin) is not { } pin)
                return Error($"Die PIN braucht {FavoritePin.MinLength} bis {FavoritePin.MaxLength} Zeichen.", StatusCodes.Status400BadRequest);

            var client = http.Connection.RemoteIpAddress;
            var nameKey = name.ToLowerInvariant();
            if ((ipLimiter.Blocked(client) ?? nameLimiter.Blocked(nameKey)) is { } left)
                return TooMany(http, left, "Zu viele falsche PINs");

            if (store.FindByName(name) is { } list)
            {
                if (!FavoritePin.Verify(list, pin))
                {
                    ipLimiter.Failed(client);
                    nameLimiter.Failed(nameKey);
                    return Error("PIN falsch.", StatusCodes.Status401Unauthorized);
                }
                // Nur der Zähler des Namens: Wer seine eigene Liste öffnet, soll damit nicht die Sperre seiner Adresse
                // für das Raten fremder PINs zurücksetzen.
                nameLimiter.Succeeded(nameKey);
                access.IssueCookie(http, list.Id);
                return Results.Ok(new { name = list.Name, count = list.Items.Count });
            }

            if (!body.Create)
                return Results.Json(new { error = $"Eine Favoritenliste „{name}“ gibt es noch nicht.", unknown = true },
                    statusCode: StatusCodes.Status404NotFound);
            if (createLimiter.Blocked(client) is { } wait)
                return TooMany(http, wait, $"Von deinem Anschluss wurden heute schon {MaxCreatedPerDay} Favoritenlisten angelegt");

            var created = await store.CreateAsync(name, pin, ct);
            switch (created.Outcome)
            {
                case CreateFavoriteListOutcome.NameTaken:
                    return Error($"Den Namen „{name}“ hat gerade jemand anderes genommen. Bitte noch einmal anmelden.", StatusCodes.Status409Conflict);
                case CreateFavoriteListOutcome.Full:
                    return Error("Auf diesem Server gibt es schon zu viele Favoritenlisten.", StatusCodes.Status507InsufficientStorage);
            }
            createLimiter.Failed(client);   // zählt angelegte Listen, nicht Fehler
            access.IssueCookie(http, created.List!.Id);
            return Results.Ok(new { name = created.List.Name, count = 0 });
        });

        api.MapPost("/logout", (HttpContext http, IFavoriteAccess access) =>
        {
            access.ClearCookie(http);
            return Results.NoContent();
        });

        api.MapGet("/", (HttpContext http, IFavoriteStore store, IFavoriteAccess access, IEditionCatalog catalog,
            IOverrideStore overrides) =>
        {
            if (CurrentList(http, store, access) is not { } list)
                return NotSignedIn(http, access);
            var items = list.Items.Reverse().Select(i => FavoriteViews.ToDto(i, catalog, overrides)).ToArray();
            return Results.Ok(new { name = list.Name, items });
        });

        api.MapPut("/{slug}/{card:int}", async (string slug, int card, HttpContext http, IFavoriteStore store,
            IFavoriteAccess access, IEditionCatalog catalog, IOverrideStore overrides, TimeProvider time, CancellationToken ct) =>
        {
            if (CurrentList(http, store, access) is not { } list)
                return NotSignedIn(http, access);
            if (catalog.Find(slug) is not { } edition)
                return Error($"Die Edition \"{slug}\" gibt es nicht.", StatusCodes.Status404NotFound);
            if (edition.FindCard(card) is not { } found)
                return Error($"Die Karte {edition.Code}-{card:0000} gibt es nicht.", StatusCodes.Status404NotFound);

            var item = FavoriteViews.Snapshot(edition, found, overrides, time.GetUtcNow());
            switch (await store.AddAsync(list.Id, item, ct))
            {
                case AddFavoriteOutcome.NoList:
                    return NotSignedIn(http, access);
                case AddFavoriteOutcome.Full:
                    return Error($"Mehr als {JsonFileFavoriteStore.MaxItems} Favoriten gehen nicht. Bitte erst welche entfernen.",
                        StatusCodes.Status409Conflict);
                case AddFavoriteOutcome.Exists:
                    item = store.Find(list.Id)!.Items.First(i => i.Card == card
                        && string.Equals(i.Edition, edition.Slug, StringComparison.OrdinalIgnoreCase));
                    break;
            }
            return Results.Ok(FavoriteViews.ToDto(item, catalog, overrides));
        });

        // Auch für Karten, die es im Katalog nicht mehr gibt (Momentaufnahme, SPEC 19.3).
        api.MapDelete("/{slug}/{card:int}", async (string slug, int card, HttpContext http, IFavoriteStore store,
            IFavoriteAccess access, CancellationToken ct) =>
        {
            if (CurrentList(http, store, access) is not { } list || !await store.RemoveAsync(list.Id, slug, card, ct))
                return NotSignedIn(http, access);
            return Results.NoContent();
        });

        api.MapDelete("/", async ([FromBody] FavoriteDeleteRequest? body, HttpContext http, IFavoriteStore store,
            IFavoriteAccess access, [FromKeyedServices(IpLimiterKey)] IPinAttemptLimiter ipLimiter, CancellationToken ct) =>
        {
            if (CurrentList(http, store, access) is not { } list)
                return NotSignedIn(http, access);
            var client = http.Connection.RemoteIpAddress;
            if (ipLimiter.Blocked(client) is { } left)
                return TooMany(http, left, "Zu viele falsche PINs");
            if (FavoritePin.Normalize(body?.Pin) is not { } pin || !FavoritePin.Verify(list, pin))
            {
                ipLimiter.Failed(client);
                return Error("PIN falsch.", StatusCodes.Status401Unauthorized);
            }

            await store.DeleteAsync(list.Id, ct);
            access.ClearCookie(http);
            return Results.NoContent();
        });

        return app;
    }

    private static FavoriteList? CurrentList(HttpContext http, IFavoriteStore store, IFavoriteAccess access) =>
        access.ListId(http) is { } id ? store.Find(id) : null;

    private static IResult NotSignedIn(HttpContext http, IFavoriteAccess access)
    {
        access.ClearCookie(http);
        return Error("Bitte bei den Favoriten anmelden.", StatusCodes.Status401Unauthorized);
    }

    private static IResult TooMany(HttpContext http, TimeSpan left, string reason)
    {
        var minutes = (int)Math.Ceiling(left.TotalMinutes);
        http.Response.Headers.RetryAfter = ((int)Math.Ceiling(left.TotalSeconds)).ToString();
        var wait = minutes > 90 ? $"{(int)Math.Ceiling(left.TotalHours)} Stunden" : $"{minutes} {(minutes == 1 ? "Minute" : "Minuten")}";
        return Error($"{reason}. Bitte in {wait} erneut versuchen.", StatusCodes.Status429TooManyRequests);
    }

    private static IResult Error(string error, int status) => Results.Json(new { error }, statusCode: status);
}
