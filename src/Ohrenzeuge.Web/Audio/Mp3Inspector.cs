using System.Buffers.Binary;
using System.Text;

namespace Ohrenzeuge.Web.Audio;

/// <summary>
/// Was der Server über eine MP3 wissen muss (SPEC 18.5, 18.7): wo die MPEG-Daten liegen (ohne Tags davor und
/// dahinter), wie lang der Song ist, Album und Jahr aus den Tags und ob ein Bild eingebettet ist.
/// </summary>
public sealed record Mp3Info(long AudioStart, long AudioLength, int DurationMs, string? Album, int? ReleaseYear, bool HasPicture);

/// <summary>Ein aus den Tags gelesenes Bild; nur JPEG und PNG (am Inhalt erkannt, nicht am MIME-Feld).</summary>
public sealed record Mp3Picture(byte[] Data, string ContentType, string Extension);

/// <summary>
/// Liest ID3v2 (2.2–2.4) am Anfang, APEv2 und ID3v1 am Ende und den ersten MPEG-Frame (Xing/Info, VBRI oder
/// Bitrate für die Dauer). Ohne Fremdbibliothek, damit das Image ohne ffmpeg auskommt. Bildinhalte werden beim
/// Einlesen übersprungen, nur <see cref="ExtractPicture(Stream)"/> liest sie.
/// </summary>
public static class Mp3Inspector
{
    /// <summary>So weit nach dem Ende der Tags wird nach dem ersten MPEG-Frame gesucht.</summary>
    private const int FrameSearchLimit = 64 * 1024;

    public static Mp3Info? Inspect(string path)
    {
        using var stream = File.OpenRead(path);
        return Inspect(stream);
    }

    /// <summary><c>null</c>, wenn keine MPEG-Daten gefunden werden (keine MP3 oder kaputt).</summary>
    public static Mp3Info? Inspect(Stream stream)
    {
        var tags = new TagData();
        var tagEnd = ReadId3v2(stream, tags, wantPicture: false);
        var audioEnd = TrailingTagsStart(stream, tagEnd, tags);

        if (FindFrame(stream, tagEnd, audioEnd) is not { } frame)
            return null;

        var length = audioEnd - frame.Offset;
        var durationMs = frame.FrameCount is { } count
            ? (int)(count * (long)frame.SamplesPerFrame * 1000 / frame.SampleRate)
            : (int)(length * 8 * 1000 / frame.Bitrate);
        return new Mp3Info(frame.Offset, length, durationMs, tags.Album, tags.Year, tags.HasPicture);
    }

    public static Mp3Picture? ExtractPicture(string path)
    {
        using var stream = File.OpenRead(path);
        return ExtractPicture(stream);
    }

    /// <summary>Das Vorderseiten-Bild (ID3 „Front Cover“), sonst das erste brauchbare.</summary>
    public static Mp3Picture? ExtractPicture(Stream stream)
    {
        var tags = new TagData();
        ReadId3v2(stream, tags, wantPicture: true);
        return tags.Picture;
    }

    // ---- ID3v2 ----

    private sealed class TagData
    {
        public string? Album;
        public int? Year;
        public bool HasPicture;
        public Mp3Picture? Picture;
        public bool PictureIsFront;
    }

    /// <summary>Liest alle ID3v2-Tags am Dateianfang und liefert die Stelle dahinter.</summary>
    private static long ReadId3v2(Stream stream, TagData tags, bool wantPicture)
    {
        long position = 0;
        Span<byte> header = stackalloc byte[10];
        while (true)
        {
            stream.Position = position;
            if (!TryRead(stream, header) || header[0] != 'I' || header[1] != 'D' || header[2] != '3')
                return position;
            if (!TrySyncSafe(header[6..10], out var size))
                return position;

            var major = header[3];
            var flags = header[5];
            if (major is >= 2 and <= 4)
                ReadFrames(stream, major, flags, position + 10, size, tags, wantPicture);

            var footer = major == 4 && (flags & 0x10) != 0 ? 10 : 0;
            position = Math.Min(position + 10 + size + footer, stream.Length);
        }
    }

    private static void ReadFrames(Stream file, byte major, byte flags, long bodyStart, int size, TagData tags, bool wantPicture)
    {
        // Ganzes Tag „unsynchronisiert“ (v2.2/v2.3): erst zurückwandeln, dann lesen. In v2.4 gilt das je Frame.
        var tagUnsync = (flags & 0x80) != 0;
        Stream body = file;
        long position = bodyStart, limit = bodyStart + size;
        if (tagUnsync && major < 4)
        {
            file.Position = bodyStart;
            var raw = new byte[Math.Min(size, file.Length - bodyStart)];
            file.ReadExactly(raw);
            body = new MemoryStream(RemoveUnsync(raw));
            position = 0;
            limit = body.Length;
        }

        Span<byte> buffer = stackalloc byte[10];
        if ((flags & 0x40) != 0 && major >= 3)
        {
            body.Position = position;
            if (!TryRead(body, buffer[..4])) return;
            if (major == 4)
            {
                if (!TrySyncSafe(buffer[..4], out var extended)) return;
                position += extended;
            }
            else
            {
                position += 4 + BinaryPrimitives.ReadInt32BigEndian(buffer);
            }
        }

        var headerLength = major == 2 ? 6 : 10;
        while (position + headerLength <= limit)
        {
            body.Position = position;
            var header = buffer[..headerLength];
            if (!TryRead(body, header) || header[0] == 0)
                return;   // Ende oder Auffüllung

            string id;
            int frameSize;
            var frameFlags = 0;
            if (major == 2)
            {
                id = Encoding.ASCII.GetString(header[..3]);
                frameSize = header[3] << 16 | header[4] << 8 | header[5];
            }
            else
            {
                id = Encoding.ASCII.GetString(header[..4]);
                if (major == 4)
                {
                    if (!TrySyncSafe(header[4..8], out frameSize)) return;
                }
                else
                {
                    frameSize = BinaryPrimitives.ReadInt32BigEndian(header[4..8]);
                }
                frameFlags = header[8] << 8 | header[9];
            }

            var dataStart = position + headerLength;
            if (frameSize <= 0 || dataStart + frameSize > limit)
                return;
            position = dataStart + frameSize;

            var isPicture = id is "APIC" or "PIC";
            var isText = id is "TALB" or "TAL" or "TDRC" or "TYER" or "TYE";
            if (isPicture) tags.HasPicture = true;
            if (!isText && !(isPicture && wantPicture)) continue;

            body.Position = dataStart;
            var data = new byte[frameSize];
            body.ReadExactly(data);
            if (FrameContent(data, major, frameFlags, tagUnsync) is not { } content) continue;

            if (isPicture) ReadPicture(content, id == "PIC", tags);
            else ReadText(id, content, tags);
        }
    }

    /// <summary>Frame-Inhalt nach den Frame-Flags; <c>null</c> bei Kompression oder Verschlüsselung.</summary>
    private static byte[]? FrameContent(byte[] data, byte major, int flags, bool tagUnsync)
    {
        switch (major)
        {
            case 4:
                if ((flags & 0x000C) != 0) return null;
                // Reihenfolge der Zusatzangaben: Gruppenkennung, dann Datenlänge.
                if ((flags & 0x0040) != 0) data = data.Length >= 1 ? data[1..] : [];
                if ((flags & 0x0001) != 0) data = data.Length >= 4 ? data[4..] : [];
                if ((flags & 0x0002) != 0 || tagUnsync) data = RemoveUnsync(data);
                return data;
            case 3:
                if ((flags & 0x00C0) != 0) return null;
                if ((flags & 0x0020) != 0) data = data.Length >= 1 ? data[1..] : [];
                return data;
            default:
                return data;
        }
    }

    private static void ReadText(string id, byte[] content, TagData tags)
    {
        var text = DecodeText(content);
        if (text is null) return;
        if (id is "TALB" or "TAL")
            tags.Album ??= text;
        else
            tags.Year ??= ParseYear(text);
    }

    private static void ReadPicture(byte[] c, bool v22, TagData tags)
    {
        if (c.Length < 4) return;
        var encoding = c[0];
        int index;
        if (v22)
        {
            index = 4;   // Kodierung, 3 Zeichen Format („JPG“), Bildtyp
        }
        else
        {
            index = Array.IndexOf(c, (byte)0, 1);   // MIME-Typ, Latin-1, mit Null beendet
            if (index < 0) return;
            index++;
        }
        if (index >= c.Length) return;
        var front = c[index] == 3;
        index = SkipTerminated(c, index + 1, encoding);
        if (index < 0 || index >= c.Length) return;

        if (tags.Picture is not null && (tags.PictureIsFront || !front)) return;
        var data = c[index..];
        if (Sniff(data) is not var (contentType, extension)) return;
        tags.Picture = new Mp3Picture(data, contentType, extension);
        tags.PictureIsFront = front;
    }

    private static (string ContentType, string Extension)? Sniff(byte[] data) => data switch
    {
        [0xFF, 0xD8, 0xFF, ..] => ("image/jpeg", ".jpg"),
        [0x89, 0x50, 0x4E, 0x47, ..] => ("image/png", ".png"),
        _ => null,
    };

    /// <summary>Überspringt eine mit Null beendete Zeichenkette (UTF-16: zwei Nullbytes auf gerader Stelle).</summary>
    private static int SkipTerminated(byte[] c, int start, byte encoding)
    {
        if (encoding is 1 or 2)
        {
            for (var i = start; i + 1 < c.Length; i += 2)
                if (c[i] == 0 && c[i + 1] == 0) return i + 2;
            return -1;
        }
        var end = Array.IndexOf(c, (byte)0, start);
        return end < 0 ? -1 : end + 1;
    }

    private static string? DecodeText(byte[] content)
    {
        if (content.Length < 2) return null;
        var bytes = content.AsSpan(1);
        var text = content[0] switch
        {
            0 => Encoding.Latin1.GetString(bytes),
            1 => bytes is [0xFE, 0xFF, ..] ? Encoding.BigEndianUnicode.GetString(bytes[2..])
                : bytes is [0xFF, 0xFE, ..] ? Encoding.Unicode.GetString(bytes[2..])
                : Encoding.Unicode.GetString(bytes),
            2 => Encoding.BigEndianUnicode.GetString(bytes),
            3 => Encoding.UTF8.GetString(bytes),
            _ => null,
        };
        text = text?.Split('\0')[0].Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static int? ParseYear(string text) =>
        text.Length >= 4 && int.TryParse(text.AsSpan(0, 4), out var year) && year is >= 1000 and <= 2999 ? year : null;

    private static byte[] RemoveUnsync(byte[] data)
    {
        var result = new List<byte>(data.Length);
        for (var i = 0; i < data.Length; i++)
        {
            result.Add(data[i]);
            if (data[i] == 0xFF && i + 1 < data.Length && data[i + 1] == 0x00) i++;
        }
        return result.ToArray();
    }

    // ---- Tags am Ende ----

    /// <summary>Wo die MPEG-Daten enden: vor ID3v1 (128 Byte „TAG“) und APEv2 (Footer „APETAGEX“).</summary>
    private static long TrailingTagsStart(Stream stream, long audioStart, TagData tags)
    {
        var end = stream.Length;
        var buffer = new byte[128];

        if (end - 128 >= audioStart)
        {
            stream.Position = end - 128;
            stream.ReadExactly(buffer);
            if (buffer is [(byte)'T', (byte)'A', (byte)'G', ..])
            {
                end -= 128;
                tags.Album ??= Latin1Field(buffer.AsSpan(63, 30));
                if (Latin1Field(buffer.AsSpan(93, 4)) is { } year) tags.Year ??= ParseYear(year);
            }
        }

        if (end - 32 >= audioStart)
        {
            stream.Position = end - 32;
            stream.ReadExactly(buffer, 0, 32);
            if (Encoding.ASCII.GetString(buffer, 0, 8) == "APETAGEX")
            {
                var size = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(12));
                var flags = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(20));
                var total = size + ((flags & 0x80000000) != 0 ? 32L : 0L);
                if (total <= end - audioStart) end -= total;
            }
        }

        return end;
    }

    private static string? Latin1Field(ReadOnlySpan<byte> field)
    {
        var text = Encoding.Latin1.GetString(field).Split('\0')[0].Trim();
        return text.Length == 0 ? null : text;
    }

    // ---- MPEG ----

    private sealed record Frame(long Offset, int Bitrate, int SampleRate, int SamplesPerFrame, long? FrameCount);

    private static readonly int[][] Bitrates =
    [
        [0, 32, 64, 96, 128, 160, 192, 224, 256, 288, 320, 352, 384, 416, 448],   // MPEG-1 Layer I
        [0, 32, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384],      // MPEG-1 Layer II
        [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320],       // MPEG-1 Layer III
        [0, 32, 48, 56, 64, 80, 96, 112, 128, 144, 160, 176, 192, 224, 256],      // MPEG-2/2.5 Layer I
        [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160],           // MPEG-2/2.5 Layer II/III
    ];

    private static Frame? FindFrame(Stream stream, long start, long end)
    {
        var searchEnd = Math.Min(end, start + FrameSearchLimit);
        var length = (int)Math.Max(0, searchEnd - start);
        var window = new byte[length + 4];
        stream.Position = start;
        var read = stream.ReadAtLeast(window, window.Length, throwOnEndOfStream: false);

        for (var i = 0; i + 4 <= read && i < length; i++)
        {
            if (ParseHeader(window.AsSpan(i, 4)) is not { } header) continue;

            // Ein zweiter Frame direkt dahinter bestätigt den Fund (sonst könnte es Zufall in Bilddaten sein).
            var next = start + i + header.Length;
            if (next + 4 <= end)
            {
                var check = new byte[4];
                stream.Position = next;
                if (!TryRead(stream, check) || ParseHeader(check) is null) continue;
            }

            return new Frame(start + i, header.Bitrate, header.SampleRate, header.SamplesPerFrame,
                ReadFrameCount(stream, start + i, header));
        }
        return null;
    }

    private sealed record Header(int Bitrate, int SampleRate, int SamplesPerFrame, int Length, bool Mpeg1, bool Mono);

    private static Header? ParseHeader(ReadOnlySpan<byte> h)
    {
        if (h[0] != 0xFF || (h[1] & 0xE0) != 0xE0) return null;
        var version = (h[1] >> 3) & 3;   // 3 = MPEG-1, 2 = MPEG-2, 0 = MPEG-2.5
        var layer = (h[1] >> 1) & 3;     // 3 = I, 2 = II, 1 = III
        var bitrateIndex = h[2] >> 4;
        var rateIndex = (h[2] >> 2) & 3;
        if (version == 1 || layer == 0 || bitrateIndex is 0 or 15 || rateIndex == 3) return null;

        var mpeg1 = version == 3;
        var table = mpeg1 ? 3 - layer : layer == 3 ? 3 : 4;
        var bitrate = Bitrates[table][bitrateIndex] * 1000;
        var sampleRate = new[] { 44100, 48000, 32000 }[rateIndex] >> (mpeg1 ? 0 : version == 2 ? 1 : 2);
        var samples = layer == 3 ? 384 : layer == 2 || mpeg1 ? 1152 : 576;
        var padding = (h[2] >> 1) & 1;
        var length = layer == 3
            ? (12 * bitrate / sampleRate + padding) * 4
            : samples / 8 * bitrate / sampleRate + padding;
        return new Header(bitrate, sampleRate, samples, length, mpeg1, (h[3] >> 6) == 3);
    }

    /// <summary>Anzahl Frames aus dem Xing/Info- oder VBRI-Kopf; <c>null</c>, wenn keiner da ist (dann gilt die Bitrate).</summary>
    private static long? ReadFrameCount(Stream stream, long frameOffset, Header header)
    {
        var sideInfo = header.Mpeg1 ? (header.Mono ? 17 : 32) : (header.Mono ? 9 : 17);
        var buffer = new byte[18];

        stream.Position = frameOffset + 4 + sideInfo;
        if (TryRead(stream, buffer.AsSpan(0, 12)))
        {
            var tag = Encoding.ASCII.GetString(buffer, 0, 4);
            if (tag is "Xing" or "Info" && (BinaryPrimitives.ReadUInt32BigEndian(buffer.AsSpan(4)) & 1) != 0)
                return BinaryPrimitives.ReadUInt32BigEndian(buffer.AsSpan(8));
        }

        stream.Position = frameOffset + 4 + 32;
        if (TryRead(stream, buffer) && Encoding.ASCII.GetString(buffer, 0, 4) == "VBRI")
            return BinaryPrimitives.ReadUInt32BigEndian(buffer.AsSpan(14));

        return null;
    }

    // ---- Hilfen ----

    private static bool TryRead(Stream stream, Span<byte> buffer) =>
        stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false) == buffer.Length;

    private static bool TrySyncSafe(ReadOnlySpan<byte> b, out int value)
    {
        value = 0;
        if ((b[0] | b[1] | b[2] | b[3]) >= 0x80) return false;
        value = b[0] << 21 | b[1] << 14 | b[2] << 7 | b[3];
        return true;
    }
}
