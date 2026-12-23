using System.Globalization;
using KillerNotes.Documents;
using Bitmap = Avalonia.Media.Imaging.Bitmap;

namespace KillerNotes.Services;

/// <summary>A picture file as a picture in a note, at its own size and no wider than a note is meant to be.</summary>
internal static class PictureFile
{
    private const double Widest = 640;

    internal static readonly string[] Extensions = [".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff"];

    /// <summary>The file goes in as it is, or as a PNG when the Windows app could not draw it, or, for a TIFF, when
    /// the Linux and Android apps could not. Throws for what is not a picture.</summary>
    internal static NoteNode ToNode(byte[] bytes, string extension)
    {
        using var picture = KillerNotes.Surface.PictureBitmap.Open(bytes);
        extension = extension.TrimStart('.').ToLowerInvariant();
        if (extension is not ("png" or "jpg" or "jpeg" or "gif" or "bmp")) (bytes, extension) = (Png(picture), "png");
        double width = Math.Min(picture.Size.Width, Widest), height = picture.Size.Height * width / picture.Size.Width;
        string Number(double v) => Math.Round(v, 2).ToString(CultureInfo.InvariantCulture);
        return NoteNode.Image(new NotePicture(bytes, extension)).With("Width", Number(width)).With("Height", Number(height)).With("Stretch", "Uniform");
    }

    internal static byte[] Png(Bitmap picture)
    {
        using var file = new MemoryStream();
        picture.Save(file, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        return file.ToArray();
    }

    /// <summary>A picture file as a PNG, or null when it cannot be drawn.</summary>
    internal static byte[]? ToPng(byte[] file)
    {
        try
        {
            using var picture = KillerNotes.Surface.PictureBitmap.Open(file);
            return Png(picture);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    /// <summary>The picture that stands for a recording in the stored note. Its marker names the audio, and the
    /// editor draws the player over it.</summary>
    internal static NoteNode Recording(string hash) =>
        NoteNode.Image(new NotePicture(Dot, "png")).With("Stretch", "None").With("ToolTip", Attachments.Marker(AttachmentKind.Recording, hash));

    // One clear pixel.
    private static readonly byte[] Dot = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");
}
