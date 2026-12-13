#if NETFRAMEWORK
using System.IO.Packaging;
#else
using System.IO.Compression;
#endif

namespace KillerNotes.Services
{
    /// <summary>
    /// The XAML files inside a stored rich note, which is a XamlPackage: a zip by the Open Packaging
    /// rules. .NET Framework reads those itself; elsewhere the zip is read directly, so the engine
    /// needs no extra package. A blob that cannot be read throws InvalidDataException or IOException.
    /// </summary>
    internal static class PackageParts
    {
        /// <summary>A XamlPackage is a zip, so it opens with the local file header signature.
        /// Markdown source starting with those four bytes is not a case worth chasing: "PK\x03\x04"
        /// carries two control characters no editor produces.</summary>
        internal static bool IsPackage(byte[]? blob) =>
            blob != null && blob.Length >= 4 &&
            blob[0] == 0x50 && blob[1] == 0x4B && blob[2] == 0x03 && blob[3] == 0x04;

        /// <summary>The text of every XAML part.</summary>
        internal static List<string> ReadXaml(byte[] blob)
        {
            var found = new List<string>();
            using var ms = new MemoryStream(blob, writable: false);
#if NETFRAMEWORK
            try
            {
                using var package = Package.Open(ms, FileMode.Open, FileAccess.Read);
                foreach (var part in package.GetParts().Where(p => IsXaml(p.Uri.OriginalString)))
                    found.Add(Text(part.GetStream(FileMode.Open, FileAccess.Read)));
            }
            catch (FileFormatException ex) { throw new InvalidDataException(ex.Message, ex); }
#else
            using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
            foreach (var entry in zip.Entries.Where(e => IsXaml(e.FullName))) found.Add(Text(entry.Open()));
#endif
            return found;
        }

        /// <summary>Passes each part's name and bytes to rewrite, which returns the new bytes or null
        /// to leave the part alone. A part whose data will not unpack is passed over, so one
        /// damaged part cannot stop the rest. Returns the new package, or null when nothing changed.</summary>
        internal static byte[]? Rewrite(byte[] blob, Func<string, byte[], byte[]?> rewrite)
        {
            var ms = new MemoryStream();
            ms.Write(blob, 0, blob.Length);
            bool changed = false;
#if NETFRAMEWORK
            try
            {
                var fresh = new Dictionary<Uri, byte[]>();
                var damaged = new List<Uri>();
                using (var source = Package.Open(new MemoryStream(blob, writable: false), FileMode.Open, FileAccess.Read))
                    foreach (var part in source.GetParts())
                        if (Bytes(() => part.GetStream(FileMode.Open, FileAccess.Read)) is not { } bytes) damaged.Add(part.Uri);
                        else if (rewrite(part.Uri.OriginalString, bytes) is { } replaced) fresh[part.Uri] = replaced;
                if (fresh.Count == 0) return null;
                using var package = Package.Open(ms, FileMode.Open, FileAccess.ReadWrite);
                // Saving unpacks every part it has to move and fails on a damaged one, so those go.
                foreach (var part in damaged) package.DeletePart(part);
                foreach (var part in fresh)
                {
                    using var write = package.GetPart(part.Key).GetStream(FileMode.Create, FileAccess.Write);
                    write.Write(part.Value, 0, part.Value.Length);
                }
                changed = true;
            }
            catch (FileFormatException ex) { throw new InvalidDataException(ex.Message, ex); }
#else
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Update, leaveOpen: true))
            {
                foreach (var entry in zip.Entries.ToList())
                {
                    // The packaging rules let one part be stored in pieces, which Windows would put
                    // back together and this would not see. WPF never writes them, so they go.
                    if (entry.FullName.EndsWith(".piece", StringComparison.OrdinalIgnoreCase)) { entry.Delete(); changed = true; continue; }
                    if (Bytes(entry.Open) is not { } bytes || rewrite(entry.FullName, bytes) is not { } fresh) continue;
                    using var write = entry.Open();
                    write.SetLength(0);
                    write.Write(fresh, 0, fresh.Length);
                    changed = true;
                }
            }
#endif
            return changed ? ms.ToArray() : null;
        }

        internal static bool IsXaml(string name) => name.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase);

        private static string Text(Stream part)
        {
            using var reader = new StreamReader(part);
            return reader.ReadToEnd();
        }

        // Null when the part's data is damaged or packed in a way this cannot read.
        private static byte[]? Bytes(Func<Stream> open)
        {
            try
            {
                using var part = open();
                var copy = new MemoryStream();
                part.CopyTo(copy);
                return copy.ToArray();
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException or NotSupportedException) { return null; }
        }
    }
}
