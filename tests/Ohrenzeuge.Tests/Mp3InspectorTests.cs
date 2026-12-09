using Ohrenzeuge.Web.Audio;

namespace Ohrenzeuge.Tests;

public class Mp3InspectorTests
{
    private static Mp3Info Inspect(Mp3Builder builder) =>
        Mp3Inspector.Inspect(new MemoryStream(builder.Build())) ?? throw new Xunit.Sdk.XunitException("keine MP3 erkannt");

    [Fact]
    public void Cbr_DurationFromBitrate()
    {
        var info = Inspect(new Mp3Builder().Frames(1000));

        Assert.Equal(0, info.AudioStart);
        Assert.Equal(1000 * Mp3Builder.FrameLength, info.AudioLength);
        Assert.Equal(1000L * Mp3Builder.FrameLength * 8 * 1000 / 128000, info.DurationMs);   // 26.062 ms
    }

    [Fact]
    public void Xing_DurationFromFrameCount()
    {
        var info = Inspect(new Mp3Builder().Frames(1000).WithXing());

        Assert.Equal(1000 * 1152 * 1000 / 44100, info.DurationMs);   // 26.122 ms
    }

    [Fact]
    public void AllTags_AreOutsideTheAudioRange()
    {
        var builder = new Mp3Builder()
            .Text("TIT2", "Geheimer Titel").Text("TALB", "Ein Album").Text("TYER", "1994").Picture(Mp3Builder.Jpeg)
            .Ape("Geheimer Titel").Id3v1("Geheimer Titel");
        var file = builder.Build();

        var info = Mp3Inspector.Inspect(new MemoryStream(file))!;

        Assert.Equal(builder.Id3v2Bytes().Length, info.AudioStart);
        Assert.Equal(builder.AudioBytes(), file.AsSpan((int)info.AudioStart, (int)info.AudioLength).ToArray());
        Assert.Equal("Ein Album", info.Album);
        Assert.Equal(1994, info.ReleaseYear);
        Assert.True(info.HasPicture);
    }

    [Fact]
    public void Id3v24_Utf8AndRecordingDate()
    {
        var info = Inspect(new Mp3Builder().Id3v24().Text("TALB", "Bärenmarke").Text("TDRC", "2003-05-01"));

        Assert.Equal("Bärenmarke", info.Album);
        Assert.Equal(2003, info.ReleaseYear);
        Assert.False(info.HasPicture);
    }

    [Fact]
    public void Id3v1_FillsMissingFields()
    {
        var info = Inspect(new Mp3Builder().Text("TALB", "Aus v2").Id3v1("Titel", album: "Aus v1", year: "1987"));

        Assert.Equal("Aus v2", info.Album);
        Assert.Equal(1987, info.ReleaseYear);
    }

    [Fact]
    public void NoTags_NoDetails()
    {
        var info = Inspect(new Mp3Builder());

        Assert.Null(info.Album);
        Assert.Null(info.ReleaseYear);
        Assert.False(info.HasPicture);
    }

    [Fact]
    public void NotAnMp3_ReturnsNull()
    {
        Assert.Null(Mp3Inspector.Inspect(new MemoryStream("kein mp3, nur Text"u8.ToArray())));
        Assert.Null(Mp3Inspector.Inspect(new MemoryStream([])));
    }

    [Fact]
    public void ExtractPicture_PrefersFrontCover()
    {
        var file = new Mp3Builder().Picture(Mp3Builder.Png, type: 0).Picture(Mp3Builder.Jpeg, type: 3).Build();

        var picture = Mp3Inspector.ExtractPicture(new MemoryStream(file))!;

        Assert.Equal(Mp3Builder.Jpeg, picture.Data);
        Assert.Equal("image/jpeg", picture.ContentType);
        Assert.Equal(".jpg", picture.Extension);
    }

    [Fact]
    public void ExtractPicture_FallsBackToFirstImage()
    {
        var picture = Mp3Inspector.ExtractPicture(new MemoryStream(new Mp3Builder().Picture(Mp3Builder.Png, type: 0).Build()))!;

        Assert.Equal("image/png", picture.ContentType);
        Assert.Null(Mp3Inspector.ExtractPicture(new MemoryStream(new Mp3Builder().Build())));
    }
}
