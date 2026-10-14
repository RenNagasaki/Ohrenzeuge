using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Ohrenzeuge.Web.Editions;
using Ohrenzeuge.Web.Overrides;

namespace Ohrenzeuge.Tests;

public sealed class OverrideStoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("ohrenzeuge-overrides-").FullName;

    private string FilePath => Path.Combine(_dir, "sub", JsonFileOverrideStore.FileName);

    private JsonFileOverrideStore CreateStore() => new(FilePath, NullLogger<JsonFileOverrideStore>.Instance);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void MissingFile_IsCreated()
    {
        using var store = CreateStore();

        Assert.True(File.Exists(FilePath));
        Assert.Empty(store.GetForEdition("kino-serie"));
    }

    [Fact]
    public async Task Set_PersistsInSpecFormat()
    {
        using (var store = CreateStore())
            await store.SetAsync("kino-serie", 42, new("1234567", AppleIdSource.Manual));

        using var json = JsonDocument.Parse(File.ReadAllText(FilePath));
        var entry = json.RootElement.GetProperty("kino-serie").GetProperty("42");
        Assert.Equal("1234567", entry.GetProperty("appleId").GetString());
        Assert.Equal("manual", entry.GetProperty("source").GetString());
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(FilePath)!, "*.tmp"));
    }

    [Fact]
    public async Task Set_SurvivesRestart()
    {
        using (var store = CreateStore())
        {
            await store.SetAsync("kino-serie", 42, new("111", AppleIdSource.Auto));
            await store.SetAsync("test-edition", 42, new("222", AppleIdSource.Manual));
        }

        using var reopened = CreateStore();
        Assert.Equal(new AppleIdOverride("111", AppleIdSource.Auto), reopened.GetForEdition("kino-serie")[42]);
        Assert.Equal(new AppleIdOverride("222", AppleIdSource.Manual), reopened.GetForEdition("test-edition")[42]);
    }

    [Fact]
    public async Task SameCardNumber_IsSeparatePerEdition()
    {
        using var store = CreateStore();
        await store.SetAsync("kino-serie", 1, new("111", AppleIdSource.Manual));

        Assert.Empty(store.GetForEdition("test-edition"));
    }

    [Fact]
    public async Task Auto_NeverReplacesManual()
    {
        using var store = CreateStore();
        await store.SetAsync("kino-serie", 7, new("manual-id", AppleIdSource.Manual));

        var result = await store.SetAsync("kino-serie", 7, new("auto-id", AppleIdSource.Auto));

        Assert.Equal(SetOverrideOutcome.KeptManual, result.Outcome);
        Assert.Equal("manual-id", result.Current.AppleId);
        Assert.Equal("manual-id", store.GetForEdition("kino-serie")[7].AppleId);
    }

    [Fact]
    public async Task Manual_ReplacesAutoAndManual()
    {
        using var store = CreateStore();
        await store.SetAsync("kino-serie", 7, new("auto-id", AppleIdSource.Auto));
        await store.SetAsync("kino-serie", 7, new("manual-1", AppleIdSource.Manual));
        var result = await store.SetAsync("kino-serie", 7, new("manual-2", AppleIdSource.Manual));

        Assert.Equal(SetOverrideOutcome.Saved, result.Outcome);
        Assert.Equal(new AppleIdOverride("manual-2", AppleIdSource.Manual), store.GetForEdition("kino-serie")[7]);
    }

    [Fact]
    public async Task Auto_ReplacesAuto()
    {
        using var store = CreateStore();
        await store.SetAsync("kino-serie", 7, new("auto-1", AppleIdSource.Auto));
        await store.SetAsync("kino-serie", 7, new("auto-2", AppleIdSource.Auto));

        Assert.Equal("auto-2", store.GetForEdition("kino-serie")[7].AppleId);
    }

    [Fact]
    public async Task Remove_DeletesEntryAndPersists()
    {
        using (var store = CreateStore())
        {
            await store.SetAsync("kino-serie", 7, new("111", AppleIdSource.Manual));
            Assert.True(await store.RemoveAsync("kino-serie", 7));
            Assert.False(await store.RemoveAsync("kino-serie", 7));
        }

        using var reopened = CreateStore();
        Assert.Empty(reopened.GetForEdition("kino-serie"));
    }

    [Fact]
    public async Task ConcurrentWrites_AllArrive()
    {
        using (var store = CreateStore())
            await Task.WhenAll(Enumerable.Range(1, 50).Select(n =>
                Task.Run(() => store.SetAsync("kino-serie", n, new($"id-{n}", AppleIdSource.Auto)))));

        using var reopened = CreateStore();
        Assert.Equal(50, reopened.GetForEdition("kino-serie").Count);
    }

    [Fact]
    public void CorruptFile_IsMovedAsideAndStoreStartsEmpty()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, "{ kaputt");

        using var store = CreateStore();

        Assert.Empty(store.GetForEdition("kino-serie"));
        var backup = Assert.Single(Directory.GetFiles(Path.GetDirectoryName(FilePath)!, "overrides.kaputt-*.json"));
        Assert.Equal("{ kaputt", File.ReadAllText(backup));
    }

    [Fact]
    public void HandEditedFile_SkipsInvalidEntries()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, """
            { "kino-serie": { "1": { "appleId": "111", "source": "manual" }, "2": { "appleId": "" }, "3": null } }
            """);

        using var store = CreateStore();

        var cards = store.GetForEdition("KINO-SERIE");
        Assert.Equal([1], cards.Keys);
    }

    [Theory]
    [InlineData(null, null, null, null)]                // nichts hinterlegt
    [InlineData("ed", null, "ed", null)]                // nur die Edition
    [InlineData(null, "auto", "stored", "auto")]
    [InlineData(null, "manual", "stored", "manual")]
    [InlineData("ed", "auto", "ed", null)]              // feste ID der Edition schlägt Suchtreffer
    [InlineData("ed", "manual", "stored", "manual")]    // manuelle Korrektur schlägt alles
    public void EffectiveAppleId_Precedence(string? editionId, string? storedSource, string? expectedId, string? expectedSource)
    {
        var card = new Card(1, "T", "A", 2000, null, null, null, false, editionId);
        AppleIdOverride? stored = storedSource is null ? null
            : new("stored", storedSource == "manual" ? AppleIdSource.Manual : AppleIdSource.Auto);

        var effective = EffectiveAppleId.For(card, stored);

        Assert.Equal(expectedId, effective.AppleId);
        Assert.Equal(expectedSource, effective.Source);
    }
}
