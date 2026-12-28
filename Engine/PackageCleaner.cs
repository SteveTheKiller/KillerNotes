using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using KillerFamily.Files;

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
    /// Pure zip and XML work, so it runs on any thread and any system. The same rule for the
    /// Windows clipboard is in Services/PackageSanitizer.cs.
    /// </summary>
    internal static class PackageCleaner
    {
        private static readonly string[] SourceAttributes = ["Source", "UriSource", "ImageSource", "BaseUri", "NavigateUri"];

        /// <summary>The blob with every outside reference removed, or the same array when it had
        /// none or is not a package this can read. One that nothing could look through throws
        /// PackageRefusedException.</summary>
        internal static byte[] WithoutOutsideReferences(byte[] blob)
        {
            if (!PackageParts.IsPackage(blob)) return blob;
            // Every part, whatever its name: WPF opens the one the package points at, which a
            // hand-built package can call anything.
            try { return PackageParts.Rewrite(blob, (_, part) => Cleaned(part)) ?? blob; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or ArgumentException)
            {
                return blob;   // unreadable here means unreadable to the editor too, which already copes
            }
        }

        // One part without its outside references, or null when it had none.
        private static byte[]? Cleaned(byte[] part)
        {
            XDocument doc;
            try { doc = BoundedXml.Load(new MemoryStream(part, writable: false), LoadOptions.PreserveWhitespace); }
            catch (XmlException)
            {
                // The editor opens deeper parts than this reads, so one of those must not go on to it.
                if (IsRefused(part)) throw new PackageTooDeepException();
                // A picture, or XML too broken for the editor. Only this part is passed over, so a
                // broken one cannot shield the rest.
                return null;
            }
            var outside = OutsideReferences(doc);
            if (outside.Count == 0) return null;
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
            var clean = new MemoryStream();
            doc.Save(clean, SaveOptions.DisableFormatting);
            return clean.ToArray();
        }

        // Whether a part was left unread because of its depth or its document type, whatever it is called:
        // the package can point at a part with a picture's name.
        private static bool IsRefused(byte[] part)
        {
            using var reader = XmlReader.Create(new MemoryStream(part, writable: false), new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null });
            try
            {
                while (reader.Read())
                    if (reader.NodeType == XmlNodeType.DocumentType || reader.Depth > BoundedXml.MaximumDepth) return true;
            }
            catch (XmlException) { }
            return false;
        }

        // Both spellings carry a URI: the attribute (UriSource="...", or the
        // BitmapImage.UriSource="..." attached form) and the property element
        // (<BitmapImage.UriSource>...</BitmapImage.UriSource>), whose value is text.
        internal static List<XObject> OutsideReferences(XDocument doc) =>
            doc.Descendants().Attributes()
                .Where(a => SourceAttributes.Contains(PropertyName(a.Name.LocalName)) && !IsInside(PropertyName(a.Name.LocalName), a.Value))
                .Select(a => (XObject)a)
                .Concat(doc.Descendants()
                    .Where(e => e.Name.LocalName.IndexOf('.') > 0 && SourceAttributes.Contains(PropertyName(e.Name.LocalName))
                                && e.Value.Trim().Length > 0   // <Image.Source><BitmapImage .../> holds an object, not text
                                && !IsInside(PropertyName(e.Name.LocalName), e.Value))
                    .Select(e => (XObject)e))
                .ToList();

        // "BitmapImage.UriSource" names the same property as "UriSource".
        private static string PropertyName(string localName)
        {
            int dot = localName.LastIndexOf('.');
            return dot < 0 ? localName : localName.Substring(dot + 1);
        }

        // The only pictures a package carries are its own parts, which WPF always writes as
        // "./Image1.png". Anything else, a markup extension (including the "{}" escape that turns
        // the rest into a literal path), a share, a scheme or another part name, is dropped.
        private static readonly Regex PackageImage =
            new(@"^\./Image[0-9]+\.[A-Za-z0-9]{1,5}$", RegexOptions.CultureInvariant);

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
