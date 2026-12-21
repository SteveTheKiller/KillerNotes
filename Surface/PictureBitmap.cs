using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using KillerNotes.Documents;

namespace KillerNotes.Surface
{
    /// <summary>A picture's bytes as a bitmap. Skia reads PNG, JPEG, GIF, BMP and WebP; a TIFF, which the Windows app
    /// reads and Skia does not, goes through the engine's own reader. Throws as Skia does for what is not a picture.</summary>
    internal static class PictureBitmap
    {
        internal static Bitmap Open(byte[] bytes)
        {
            bool tiff = bytes.Length >= 4 && (bytes[0] == 'I' && bytes[1] == 'I' && bytes[2] == 42 && bytes[3] == 0
                || bytes[0] == 'M' && bytes[1] == 'M' && bytes[2] == 0 && bytes[3] == 42);
            if (!tiff)
                return new Bitmap(new MemoryStream(bytes));
            var (width, height, bgra) = TiffPicture.Read(bytes) ?? throw new ArgumentException("A TIFF this app cannot read.");
            var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
            using var frame = bitmap.Lock();
            for (int y = 0; y < height; y++)
                Marshal.Copy(bgra, y * width * 4, frame.Address + y * frame.RowBytes, width * 4);
            return bitmap;
        }
    }
}
