using System.IO.Compression;
using Ohrenzeuge.Web.Editions;

namespace Ohrenzeuge.Web.Print;

/// <summary>
/// Schreibt die Kartenbilder als ZIP direkt in die Antwort, in Häppchen von <see cref="ChunkSize"/> Karten: Der Download
/// beginnt sofort (kein Timeout am Reverse Proxy bei großen Editionen), und der Server hält nie alle Bilder im Speicher.
/// </summary>
public static class CardImageZip
{
    public const int ChunkSize = 10;

    public static async Task WriteAsync(Stream target, Edition edition, IReadOnlyList<Card> cards, string baseUrl,
        CardBackgrounds backgrounds, ICardImageRenderer renderer, CancellationToken cancel)
    {
        var digits = CardImageNames.Digits(edition);
        var spool = new SpoolStream();
        using (var zip = new ZipArchive(spool, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var chunk in cards.Chunk(ChunkSize))
            {
                var images = await Task.Run(() => renderer.Render(edition, chunk, baseUrl, backgrounds), cancel);
                foreach (var image in images)
                {
                    Add(zip, CardImageNames.For(edition, image.Card.Number, digits, CardImageNames.Front), image.Front);
                    Add(zip, CardImageNames.For(edition, image.Card.Number, digits, CardImageNames.Back), image.Back);
                }

                await spool.DrainToAsync(target, cancel);
            }
        }

        // Das Inhaltsverzeichnis schreibt ZipArchive erst beim Schließen.
        await spool.DrainToAsync(target, cancel);
    }

    private static void Add(ZipArchive zip, string name, byte[] png)
    {
        // PNG ist schon komprimiert; noch einmal packen kostet nur Zeit.
        var entry = zip.CreateEntry(name, CompressionLevel.NoCompression);
        using var stream = entry.Open();
        stream.Write(png);
    }

    /// <summary>
    /// Sammelt, was ZipArchive (nur synchron) schreibt, und gibt es asynchron weiter: Kestrel erlaubt keine
    /// synchronen Schreibzugriffe auf die Antwort. Nicht durchsuchbar, deshalb schreibt ZipArchive mit Datendeskriptoren.
    /// </summary>
    private sealed class SpoolStream : Stream
    {
        private readonly MemoryStream _buffer = new();

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Write(byte[] buffer, int offset, int count) => _buffer.Write(buffer, offset, count);
        public override void Write(ReadOnlySpan<byte> buffer) => _buffer.Write(buffer);
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        public async Task DrainToAsync(Stream target, CancellationToken cancel)
        {
            if (_buffer.Length == 0)
                return;
            await target.WriteAsync(_buffer.GetBuffer().AsMemory(0, (int)_buffer.Length), cancel);
            await target.FlushAsync(cancel);
            _buffer.SetLength(0);
        }
    }
}
