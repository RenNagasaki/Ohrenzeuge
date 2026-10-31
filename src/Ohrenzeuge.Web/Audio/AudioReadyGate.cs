using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Configuration;

namespace Ohrenzeuge.Web.Audio;

/// <summary>
/// Hält Anfragen an <c>/api</c> und <c>/hub</c> zurück, bis <see cref="IAudioLibrary.Ready"/> fertig ist, sonst sähe
/// ein Gerät kurz nach dem Start Editionen ohne Musikdateien. Statische Dateien und <c>/healthz</c> laufen sofort.
/// Dauert es länger als <c>App:AudioScanWait</c>, gibt es 503 mit <c>Retry-After</c> und einer deutschen Meldung.
/// </summary>
public static class AudioReadyGate
{
    public const string Error = "Der Server liest gerade die Musikdateien ein. Bitte in ein paar Sekunden neu laden.";
    private const int RetryAfterSeconds = 10;

    public static IApplicationBuilder UseAudioReadyGate(this IApplicationBuilder app)
    {
        var library = app.ApplicationServices.GetRequiredService<IAudioLibrary>();
        var wait = app.ApplicationServices.GetRequiredService<IOptions<AppOptions>>().Value.AudioScanWait;
        return app.Use(async (context, next) =>
        {
            if (!library.Ready.IsCompleted &&
                (context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/hub")))
            {
                try
                {
                    await library.Ready.WaitAsync(wait, context.RequestAborted);
                }
                catch (TimeoutException)
                {
                    context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                    context.Response.Headers.RetryAfter = RetryAfterSeconds.ToString();
                    await context.Response.WriteAsJsonAsync(new { error = Error });
                    return;
                }
                catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
                {
                    return;
                }
            }
            await next();
        });
    }
}
