#if NETFRAMEWORK
using System.IO.Packaging;
#else
using System.IO.Compression;
#endif

namespace KillerNotes.Services
{
    /// <summary>A package nothing could look through. It is not a damaged one, which can be kept as it is: the editor
    /// may open this one, so it must not be stored or pasted.</summary>
    internal abstract class PackageRefusedException(string message) : Exception(message);

    /// <summary>It unpacks to more than a note can be.</summary>
    internal sealed class PackageTooLargeException() : PackageRefusedException("The note is too large to open safely.");

    /// <summary>A part nests deeper than any note, or brings a document type, which no note has.</summary>
    internal sealed class PackageTooDeepException() : PackageRefusedException("The note is built in a way that is not safe to open.");

    /// <summary>
    /// The XAML files inside a stored rich note, which is a XamlPackage: a zip by the Open Packaging
    /// rules. .NET Framework reads those itself; elsewhere the zip is read directly, so the engine
    /// needs no extra package. A blob that cannot be read throws InvalidDataException or IOException.
    /// </summary>
    internal static class PackageParts
    {
        /// <summary>The most one part may unpack to, and all of them together. A few hundred kilobytes can be
        /// made to unpack to gigabytes, and no note has that much in it.</summary>
        internal static long LargestPart = 256L * 1024 * 1024, LargestPackage = 1024L * 1024 * 1024;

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
            catch (Exception ex) when (ex is FileFormatException or System.Xml.XmlException) { throw new InvalidDataException(ex.Message, ex); }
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
            long left = LargestPackage;
#if NETFRAMEWORK
            try
            {
                var fresh = new Dictionary<Uri, byte[]>();
                var damaged = new List<Uri>();
                using (var source = Package.Open(new MemoryStream(blob, writable: false), FileMode.Open, FileAccess.Read))
                    foreach (var part in source.GetParts())
                        if (Bytes(() => part.GetStream(FileMode.Open, FileAccess.Read), ref left) is not { } bytes) damaged.Add(part.Uri);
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
            catch (Exception ex) when (ex is FileFormatException or System.Xml.XmlException) { throw new InvalidDataException(ex.Message, ex); }
#else
            // The packaging rules let one part be stored in pieces, which Windows would put
            // back together and this would not see. WPF never writes them, so they go.
            static bool IsPiece(ZipArchiveEntry entry) => entry.FullName.EndsWith(".piece", StringComparison.OrdinalIgnoreCase);
            // Read first, and opened for writing only with something to write: an archive that is open
            // for writing unpacks all of a part at once, before anything can count it.
            var fresh = new Dictionary<int, byte[]>();
            using (var zip = new ZipArchive(new MemoryStream(blob, writable: false), ZipArchiveMode.Read))
                for (int i = 0; i < zip.Entries.Count; i++)
                    if (IsPiece(zip.Entries[i])) changed = true;
                    else if (Bytes(zip.Entries[i].Open, ref left) is { } bytes && rewrite(zip.Entries[i].FullName, bytes) is { } replaced) fresh[i] = replaced;
            if (fresh.Count == 0 && !changed) return null;
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Update, leaveOpen: true))
            {
                var entries = zip.Entries.ToList();
                foreach (var part in fresh)
                {
                    using var write = entries[part.Key].Open();
                    write.SetLength(0);
                    write.Write(part.Value, 0, part.Value.Length);
                }
                foreach (var piece in entries.Where(IsPiece)) piece.Delete();
                changed = true;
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
        // Counted while unpacking, because the size a zip gives for a part is not to be trusted.
        private static byte[]? Bytes(Func<Stream> open, ref long left)
        {
            try
            {
                using var part = open();
                var copy = new MemoryStream();
                var buffer = new byte[81920];
                for (int n; (n = part.Read(buffer, 0, buffer.Length)) > 0;)
                {
                    if (copy.Length + n > LargestPart || (left -= n) < 0) throw new PackageTooLargeException();
                    copy.Write(buffer, 0, n);
                }
                return copy.ToArray();
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException or NotSupportedException) { return null; }
        }
    }
}
