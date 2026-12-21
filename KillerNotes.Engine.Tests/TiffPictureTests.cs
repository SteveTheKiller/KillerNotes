using System;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>A TIFF picture reads as its pixels, in the ways Windows writes one: uncompressed, PackBits, LZW and
    /// Deflate, in color, in gray and with see-through. The files were written by Windows' own TIFF encoder (WIC) from
    /// the pixels each test expects, so the expected values do not come from this reader.</summary>
    public sealed class TiffPictureTests
    {
        // RGB, 3 by 2: red, green, blue, then yellow, cyan and (40, 80, 120). Given here as blue, green, red, alpha.
        private static readonly byte[] SixColors =
        [
            0, 0, 255, 255,  0, 255, 0, 255,  255, 0, 0, 255,
            0, 255, 255, 255,  255, 255, 0, 255,  120, 80, 40, 255,
        ];

        private const string None = "SUkqABoAAAD/AAAA/wAAAP///wAA//8oUHgOAP4ABAABAAAAAAAAAAABBAABAAAAAwAAAAEBBAABAAAAAgAAAAIBAwADAAAAyAAAAAMBAwABAAAAAQAAAAYBAwABAAAAAgAAABEBBAABAAAACAAAABUBAwABAAAAAwAAABYBBAABAAAAAgAAABcBBAABAAAAEgAAABoBBQABAAAAzgAAABsBBQABAAAA1gAAABwBAwABAAAAAQAAACgBAwABAAAAAgAAAAAAAAAIAAgACAAAdwEA6AMAAAB3AQDoAwAA";
        private const string PackBits = "SUkqABwAAAAA//4AAP/+AAD/////AP//AihQeA4A/gAEAAEAAAAAAAAAAAEEAAEAAAADAAAAAQEEAAEAAAACAAAAAgEDAAMAAADKAAAAAwEDAAEAAAAFgAAABgEDAAEAAAACAAAAEQEEAAEAAAAIAAAAFQEDAAEAAAADAAAAFgEEAAEAAAACAAAAFwEEAAEAAAAUAAAAGgEFAAEAAADQAAAAGwEFAAEAAADYAAAAHAEDAAEAAAABAAAAKAEDAAEAAAACAAAAAAAAAAgACAAIAAB3AQDoAwAAAHcBAOgDAAA=";
        private const string Lzw = "SUkqABgAAACAP8AQOBQR/wWDigoHiAgADwD+AAQAAQAAAAAAAAAAAQQAAQAAAAMAAAABAQQAAQAAAAIAAAACAQMAAwAAANIAAAADAQMAAQAAAAUAAAAGAQMAAQAAAAIAAAARAQQAAQAAAAgAAAAVAQMAAQAAAAMAAAAWAQQAAQAAAAIAAAAXAQQAAQAAAA8AAAAaAQUAAQAAANgAAAAbAQUAAQAAAOAAAAAcAQMAAQAAAAEAAAAoAQMAAQAAAAIAAAA9AQMAAQAAAAEAAAAAAAAACAAIAAgAAHcBAOgDAAAAdwEA6AMAAA==";
        private const string Deflate = "SUkqAB4AAAB4nPvPwMDwH4T//wcRGgEVAEVeB+oADgD+AAQAAQAAAAAAAAAAAQQAAQAAAAMAAAABAQQAAQAAAAIAAAACAQMAAwAAAMwAAAADAQMAAQAAAAgAAAAGAQMAAQAAAAIAAAARAQQAAQAAAAgAAAAVAQMAAQAAAAMAAAAWAQQAAQAAAAIAAAAXAQQAAQAAABUAAAAaAQUAAQAAANIAAAAbAQUAAQAAANoAAAAcAQMAAQAAAAEAAAAoAQMAAQAAAAIAAAAAAAAACAAIAAgAAHcBAOgDAAAAdwEA6AMAAA==";

        [Theory]
        [InlineData(None)]
        [InlineData(PackBits)]
        [InlineData(Lzw)]
        [InlineData(Deflate)]
        public void AColorTiffReadsAsItsPixels(string file)
        {
            var picture = TiffPicture.Read(Convert.FromBase64String(file));
            Assert.NotNull(picture);
            Assert.Equal((3, 2), (picture!.Value.Width, picture.Value.Height));
            Assert.Equal(SixColors, picture.Value.Bgra);
        }

        [Fact]
        public void AGrayTiffReadsAsGray()
        {
            // 2 by 1, LZW: black, then 200.
            var picture = TiffPicture.Read(Convert.FromBase64String("SUkqAA4AAACAABkQEAAOAP4ABAABAAAAAAAAAAABBAABAAAAAgAAAAEBBAABAAAAAQAAAAIBAwABAAAACAAAAAMBAwABAAAABQAAAAYBAwABAAAAAQAAABEBBAABAAAACAAAABUBAwABAAAAAQAAABYBBAABAAAAAQAAABcBBAABAAAABQAAABoBBQABAAAAvAAAABsBBQABAAAAxAAAACgBAwABAAAAAgAAAD0BAwABAAAAAQAAAAAAAAAAdwEA6AMAAAB3AQDoAwAA"));
            Assert.Equal([0, 0, 0, 255, 200, 200, 200, 255], picture!.Value.Bgra);
        }

        [Fact]
        public void ATiffWithSeeThroughKeepsIt()
        {
            // 1 by 1, written from blue 30, green 20, red 10, alpha 128.
            var picture = TiffPicture.Read(Convert.FromBase64String("SUkqAAwAAAAKFB6ADwD+AAQAAQAAAAAAAAAAAQQAAQAAAAEAAAABAQQAAQAAAAEAAAACAQMABAAAAMYAAAADAQMAAQAAAAEAAAAGAQMAAQAAAAIAAAARAQQAAQAAAAgAAAAVAQMAAQAAAAQAAAAWAQQAAQAAAAEAAAAXAQQAAQAAAAQAAAAaAQUAAQAAAM4AAAAbAQUAAQAAANYAAAAcAQMAAQAAAAEAAAAoAQMAAQAAAAIAAABSAQMAAQAAAAIAAAAAAAAACAAIAAgACAAAdwEA6AMAAAB3AQDoAwAA"));
            Assert.Equal([30, 20, 10, 128], picture!.Value.Bgra);
        }

        [Fact]
        public void ALargerLzwTiffReadsPastTheShortCodes()
        {
            // 32 by 32, LZW, long enough that the codes grow past 9 bits. Each pixel was written as red x*8, green y*8
            // and blue x*y*7, all modulo 256.
            var picture = TiffPicture.Read(Convert.FromBase64String(Lzw32));
            Assert.Equal((32, 32), (picture!.Value.Width, picture.Value.Height));
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    int i = (y * 32 + x) * 4;
                    Assert.Equal(((byte)(x * y * 7 % 256), (byte)(y * 8 % 256), (byte)(x * 8 % 256), (byte)255),
                        (picture.Value.Bgra[i], picture.Value.Bgra[i + 1], picture.Value.Bgra[i + 2], picture.Value.Bgra[i + 3]));
                }
        }

        private const string Lzw32 = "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";

        // ---- Files that are broken or hostile: each gives null, quickly, and nothing it says is believed ----

        /// <summary>The fixture with one of its tags changed: a new value, or a new tag number to take it away.</summary>
        private static byte[] Patched(string file, int tag, uint? value = null, int? renumber = null)
        {
            var f = Convert.FromBase64String(file);
            int ifd = BitConverter.ToInt32(f, 4), count = BitConverter.ToUInt16(f, ifd);
            for (int i = 0; i < count; i++)
            {
                int entry = ifd + 2 + i * 12;
                if (BitConverter.ToUInt16(f, entry) != tag) continue;
                if (renumber is int to) BitConverter.GetBytes((ushort)to).CopyTo(f, entry);
                if (value is uint v)
                {
                    if (BitConverter.ToUInt16(f, entry + 2) == 3) BitConverter.GetBytes((ushort)v).CopyTo(f, entry + 8);
                    else BitConverter.GetBytes(v).CopyTo(f, entry + 8);
                }
                return f;
            }
            throw new InvalidOperationException($"no tag {tag}");
        }

        [Fact]
        public void AStripLongerThanTheFileGivesNull() => Assert.Null(TiffPicture.Read(Patched(None, 279, 0xFFFFFFFF)));

        [Fact]
        public void AStripPastTheEndGivesNull() => Assert.Null(TiffPicture.Read(Patched(None, 273, 0x7FFFFFF0)));

        [Fact]
        public void AFileWithoutStripsGivesNull() => Assert.Null(TiffPicture.Read(Patched(None, 273, renumber: 999)));

        [Fact]
        public void ATiledFileGivesNull() => Assert.Null(TiffPicture.Read(Patched(None, 273, renumber: 324)));

        [Fact]
        public void APaletteFileWithoutItsColorsGivesNull() => Assert.Null(TiffPicture.Read(Patched(None, 262, 3)));

        [Fact]
        public void AFloatingPointPredictorGivesNull() => Assert.Null(TiffPicture.Read(Patched(Lzw, 317, 3)));

        [Fact]
        public void BitsInReverseOrderGiveNull()
        {
            // The compression tag, which says none, becomes a FillOrder tag that says the bits run backwards.
            var reversed = Patched(Convert.ToBase64String(Patched(None, 259, renumber: 266)), 266, 2);
            Assert.Null(TiffPicture.Read(reversed));
        }

        [Fact]
        public void AFourthSampleNotSaidToBeSeeThroughIsNot()
        {
            // The see-through fixture with its ExtraSamples tag taken away: the fourth sample is padding.
            const string Bgra = "SUkqAAwAAAAKFB6ADwD+AAQAAQAAAAAAAAAAAQQAAQAAAAEAAAABAQQAAQAAAAEAAAACAQMABAAAAMYAAAADAQMAAQAAAAEAAAAGAQMAAQAAAAIAAAARAQQAAQAAAAgAAAAVAQMAAQAAAAQAAAAWAQQAAQAAAAEAAAAXAQQAAQAAAAQAAAAaAQUAAQAAAM4AAAAbAQUAAQAAANYAAAAcAQMAAQAAAAEAAAAoAQMAAQAAAAIAAABSAQMAAQAAAAIAAAAAAAAACAAIAAgACAAAdwEA6AMAAAB3AQDoAwAA";
            Assert.Equal(255, TiffPicture.Read(Patched(Bgra, 338, renumber: 999))!.Value.Bgra[3]);
        }

        [Fact]
        public void AStripThatInflatesWithoutEndStopsAtThePicturesSize()
        {
            // Three gigabytes of nothing, packed small: the reader stops at the six pixels the picture holds.
            var packed = new System.IO.MemoryStream();
            packed.Write([0x78, 0x01], 0, 2);
            using (var deflate = new System.IO.Compression.DeflateStream(packed, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
            {
                var nothing = new byte[1 << 20];
                for (int i = 0; i < 3 * 1024; i++) deflate.Write(nothing, 0, nothing.Length);
            }
            var head = Patched(None, 259, 8);   // Deflate, with the strip at the end of the file
            var file = new byte[head.Length + packed.Length];
            head.CopyTo(file, 0);
            packed.ToArray().CopyTo(file, head.Length);
            file = Patched(Convert.ToBase64String(file), 273, (uint)head.Length);
            file = Patched(Convert.ToBase64String(file), 279, (uint)packed.Length);

            var picture = TiffPicture.Read(file);
            Assert.Equal(new byte[] { 0, 0, 0, 255 }, picture!.Value.Bgra.Take(4));
        }

        [Fact]
        public void APngIsNoTiff() => Assert.Null(TiffPicture.Read(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==")));
    }
}
