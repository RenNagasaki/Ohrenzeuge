using System.Buffers.Binary;
using System.Text;

namespace Ohrenzeuge.Tests;

/// <summary>
/// Baut kleine MP3-Dateien für die Tests: MPEG-1 Layer III, 128 kbit/s, 44,1 kHz (Frames zu 417 Byte, Inhalt Nullen),
/// wahlweise mit Xing-Kopf, ID3v2.3/2.4 (Text und Bild), APEv2 und ID3v1.
/// </summary>
public sealed class Mp3Builder
{
    public const int FrameLength = 417;
    public static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];
    public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 5, 6, 7, 8];

    private readonly List<(string Id, byte[] Data)> _frames = [];
    private int _major = 3;
    private int _frameCount = 100;
    private bool _xing;
    private string? _v1Title, _v1Album, _v1Year;
    private string? _apeTitle;

    public Mp3Builder Frames(int count) { _frameCount = count; return this; }

    public Mp3Builder WithXing() { _xing = true; return this; }

    public Mp3Builder Id3v24() { _major = 4; return this; }

    /// <summary>Textframe; v2.3 als UTF-16 mit BOM, v2.4 als UTF-8.</summary>
    public Mp3Builder Text(string id, string value) { _frames.Add((id, null!)); _texts[_frames.Count - 1] = value; return this; }

    private readonly Dictionary<int, string> _texts = [];

    public Mp3Builder Picture(byte[] image, byte type = 3)
    {
        var data = new List<byte> { 0 };
        data.AddRange(Encoding.Latin1.GetBytes("image/jpeg"));
        data.Add(0);
        data.Add(type);
        data.AddRange(Encoding.Latin1.GetBytes("Beschreibung"));
        data.Add(0);
        data.AddRange(image);
        _frames.Add(("APIC", data.ToArray()));
        return this;
    }

    public Mp3Builder Id3v1(string title, string? album = null, string? year = null)
    {
        _v1Title = title; _v1Album = album; _v1Year = year;
        return this;
    }

    public Mp3Builder Ape(string title) { _apeTitle = title; return this; }

    /// <summary>Nur die MPEG-Daten, so wie der Server sie ausliefern soll.</summary>
    public byte[] AudioBytes()
    {
        var audio = new byte[_frameCount * FrameLength];
        for (var i = 0; i < _frameCount; i++)
        {
            var at = i * FrameLength;
            audio[at] = 0xFF; audio[at + 1] = 0xFB; audio[at + 2] = 0x90; audio[at + 3] = 0x00;
        }
        if (_xing)
        {
            Encoding.ASCII.GetBytes("Xing").CopyTo(audio, 4 + 32);
            BinaryPrimitives.WriteUInt32BigEndian(audio.AsSpan(4 + 32 + 4), 1);
            BinaryPrimitives.WriteUInt32BigEndian(audio.AsSpan(4 + 32 + 8), (uint)_frameCount);
        }
        return audio;
    }

    public byte[] Id3v2Bytes()
    {
        if (_frames.Count == 0) return [];
        var body = new List<byte>();
        for (var i = 0; i < _frames.Count; i++)
        {
            var (id, data) = _frames[i];
            if (_texts.TryGetValue(i, out var text))
                data = _major == 4
                    ? [3, .. Encoding.UTF8.GetBytes(text)]
                    : [1, 0xFF, 0xFE, .. Encoding.Unicode.GetBytes(text)];
            body.AddRange(Encoding.ASCII.GetBytes(id));
            body.AddRange(_major == 4 ? SyncSafe(data.Length) : BigEndian(data.Length));
            body.AddRange([0, 0]);
            body.AddRange(data);
        }
        body.AddRange(new byte[16]);   // Auffüllung
        return [(byte)'I', (byte)'D', (byte)'3', (byte)_major, 0, 0, .. SyncSafe(body.Count), .. body];
    }

    public byte[] Build()
    {
        var file = new List<byte>(Id3v2Bytes());
        file.AddRange(AudioBytes());

        if (_apeTitle is not null)
        {
            var value = Encoding.UTF8.GetBytes(_apeTitle);
            var item = new List<byte>();
            item.AddRange(LittleEndian(value.Length));
            item.AddRange(LittleEndian(0));
            item.AddRange(Encoding.ASCII.GetBytes("Title"));
            item.Add(0);
            item.AddRange(value);
            file.AddRange(item);
            file.AddRange(Encoding.ASCII.GetBytes("APETAGEX"));
            file.AddRange(LittleEndian(2000));
            file.AddRange(LittleEndian(item.Count + 32));
            file.AddRange(LittleEndian(1));
            file.AddRange(LittleEndian(0));
            file.AddRange(new byte[8]);
        }

        if (_v1Title is not null)
        {
            var tag = new byte[128];
            Encoding.ASCII.GetBytes("TAG").CopyTo(tag, 0);
            Encoding.Latin1.GetBytes(_v1Title).CopyTo(tag, 3);
            if (_v1Album is not null) Encoding.Latin1.GetBytes(_v1Album).CopyTo(tag, 63);
            if (_v1Year is not null) Encoding.Latin1.GetBytes(_v1Year).CopyTo(tag, 93);
            file.AddRange(tag);
        }

        return file.ToArray();
    }

    public string WriteTo(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Build());
        return path;
    }

    private static byte[] SyncSafe(int v) => [(byte)(v >> 21 & 0x7F), (byte)(v >> 14 & 0x7F), (byte)(v >> 7 & 0x7F), (byte)(v & 0x7F)];

    private static byte[] BigEndian(int v) { var b = new byte[4]; BinaryPrimitives.WriteInt32BigEndian(b, v); return b; }

    private static byte[] LittleEndian(int v) { var b = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(b, v); return b; }
}
