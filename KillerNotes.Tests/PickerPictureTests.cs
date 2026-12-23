using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>The pictures the file picker shows in place of an icon (Services/ShellIcons.cs).</summary>
    public sealed class PickerPictureTests
    {
        // Opening a file that OneDrive keeps online downloads it.
        [Fact]
        public void AnOnlineOnlyPictureIsNotReadUntilItIsDownloaded() => WithFile("online.png", file =>
        {
            Save(file, new PngBitmapEncoder(), 64, 64, null);
            File.SetAttributes(file, File.GetAttributes(file) | FileAttributes.Offline);
            Assert.Null(ShellIcons.Thumbnail(file, 96));
            File.SetAttributes(file, FileAttributes.Normal);   // its time and size stay as they were
            Assert.NotNull(ShellIcons.Thumbnail(file, 96));
        });

        // OneDrive marks its files with the two recall attributes, which ordinary code cannot set.
        [Theory]
        [InlineData(0x40000, true)]
        [InlineData(0x400000, true)]
        [InlineData(0x20, false)]      // a plain file
        [InlineData(0x80000, false)]   // a pinned one
        public void OneDrivesMarksCountAsOnlineOnly(int attributes, bool online) =>
            Assert.Equal(online, ShellIcons.IsOnlineOnly((FileAttributes)attributes));

        // A phone stores a portrait photo on its side, red half left, with a tag that says to turn it clockwise.
        [Fact]
        public void APhonePhotoStandsUpright() => WithFile("portrait.jpg", file =>
        {
            var tags = new BitmapMetadata("jpg");
            tags.SetQuery("/app1/ifd/{ushort=274}", (ushort)6);
            Save(file, new JpegBitmapEncoder { QualityLevel = 100 }, 400, 200, tags);
            var icon = Assert.IsAssignableFrom<BitmapSource>(ShellIcons.Thumbnail(file, 96));
            Assert.True(icon.PixelHeight > icon.PixelWidth, $"{icon.PixelWidth} by {icon.PixelHeight}");
            byte[] top = Pixel(icon, icon.PixelHeight / 8), bottom = Pixel(icon, icon.PixelHeight * 7 / 8);
            Assert.True(top[2] > 200 && top[0] < 60, "the red half should be at the top");
            Assert.True(bottom[0] > 200 && bottom[2] < 60, "the blue half should be at the bottom");
        });

        private static void WithFile(string name, Action<string> test)
        {
            string folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "kn-picture-" + Guid.NewGuid().ToString("N"))).FullName;
            try { test(Path.Combine(folder, name)); }
            finally { Directory.Delete(folder, recursive: true); }
        }

        /// <summary>A picture whose left half is red and right half blue.</summary>
        private static void Save(string file, BitmapEncoder encoder, int width, int height, BitmapMetadata? tags)
        {
            var pixels = new byte[width * height * 3];
            for (int i = 0; i < width * height; i++) pixels[i * 3 + (i % width < width / 2 ? 2 : 0)] = 255;
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, pixels, width * 3), null, tags, null));
            using var output = File.Create(file);
            encoder.Save(output);
        }

        private static byte[] Pixel(BitmapSource image, int y)
        {
            var pixel = new byte[4];
            new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(image.PixelWidth / 2, y, 1, 1), pixel, 4, 0);
            return pixel;
        }
    }
}
