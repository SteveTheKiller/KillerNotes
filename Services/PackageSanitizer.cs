using System;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Xml.Linq;

namespace KillerNotes.Services
{
    /// <summary>
    /// Cleans a rich note that came from someone else's file (.knote, .kndb) before it is stored.
    ///
    /// A XamlPackage is a zip whose XAML names its pictures by part ("./Image1.png"). Nothing in
    /// WPF stops a hand-built package from naming "\\host\share\x.png" or a web address instead,
    /// and opening the note would then fetch it: over SMB that hands the host the user's NTLM
    /// hash. So every source-like attribute that does not point inside the package is removed.
    /// The picture is lost; the note, its text and everything the package carries itself stay.
    ///
    /// Pure zip and XML work, no WPF, so it runs on any thread the import runs on.
    /// </summary>
    internal static class PackageSanitizer
    {
        private static readonly string[] SourceAttributes = ["Source", "UriSource", "ImageSource", "BaseUri", "NavigateUri"];

        /// <summary>The blob with every outside reference removed, or the same array when it had
        /// none or is not a package this can read.</summary>
        public static byte[] WithoutOutsideReferences(byte[] blob)
        {
            if (!MarkdownBlob.IsPackage(blob)) return blob;
            try
            {
                var ms = new MemoryStream();
                ms.Write(blob, 0, blob.Length);
                bool changed = false;
                using (var pkg = Package.Open(ms, FileMode.Open, FileAccess.ReadWrite))
                {
                    foreach (var part in pkg.GetParts().Where(p => p.Uri.OriginalString.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase)).ToList())
                    {
                        XDocument doc;
                        using (var read = part.GetStream(FileMode.Open, FileAccess.Read)) doc = XDocument.Load(read, LoadOptions.PreserveWhitespace);
                        var outside = OutsideReferences(doc);
                        if (outside.Count == 0) continue;
                        // A bitmap left without its source will not load, and a package that will not
                        // load is the startup crash KnoteCompatibilityTests guards against. So the whole
                        // picture goes: its UI container when it has one, else the Image itself.
                        foreach (var o in outside)
                        {
                            var owner = o.Parent;
                            if (owner == null) continue;   // already gone with an earlier holder
                            var holder = owner.AncestorsAndSelf().FirstOrDefault(e => e.Name.LocalName is "BlockUIContainer" or "InlineUIContainer")
                                      ?? owner.AncestorsAndSelf().FirstOrDefault(e => e.Name.LocalName is "Image" or "MediaElement");
                            if (holder != null) { if (holder.Parent != null) holder.Remove(); }
                            else if (o is XAttribute a) a.Remove();
                            else if (o is XElement e) e.Remove();
                        }
                        using var write = part.GetStream(FileMode.Create, FileAccess.Write);
                        doc.Save(write, SaveOptions.DisableFormatting);
                        changed = true;
                    }
                }
                return changed ? ms.ToArray() : blob;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or System.Xml.XmlException or FileFormatException or InvalidOperationException or ArgumentException)
            {
                return blob;   // unreadable here means unreadable to the editor too, which already copes
            }
        }

        /// <summary>A copy of a pasted data object whose XamlPackage has had its outside references
        /// removed and whose plain Xaml is gone when it could name one, or null when neither needed it.
        /// A crafted page or app can put a XamlPackage on the clipboard as easily as in a .knote,
        /// and WPF's native paste would load it as-is.</summary>
        public static System.Windows.IDataObject? SanitizePaste(System.Windows.IDataObject data)
        {
            byte[]? clean = CleanedPackage(data);
            // A dirty package's plain Xaml twin can name the same outside picture, so it never
            // travels with a cleaned package; on its own it goes only when it names one itself.
            bool dropXaml = clean != null || XamlNamesOutsidePicture(data);
            if (clean == null && !dropXaml) return null;
            var copy = new System.Windows.DataObject();
            foreach (string format in data.GetFormats(false))
            {
                if (clean != null && format == System.Windows.DataFormats.XamlPackage) { copy.SetData(format, new MemoryStream(clean)); continue; }
                if (dropXaml && format == System.Windows.DataFormats.Xaml) continue;
                try { copy.SetData(format, data.GetData(format, false)); }
                catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or OutOfMemoryException) { }
            }
            return copy;
        }

        // The pasted package with its outside references removed, or null when there is no
        // package, it cannot be read, or it was already clean.
        private static byte[]? CleanedPackage(System.Windows.IDataObject data)
        {
            byte[] blob;
            try
            {
                if (!data.GetDataPresent(System.Windows.DataFormats.XamlPackage)) return null;
                if (data.GetData(System.Windows.DataFormats.XamlPackage) is not Stream source) return null;
                var ms = new MemoryStream();
                if (source.CanSeek) source.Position = 0;
                source.CopyTo(ms);
                if (source.CanSeek) source.Position = 0;
                blob = ms.ToArray();
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or IOException or NotSupportedException)
            {
                return null;
            }
            byte[] clean = WithoutOutsideReferences(blob);
            return ReferenceEquals(clean, blob) ? null : clean;
        }

        // Both spellings carry a URI: the attribute (UriSource="...", or the
        // BitmapImage.UriSource="..." attached form) and the property element
        // (<BitmapImage.UriSource>...</BitmapImage.UriSource>), whose value is text.
        private static System.Collections.Generic.List<XObject> OutsideReferences(XDocument doc) =>
            doc.Descendants().Attributes()
                .Where(a => SourceAttributes.Contains(PropertyName(a.Name.LocalName)) && !IsInside(PropertyName(a.Name.LocalName), a.Value))
                .Select(a => (XObject)a)
                .Concat(doc.Descendants()
                    .Where(e => e.Name.LocalName.IndexOf('.') > 0 && SourceAttributes.Contains(PropertyName(e.Name.LocalName))
                                && e.Value.Trim().Length > 0   // <Image.Source><BitmapImage .../> holds an object, not text
                                && !IsInside(PropertyName(e.Name.LocalName), e.Value))
                    .Select(e => (XObject)e))
                .ToList();

        // The plain Xaml format is read by WPF's paste just like a package, so it is held to the
        // same rule. Xaml this cannot read is treated as dirty: the paste still has its other formats.
        private static bool XamlNamesOutsidePicture(System.Windows.IDataObject data)
        {
            try
            {
                if (!data.GetDataPresent(System.Windows.DataFormats.Xaml)) return false;
                object? raw = data.GetData(System.Windows.DataFormats.Xaml);
                string? xaml = raw as string;
                if (xaml == null && raw is Stream s)
                {
                    if (s.CanSeek) s.Position = 0;
                    xaml = new StreamReader(s).ReadToEnd();
                    if (s.CanSeek) s.Position = 0;
                }
                if (string.IsNullOrWhiteSpace(xaml)) return false;
                return OutsideReferences(XDocument.Parse(xaml)).Count > 0;
            }
            catch (System.Xml.XmlException) { return true; }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or IOException or NotSupportedException)
            {
                return false;   // the clipboard would not hand the format over, so the paste cannot use it either
            }
        }

        // "BitmapImage.UriSource" names the same property as "UriSource".
        private static string PropertyName(string localName)
        {
            int dot = localName.LastIndexOf('.');
            return dot < 0 ? localName : localName.Substring(dot + 1);
        }

        // The only pictures a package carries are its own parts, which WPF always writes as
        // "./Image1.png". Anything else, a markup extension (including the "{}" escape that turns
        // the rest into a literal path), a share, a scheme or another part name, is dropped.
        private static readonly System.Text.RegularExpressions.Regex PackageImage =
            new(@"^\./Image[0-9]+\.[A-Za-z0-9]{1,5}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        // A link the user clicks is not fetched on open, so NavigateUri only loses values that
        // WPF would resolve on its own: a file or share path, also behind the "{}" escape.
        private static bool IsInside(string property, string value)
        {
            string v = value.Trim();
            if (property == "NavigateUri")
            {
                if (v.StartsWith("{}", StringComparison.Ordinal)) v = v.Substring(2).Trim();
                return !(v.StartsWith(@"\\", StringComparison.Ordinal) || v.StartsWith("//", StringComparison.Ordinal)
                         || v.StartsWith("file:", StringComparison.OrdinalIgnoreCase));
            }
            return PackageImage.IsMatch(v);
        }
    }
}
