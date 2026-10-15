namespace Ohrenzeuge.Tests;

/// <summary>Uhr, die nur weiterläuft, wenn der Test <see cref="Now"/> setzt.</summary>
internal sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}
