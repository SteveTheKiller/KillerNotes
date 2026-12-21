using System;
using System.Threading.Tasks;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A TIFF file goes into a note on Linux as it does on Windows, by the Insert picture dialog, a drop or a
    /// folder import, and it is kept as a PNG, which every version of the app draws.</summary>
    public sealed class TiffFileTests
    {
        // 3 by 2, written by Windows' own TIFF encoder.
        private static readonly byte[] Tiff = Convert.FromBase64String("SUkqABoAAAD/AAAA/wAAAP///wAA//8oUHgOAP4ABAABAAAAAAAAAAABBAABAAAAAwAAAAEBBAABAAAAAgAAAAIBAwADAAAAyAAAAAMBAwABAAAAAQAAAAYBAwABAAAAAgAAABEBBAABAAAACAAAABUBAwABAAAAAwAAABYBBAABAAAAAgAAABcBBAABAAAAEgAAABoBBQABAAAAzgAAABsBBQABAAAA1gAAABwBAwABAAAAAQAAACgBAwABAAAAAgAAAAAAAAAIAAgACAAAdwEA6AMAAAB3AQDoAwAA");

        [Theory]
        [InlineData(".tif")]
        [InlineData(".tiff")]
        public void ATiffFileIsAPictureFile(string extension) => Assert.Contains(extension, PictureFile.Extensions);

        [Fact]
        public Task ATiffGoesInAsAPngAtItsOwnSize() => RealWindow.Run(real =>
        {
            var picture = PictureFile.ToNode(Tiff, ".tif");
            Assert.Equal("png", picture.Picture!.Extension);
            Assert.Equal(("3", "2"), (picture["Width"], picture["Height"]));
            Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], picture.Picture.Bytes[..4]);
            return Task.CompletedTask;
        });

        [Fact]
        public Task ATiffBecomesAPngForRichText() => RealWindow.Run(real =>
        {
            Assert.NotNull(PictureFile.ToPng(Tiff));
            return Task.CompletedTask;
        });
    }
}
