using KillerNotes.Documents;

namespace KillerNotes.Services;

/// <summary>Services/MarkdownBlob.cs for the Linux app: the same bytes, written by the engine instead of WPF.</summary>
internal static class MarkdownBlob
{
    public static byte[] Encode(string text) => MarkdownNote.Encode(text);
    public static string Decode(byte[]? blob) => MarkdownNote.Decode(blob);
    public static bool IsPackage(byte[]? blob) => PackageParts.IsPackage(blob);
}
