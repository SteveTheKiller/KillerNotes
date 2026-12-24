using System.Text;
using System.Text.RegularExpressions;

namespace KillerNotes.Services
{
    /// <summary>
    /// Keeps the files of a note's pictures as they are while Windows edits the note.
    ///
    /// WPF packs every picture again each time it saves. A JPEG loses quality every time, and a GIF
    /// that moves is left with its first picture. So each picture is given a name before WPF loads the
    /// note, and after WPF saved it the file that belongs to the name goes back in. The name is the
    /// SHA-256 of the file. It sits in the ToolTip, the one property the format keeps, through undo and
    /// paste too, and it is taken out again before anything is stored.
    ///
    /// Sketches and recordings have a marker of their own there (Attachments) and are passed over.
    /// Whatever cannot be matched stays as WPF saved it, and nothing here throws.
    /// </summary>
    internal static class PictureBytes
    {
        private const string Prefix = "kn-pic:";
        private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

        // One picture from its start tag to its end, and the part it shows ("./Image1.png").
        private static readonly Regex Picture =
            new(@"<Image(?=[\s/>])[^>]*?(?:/>|>.*?</Image>)", RegexOptions.CultureInvariant | RegexOptions.Singleline, Limit);
        private static readonly Regex Source =
            new("Source=\"\\./([^\"/\\\\]+)\"", RegexOptions.CultureInvariant, Limit);
        private static readonly Regex Name =
            new("\\sToolTip=\"(" + Prefix + "[0-9a-f]{64})\"", RegexOptions.CultureInvariant, Limit);

        internal static bool IsName(object? toolTip) => toolTip is string s && s.StartsWith(Prefix, StringComparison.Ordinal);

        /// <summary>A stored or pasted note with a name on every picture, whose files are added to
        /// <paramref name="held"/>. A name that is held already stays, since its picture may be a copy
        /// WPF packed again. Returns the same array when there is nothing to name.</summary>
        internal static byte[] Named(byte[] package, Dictionary<string, byte[]> held)
        {
            try
            {
                if (!PackageParts.IsPackage(package) || !HasPictures(package)) return package;
                var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                PackageParts.Rewrite(package, (part, bytes) =>
                {
                    if (!PackageParts.IsXaml(part)) files[Key(part)] = bytes;
                    return null;
                });
                var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                return PackageParts.Rewrite(package, (part, bytes) => !PackageParts.IsXaml(part) ? null : Changed(bytes, picture =>
                {
                    var name = Name.Match(picture);
                    if (name.Success ? held.ContainsKey(name.Groups[1].Value) : picture.Contains("ToolTip")) return picture;
                    if (ShownBy(picture, part) is not { } file || !files.TryGetValue(file, out var original)) return picture;
                    if (!names.TryGetValue(file, out string? given)) names[file] = given = Prefix + Attachments.HashOf(original);
                    held[given] = original;
                    return Name.Replace(picture, "").Insert("<Image".Length, " ToolTip=\"" + given + "\"");
                })) ?? package;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return package; }
        }

        /// <summary>A note WPF saved, with the held files back in the place of its own and the names gone.</summary>
        internal static byte[] Restored(byte[] package, Dictionary<string, byte[]> held)
        {
            try
            {
                var shown = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                bool named = false;
                PackageParts.Rewrite(package, (part, bytes) =>
                {
                    if (!PackageParts.IsXaml(part)) return null;
                    foreach (Match picture in Picture.Matches(Encoding.UTF8.GetString(bytes)))
                    {
                        var name = Name.Match(picture.Value);
                        named |= name.Success;
                        // WPF stores pictures whose pixels are all the same once, so the first name does for all of them.
                        if (name.Success && ShownBy(picture.Value, part) is { } file && !shown.ContainsKey(file))
                            shown[file] = name.Groups[1].Value;
                    }
                    return null;
                });
                if (!named) return package;
                return PackageParts.Rewrite(package, (part, bytes) =>
                    PackageParts.IsXaml(part) ? Changed(bytes, picture => Name.Replace(picture, ""))
                    : shown.TryGetValue(Key(part), out string? name) && held.TryGetValue(name, out var original)
                        && !original.SequenceEqual(bytes) && Look(original) is { } look && look == Look(bytes) ? original
                    : null) ?? package;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return package; }
        }

        private static bool HasPictures(byte[] package) =>
            PackageParts.ReadXaml(package).Any(xaml => xaml.Contains("<Image"));

        // Only the pictures' own text changes, so the rest of the note stays exactly as it was.
        private static byte[]? Changed(byte[] xaml, Func<string, string> change)
        {
            string before = Encoding.UTF8.GetString(xaml);
            string after = Picture.Replace(before, m => change(m.Value));
            return after == before ? null : new UTF8Encoding(false).GetBytes(after);
        }

        private static string? ShownBy(string picture, string xamlPart)
        {
            var source = Source.Match(picture);
            string part = Key(xamlPart);
            return source.Success ? part.Substring(0, part.LastIndexOf('/') + 1) + source.Groups[1].Value : null;
        }

        // Part names start with a slash on .NET Framework only.
        private static string Key(string part) => part.TrimStart('/');

        // What kind of file it is and, where WPF can lose something or change it, how many pixels it has.
        private static string? Look(byte[] file)
        {
            bool Starts(params byte[] with) => file.Length > 26 && file.Take(with.Length).SequenceEqual(with);
            int Two(int at) => file[at] << 8 | file[at + 1];
            if (Starts(0x89, 0x50, 0x4E, 0x47)) return $"png {Two(16)} {Two(18)} {Two(20)} {Two(22)}";
            if (Starts(0x47, 0x49, 0x46)) return "gif";
            if (Starts(0x42, 0x4D)) return "bmp";
            if (Starts(0x49, 0x49) || Starts(0x4D, 0x4D)) return "tiff";
            if (!Starts(0xFF, 0xD8)) return null;
            for (int at = 2; at + 9 < file.Length && file[at] == 0xFF;)
            {
                int kind = file[at + 1];
                if (kind == 0xFF) { at++; continue; }   // a filler
                if (kind is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC)) return $"jpeg {Two(at + 7)} {Two(at + 5)}";
                at += 2 + Two(at + 2);
            }
            return null;
        }
    }
}
