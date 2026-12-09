namespace Ohrenzeuge.Web.Hosting;

/// <summary>
/// <c>dotnet Ohrenzeuge.Web.dll --healthcheck</c> fragt /healthz der laufenden Instanz ab und endet mit 0 oder 1.
/// Für den Docker-HEALTHCHECK: Das ASP.NET-Image hat weder curl noch wget.
/// </summary>
public static class HealthCheckCommand
{
    public const string Argument = "--healthcheck";

    public static bool IsRequested(string[] args) => args.Contains(Argument, StringComparer.OrdinalIgnoreCase);

    public static async Task<int> RunAsync()
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
            using var response = await client.GetAsync(HealthUrl(Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS")));
            return response.IsSuccessStatusCode ? 0 : 1;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"healthcheck: {e.Message}");
            return 1;
        }
    }

    /// <summary>Erster Port aus ASPNETCORE_HTTP_PORTS (im .NET-Image 8080), sonst 8080.</summary>
    public static Uri HealthUrl(string? httpPorts)
    {
        var first = (httpPorts ?? "").Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        var port = int.TryParse(first, out var p) && p is > 0 and < 65536 ? p : 8080;
        return new Uri($"http://127.0.0.1:{port}/healthz");
    }
}
