using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Configuration;
using Ohrenzeuge.Web.MusicKit;

namespace Ohrenzeuge.Tests;

public sealed class MusicKitTokenTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 10, 14, 12, 0, 0, TimeSpan.Zero);

    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly string _tempDir = Directory.CreateTempSubdirectory("ohrenzeuge-tests-").FullName;

    public void Dispose()
    {
        _key.Dispose();
        Directory.Delete(_tempDir, recursive: true);
    }

    private string WriteP8() => WriteFile("AuthKey_TEST.p8", _key.ExportPkcs8PrivateKeyPem());

    private string WriteFile(string name, string content)
    {
        var path = Path.Combine(_tempDir, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static (JsonElement Header, JsonElement Payload) Decode(string token)
    {
        var parts = token.Split('.');
        Assert.Equal(3, parts.Length);
        return (JsonDocument.Parse(FromBase64Url(parts[0])).RootElement, JsonDocument.Parse(FromBase64Url(parts[1])).RootElement);
    }

    private static byte[] FromBase64Url(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }

    private bool SignatureIsValid(string token)
    {
        var lastDot = token.LastIndexOf('.');
        return _key.VerifyData(
            Encoding.ASCII.GetBytes(token[..lastDot]), FromBase64Url(token[(lastDot + 1)..]), HashAlgorithmName.SHA256);
    }

    private MusicKitTokenService CreateService(
        TimeProvider time, string? keyPath, string teamId = "TEAM123456", string keyId = "KEY1234567",
        string origins = "https://ohrenzeuge.example.de; http://localhost:5080/")
    {
        var mk = new MusicKitOptions { TeamId = teamId, KeyId = keyId, PrivateKeyPath = keyPath, TokenLifetimeDays = 7 };
        var app = new AppOptions { AllowedOrigins = origins };
        return new MusicKitTokenService(
            Options.Create(mk), Options.Create(app), new TestHostEnvironment(_tempDir), time,
            NullLogger<MusicKitTokenService>.Instance);
    }

    [Fact]
    public void Signer_CreatesValidEs256Jwt()
    {
        var token = MusicKitTokenSigner.CreateToken(
            _key, "TEAM123456", "KEY1234567", ["https://a.example", "http://localhost:5080"], Start, TimeSpan.FromDays(7));

        var (header, payload) = Decode(token);
        Assert.Equal("ES256", header.GetProperty("alg").GetString());
        Assert.Equal("KEY1234567", header.GetProperty("kid").GetString());
        Assert.Equal("TEAM123456", payload.GetProperty("iss").GetString());
        Assert.Equal(Start.ToUnixTimeSeconds(), payload.GetProperty("iat").GetInt64());
        Assert.Equal(Start.AddDays(7).ToUnixTimeSeconds(), payload.GetProperty("exp").GetInt64());
        Assert.Equal(["https://a.example", "http://localhost:5080"],
            payload.GetProperty("origin").EnumerateArray().Select(o => o.GetString()));
        Assert.True(SignatureIsValid(token));
    }

    [Fact]
    public void Signer_CapsLifetimeAtAppleMaximum()
    {
        var token = MusicKitTokenSigner.CreateToken(_key, "T", "K", [], Start, TimeSpan.FromDays(400));

        var (_, payload) = Decode(token);
        Assert.Equal(Start.ToUnixTimeSeconds() + MusicKitTokenSigner.MaxLifetimeSeconds, payload.GetProperty("exp").GetInt64());
        Assert.False(payload.TryGetProperty("origin", out _));
    }

    [Fact]
    public void Signer_ImportsP8Pem()
    {
        using var imported = MusicKitTokenSigner.ImportPrivateKey(_key.ExportPkcs8PrivateKeyPem());
        var token = MusicKitTokenSigner.CreateToken(imported, "T", "K", [], Start, TimeSpan.FromDays(1));

        Assert.True(SignatureIsValid(token));
    }

    [Fact]
    public void Service_SignsTokenWithConfiguredOrigins()
    {
        var service = CreateService(new ManualTimeProvider(Start), WriteP8());

        var result = service.GetToken();

        Assert.Null(result.Error);
        Assert.NotNull(result.Token);
        Assert.Equal(Start.AddDays(7), result.Token.ExpiresAt);
        Assert.True(SignatureIsValid(result.Token.Token));
        var (_, payload) = Decode(result.Token.Token);
        Assert.Equal(["https://ohrenzeuge.example.de", "http://localhost:5080"],
            payload.GetProperty("origin").EnumerateArray().Select(o => o.GetString()));
    }

    [Fact]
    public void Service_CachesTokenUntilLessThan24HoursRemain()
    {
        var time = new ManualTimeProvider(Start);
        var service = CreateService(time, WriteP8());

        var first = service.GetToken().Token!;
        time.Now = Start.AddDays(5);
        Assert.Same(first, service.GetToken().Token);

        time.Now = Start.AddDays(6).AddMinutes(1);   // weniger als 24 h Restlaufzeit
        var renewed = service.GetToken().Token!;
        Assert.NotSame(first, renewed);
        Assert.Equal(time.Now.AddDays(7), renewed.ExpiresAt);
    }

    [Theory]
    [InlineData("", "KEY1234567")]
    [InlineData("TEAM123456", "")]
    public void Service_ReportsMissingConfiguration(string teamId, string keyId)
    {
        var service = CreateService(new ManualTimeProvider(Start), WriteP8(), teamId, keyId);

        var result = service.GetToken();

        Assert.Null(result.Token);
        Assert.Contains("nicht eingerichtet", result.Error);
    }

    [Fact]
    public void Service_ReportsMissingKeyPath()
    {
        var result = CreateService(new ManualTimeProvider(Start), keyPath: null).GetToken();

        Assert.Contains("nicht eingerichtet", result.Error);
    }

    [Fact]
    public void Service_ReportsMissingKeyFile()
    {
        var result = CreateService(new ManualTimeProvider(Start), "fehlt.p8").GetToken();

        Assert.Null(result.Token);
        Assert.Contains("nicht gefunden", result.Error);
    }

    [Fact]
    public void Service_ReportsInvalidKeyFile()
    {
        var path = WriteFile("kaputt.p8", "-----BEGIN PRIVATE KEY-----\nkeinSchluessel\n-----END PRIVATE KEY-----\n");

        var result = CreateService(new ManualTimeProvider(Start), path).GetToken();

        Assert.Null(result.Token);
        Assert.Contains("ungültig", result.Error);
    }

    [Fact]
    public void Service_ResolvesRelativeKeyPathFromContentRoot()
    {
        WriteP8();

        var result = CreateService(new ManualTimeProvider(Start), "AuthKey_TEST.p8").GetToken();

        Assert.Null(result.Error);
    }

    private sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class TestHostEnvironment(string contentRoot) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Ohrenzeuge.Tests";
        public string ContentRootPath { get; set; } = contentRoot;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
