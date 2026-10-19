using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Ohrenzeuge.Web.Editions;
using Ohrenzeuge.Web.Favorites;
using Ohrenzeuge.Web.Overrides;

namespace Ohrenzeuge.Tests;

public sealed class FavoriteStoreTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);

    private readonly string _dir = Directory.CreateTempSubdirectory("ohrenzeuge-favorites-").FullName;

    private string FilePath => Path.Combine(_dir, JsonFileFavoriteStore.FileName);

    private JsonFileFavoriteStore CreateStore() =>
        new(FilePath, new ManualTimeProvider(Start), NullLogger<JsonFileFavoriteStore>.Instance);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static FavoriteItem Item(string edition, int card, string title = "Titel", string artist = "Band") =>
        new(edition, card, Start, title, artist, 1994, null, null, "Edition", "ED", "#123456", null, null, null);

    [Fact]
    public async Task Lists_SurviveRestart_WithoutPin()
    {
        string id;
        using (var store = CreateStore())
        {
            var created = await store.CreateAsync("Jan", "Kakadu7");
            id = created.List!.Id;
            Assert.Equal(AddFavoriteOutcome.Added, await store.AddAsync(id, Item("kino-serie", 42)));
        }

        using var reloaded = CreateStore();
        var list = reloaded.FindByName("JAN")!;
        Assert.Equal(id, list.Id);
        Assert.Equal(42, Assert.Single(list.Items).Card);
        Assert.True(FavoritePin.Verify(list, "Kakadu7"));
        Assert.False(FavoritePin.Verify(list, "kakadu7"));
        Assert.DoesNotContain("Kakadu7", File.ReadAllText(FilePath));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Fact]
    public async Task Create_SameNameOtherCase_IsTaken()
    {
        using var store = CreateStore();
        await store.CreateAsync("Jan", "1234");

        Assert.Equal(CreateFavoriteListOutcome.NameTaken, (await store.CreateAsync("jAN", "9999")).Outcome);
    }

    [Fact]
    public async Task Add_SameCardTwice_KeepsOne_OtherEditionCounts()
    {
        using var store = CreateStore();
        var id = (await store.CreateAsync("Jan", "1234")).List!.Id;

        await store.AddAsync(id, Item("kino-serie", 1));
        Assert.Equal(AddFavoriteOutcome.Exists, await store.AddAsync(id, Item("KINO-SERIE", 1)));
        Assert.Equal(AddFavoriteOutcome.Added, await store.AddAsync(id, Item("videospiele", 1)));
        Assert.Equal(AddFavoriteOutcome.NoList, await store.AddAsync("gibt-es-nicht", Item("kino-serie", 2)));

        Assert.Equal(2, store.Find(id)!.Items.Count);
    }

    [Fact]
    public async Task Remove_IsIdempotent_Delete_RemovesList()
    {
        using var store = CreateStore();
        var id = (await store.CreateAsync("Jan", "1234")).List!.Id;
        await store.AddAsync(id, Item("kino-serie", 1));

        Assert.True(await store.RemoveAsync(id, "kino-serie", 1));
        Assert.True(await store.RemoveAsync(id, "kino-serie", 1));
        Assert.Empty(store.Find(id)!.Items);

        Assert.True(await store.DeleteAsync(id));
        Assert.Null(store.Find(id));
        Assert.Null(store.FindByName("Jan"));
        Assert.False(await store.RemoveAsync(id, "kino-serie", 1));
    }

    [Fact]
    public void BrokenFile_IsSetAside()
    {
        File.WriteAllText(FilePath, "{ kein json");

        using var store = CreateStore();

        Assert.Null(store.FindByName("Jan"));
        Assert.Single(Directory.GetFiles(_dir, "favorites.kaputt-*.json"));
    }

    [Fact]
    public void Pin_IsTrimmedAndLimited()
    {
        Assert.Equal("1234", FavoritePin.Normalize(" 1234 "));
        Assert.Null(FavoritePin.Normalize("123"));
        Assert.Null(FavoritePin.Normalize("1234567890123"));
        Assert.Null(FavoritePin.Normalize(null));
    }

    [Fact]
    public void ToDto_CurrentCard_UsesCurrentDataAndLinks()
    {
        var card = new Card(7, "Song", "Band", 1990, "Werk", "Film", 1991, false, "555", YearFromWork: true,
            YouTubeId: "dQw4w9WgXcQ", SpotifyId: "4uLU6hMCjMI75M1A2tKUQC");
        var catalog = new FixedCatalog(new Edition("demo", "DE", "Demo neu", null, "#000000", [card]));
        // Gemerkt, bevor die Karte Links hatte; Groß/klein und Leerzeichen zählen nicht.
        var item = Item("demo", 7, " song", "BAND ");

        var dto = FavoriteViews.ToDto(item, catalog, new EmptyOverrides());

        Assert.True(dto.Current);
        Assert.Equal(("Song", 1991, "Demo neu", "Werk"), (dto.Title, dto.Year, dto.EditionName, dto.Work));
        Assert.Equal("https://music.apple.com/de/song/555", dto.AppleMusicUrl);
        Assert.Equal("https://www.youtube.com/watch?v=dQw4w9WgXcQ", dto.YouTubeUrl);
        Assert.Equal("https://open.spotify.com/track/4uLU6hMCjMI75M1A2tKUQC", dto.SpotifyUrl);
        Assert.Equal(Start, dto.Added);
    }

    [Fact]
    public void ToDto_RenumberedOrMissing_ShowsSnapshot()
    {
        var catalog = new FixedCatalog(new Edition("demo", "DE", "Demo", null, "#000000",
            [new Card(7, "Anderer Song", "Band", 1990, null, null, null, false, "555")]));
        var item = Item("demo", 7) with { AppleId = "111" };

        var renumbered = FavoriteViews.ToDto(item, catalog, new EmptyOverrides());
        var gone = FavoriteViews.ToDto(item with { Edition = "weg" }, catalog, new EmptyOverrides());

        Assert.False(renumbered.Current);
        Assert.Equal(("Titel", "https://music.apple.com/de/song/111"), (renumbered.Title, renumbered.AppleMusicUrl));
        Assert.Null(renumbered.YouTubeUrl);
        Assert.Null(renumbered.SpotifyUrl);
        Assert.False(gone.Current);
        Assert.Equal("Edition", gone.EditionName);
    }

    [Fact]
    public void Limiter_StringKeys_AndOwnWindow()
    {
        var time = new ManualTimeProvider(Start);
        var limiter = new PinAttemptLimiter(time, 2, TimeSpan.FromDays(1));

        limiter.Failed("jan");
        Assert.Null(limiter.Blocked("jan"));
        limiter.Failed("jan");
        Assert.NotNull(limiter.Blocked("jan"));
        Assert.Null(limiter.Blocked("ben"));

        time.Now += TimeSpan.FromHours(23);
        Assert.NotNull(limiter.Blocked("jan"));
        time.Now += TimeSpan.FromHours(2);
        Assert.Null(limiter.Blocked("jan"));
    }

    private sealed class FixedCatalog(params Edition[] editions) : IEditionCatalog
    {
        public IReadOnlyList<Edition> Editions => editions;

        public Edition? Find(string slug) => editions.FirstOrDefault(e => string.Equals(e.Slug, slug, StringComparison.OrdinalIgnoreCase));
    }

    private sealed class EmptyOverrides : IOverrideStore
    {
        public IReadOnlyDictionary<int, AppleIdOverride> GetForEdition(string slug) => new Dictionary<int, AppleIdOverride>();

        public Task<SetOverrideResult> SetAsync(string slug, int card, AppleIdOverride value, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> RemoveAsync(string slug, int card, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
