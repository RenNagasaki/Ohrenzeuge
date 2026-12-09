using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;
using Ohrenzeuge.Web.Hosting;
using Ohrenzeuge.Web.Overrides;

namespace Ohrenzeuge.Tests;

public class TrustedProxiesTests
{
    [Fact]
    public void Apply_AddsNetworksAndAddresses_AndReportsInvalidEntries()
    {
        var options = new ForwardedHeadersOptions();

        var invalid = TrustedProxies.Apply(options, " 172.16.0.0/12; 10.1.2.3 ;fd00::/8;kein-netz;300.1.1.1;10.0.0.0/99");

        Assert.Equal(ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto, options.ForwardedHeaders);
        Assert.Null(options.ForwardLimit);
        Assert.Contains(options.KnownNetworks, n => n.Prefix.Equals(IPAddress.Parse("172.16.0.0")) && n.PrefixLength == 12);
        Assert.Contains(options.KnownNetworks, n => n.Prefix.Equals(IPAddress.Parse("fd00::")) && n.PrefixLength == 8);
        Assert.Contains(IPAddress.Parse("10.1.2.3"), options.KnownProxies);
        Assert.Equal(["kein-netz", "300.1.1.1", "10.0.0.0/99"], invalid);
    }

    [Fact]
    public void Apply_WithoutConfiguration_KeepsLoopbackOnly()
    {
        var options = new ForwardedHeadersOptions();

        Assert.Empty(TrustedProxies.Apply(options, null));
        Assert.Contains(IPAddress.IPv6Loopback, options.KnownProxies);
        Assert.Single(options.KnownNetworks);   // 127.0.0.0/8 (ASP.NET-Standard)
    }
}

public class StaticCachePolicyTests
{
    [Theory]
    [InlineData("/index.html", StaticCachePolicy.Revalidate)]
    [InlineData("/sw.js", StaticCachePolicy.Revalidate)]
    [InlineData("/manifest.webmanifest", StaticCachePolicy.Revalidate)]
    [InlineData("/app.js", StaticCachePolicy.Revalidate)]
    [InlineData("/style.css", StaticCachePolicy.Revalidate)]
    [InlineData("/icons/icon-192.png", StaticCachePolicy.Icons)]
    public void For_ReturnsPolicyByPath(string path, string expected) => Assert.Equal(expected, StaticCachePolicy.For(path));
}

public class HealthCheckCommandTests
{
    [Theory]
    [InlineData(null, "http://127.0.0.1:8080/healthz")]
    [InlineData("", "http://127.0.0.1:8080/healthz")]
    [InlineData("8080", "http://127.0.0.1:8080/healthz")]
    [InlineData("5000;5001", "http://127.0.0.1:5000/healthz")]
    [InlineData("kaputt", "http://127.0.0.1:8080/healthz")]
    public void HealthUrl_UsesFirstConfiguredPort(string? ports, string expected) =>
        Assert.Equal(expected, HealthCheckCommand.HealthUrl(ports).ToString());

    [Fact]
    public void IsRequested_OnlyWithArgument()
    {
        Assert.True(HealthCheckCommand.IsRequested(["--healthcheck"]));
        Assert.False(HealthCheckCommand.IsRequested(["--urls", "http://localhost:5080"]));
    }
}

public class PinAttemptLimiterTests
{
    private static readonly DateTimeOffset Start = new(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly IPAddress A = IPAddress.Parse("203.0.113.7");
    private static readonly IPAddress B = IPAddress.Parse("198.51.100.9");

    [Fact]
    public void BlocksAfterMaxFailures_PerAddress()
    {
        var limiter = new PinAttemptLimiter(new ManualTimeProvider(Start));

        for (var i = 0; i < PinAttemptLimiter.MaxFailures - 1; i++)
            limiter.Failed(A);
        Assert.Null(limiter.Blocked(A));

        limiter.Failed(A);
        Assert.Equal(PinAttemptLimiter.Window, limiter.Blocked(A));
        Assert.Null(limiter.Blocked(B));
    }

    [Fact]
    public void BlockEndsWithWindow()
    {
        var time = new ManualTimeProvider(Start);
        var limiter = new PinAttemptLimiter(time);
        for (var i = 0; i < PinAttemptLimiter.MaxFailures; i++)
            limiter.Failed(A);

        time.Now = Start + PinAttemptLimiter.Window - TimeSpan.FromMinutes(1);
        Assert.Equal(TimeSpan.FromMinutes(1), limiter.Blocked(A));

        time.Now = Start + PinAttemptLimiter.Window;
        Assert.Null(limiter.Blocked(A));
        limiter.Failed(A);   // neues Zeitfenster, zählt wieder ab 1
        Assert.Null(limiter.Blocked(A));
    }

    [Fact]
    public void SuccessResetsFailures()
    {
        var limiter = new PinAttemptLimiter(new ManualTimeProvider(Start));
        for (var i = 0; i < PinAttemptLimiter.MaxFailures - 1; i++)
            limiter.Failed(A);

        limiter.Succeeded(A);
        limiter.Failed(A);

        Assert.Null(limiter.Blocked(A));
    }
}

public class CacheHeaderTests(OhrenzeugeFactory factory) : IClassFixture<OhrenzeugeFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Theory]
    [InlineData("/", "no-cache")]
    [InlineData("/index.html", "no-cache")]
    [InlineData("/sw.js", "no-cache")]
    [InlineData("/manifest.webmanifest", "no-cache")]
    [InlineData("/app.js", "no-cache")]
    [InlineData("/style.css", "no-cache")]
    [InlineData("/icons/icon-192.png", "public, max-age=86400")]
    [InlineData("/c/kino-serie/42", "no-cache")]
    [InlineData("/healthz", "no-store")]
    [InlineData("/api/editions", "no-store")]
    [InlineData("/api/gibt-es-nicht", "no-store")]
    public async Task Responses_CarryCacheControl(string path, string expected)
    {
        var response = await _client.GetAsync(path);

        Assert.Equal(expected, response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task NoHttpsRedirectOrHsts()
    {
        var response = await _client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
    }
}

/// <summary>
/// PIN-geschützt, mit vertrautem Docker-Netz 172.16.0.0/12. Jede Anfrage kommt scheinbar von
/// <see cref="PeerAddress"/> (im TestServer gibt es sonst keine Absenderadresse).
/// </summary>
public sealed class BehindProxyFactory : OhrenzeugeFactory
{
    public static readonly IPAddress Proxy = IPAddress.Parse("172.18.0.5");

    public IPAddress PeerAddress { get; set; } = Proxy;

    protected override string AdminPin => PinProtectedFactory.Pin;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("App:TrustedProxies", "172.16.0.0/12");
        builder.ConfigureServices(s => s.AddSingleton<IStartupFilter>(new PeerFilter(this)));
    }

    private sealed class PeerFilter(BehindProxyFactory factory) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((HttpContext context, RequestDelegate n) =>
            {
                context.Connection.RemoteIpAddress = factory.PeerAddress;
                return n(context);
            });
            next(app);
        };
    }
}

public class ForwardedHeadersTests(BehindProxyFactory factory) : IClassFixture<BehindProxyFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    private Task<HttpResponseMessage> Put(int card, string pin, string forwardedFor)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/editions/kino-serie/cards/{card}/apple-id")
        {
            Content = JsonContent.Create(new { appleId = "1000000001", source = "manual" }),
        };
        request.Headers.Add(AdminPinFilter.HeaderName, pin);
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return _client.SendAsync(request);
    }

    private async Task<HttpStatusCode> PutWithWrongPin(int card, string forwardedFor) => (await Put(card, "0000", forwardedFor)).StatusCode;

    // Ein Test, weil die Sperren im Singleton der Fixture liegen und sich Tests sonst gegenseitig beeinflussten.
    [Fact]
    public async Task PinLock_FollowsForwardedClientAddress_OnlyFromTrustedProxy()
    {
        for (var i = 0; i < PinAttemptLimiter.MaxFailures; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, await PutWithWrongPin(301, "203.0.113.7"));

        var locked = await Put(301, PinProtectedFactory.Pin, "203.0.113.7");
        Assert.Equal(HttpStatusCode.TooManyRequests, locked.StatusCode);   // auch mit richtiger PIN
        Assert.NotNull(locked.Headers.RetryAfter);
        var error = (await locked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString();
        Assert.Equal("Zu viele falsche PINs. Bitte in 15 Minuten erneut versuchen.", error);

        // Ein anderer Besucher hinter demselben Proxy ist nicht gesperrt.
        Assert.Equal(HttpStatusCode.OK, (await Put(302, PinProtectedFactory.Pin, "198.51.100.9")).StatusCode);

        // Von einem fremden Absender zählt X-Forwarded-For nicht: Die Sperre trifft dessen eigene Adresse,
        // ein wechselnder gefälschter Header umgeht sie nicht.
        factory.PeerAddress = IPAddress.Parse("192.0.2.50");
        try
        {
            for (var i = 0; i < PinAttemptLimiter.MaxFailures; i++)
                await PutWithWrongPin(303, $"10.9.9.{i}");
            Assert.Equal(HttpStatusCode.TooManyRequests, await PutWithWrongPin(303, "10.9.9.99"));
        }
        finally
        {
            factory.PeerAddress = BehindProxyFactory.Proxy;
        }
    }
}
