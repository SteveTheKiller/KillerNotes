using Avalonia;
using Avalonia.Media.Imaging;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A recording in a note, as it is drawn there.</summary>
    public sealed class RecordingChipTests
    {
        // A second of 16-bit sound at 16,000 Hz that is loud in its last twentieth and silent before.
        private static byte[] LoudAtTheEnd()
        {
            const int rate = 16_000;
            using var file = new MemoryStream();
            using var to = new BinaryWriter(file);
            to.Write("RIFF"u8); to.Write(36 + rate * 2); to.Write("WAVEfmt "u8); to.Write(16);
            to.Write((short)1); to.Write((short)1); to.Write(rate); to.Write(rate * 2); to.Write((short)2); to.Write((short)16);
            to.Write("data"u8); to.Write(rate * 2);
            for (int i = 0; i < rate; i++) to.Write((short)(i < rate * 19 / 20 ? 0 : i % 2 == 0 ? 30_000 : -30_000));
            return file.ToArray();
        }

        [Fact]
        public Task TheWaveEndsWhereItsLineEnds() => RealWindow.Run(_ =>
        {
            var chip = new RecordingChip(new("made up", 1000), LoudAtTheEnd());
            using var drawn = new RenderTargetBitmap(new PixelSize((int)chip.Size.Width, (int)chip.Size.Height));
            using (var draw = drawn.CreateDrawingContext()) chip.Draw(draw);
            using var file = new MemoryStream();
            drawn.Save(file, PngBitmapEncoderOptions.Default);
            file.Position = 0;
            using var pixels = SkiaSharp.SKBitmap.Decode(file);

            // Eight rows over the line in the middle only a loud bar is drawn. The line goes from 32 to 172.
            int row = pixels.Height / 2 - 8;
            var empty = pixels.GetPixel(40, row);
            int[] loud = [.. Enumerable.Range(33, 138).Where(x => pixels.GetPixel(x, row) != empty)];
            Assert.NotEmpty(loud);
            Assert.InRange(loud[0], 155, 170);
            Assert.InRange(loud[^1], 165, 171);
        });
    }
}
