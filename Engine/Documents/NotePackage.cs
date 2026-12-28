using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using KillerFamily.Files;

namespace KillerNotes.Documents
{
    /// <summary>
    /// Reads and writes the XamlPackage a rich note is stored in, with zip and XML only, so it works
    /// where WPF does not. What it writes is what WPF writes, down to the order of the attributes.
    ///
    /// A note it cannot read throws InvalidDataException. The caller must then leave the stored note
    /// alone: saving whatever is on screen would replace a note nobody has seen.
    /// </summary>
    internal static class NotePackage
    {
        private const string EntryRelationship = "http://schemas.microsoft.com/wpf/2005/10/xaml/entry";
        private const string ComponentRelationship = "http://schemas.microsoft.com/wpf/2005/10/xaml/component";
        private const long LargestPart = 256L * 1024 * 1024;

        /// <summary>Deeper than any real note nests, and shallow enough that a crafted one cannot
        /// exhaust the stack.</summary>
        private const int DeepestNesting = 200;

        private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/package/2006/relationships";
        private static readonly XNamespace Types = "http://schemas.openxmlformats.org/package/2006/content-types";
        private static readonly Regex PictureName = new(@"^\./(Image[0-9]+\.([A-Za-z0-9]{1,5}))$", RegexOptions.CultureInvariant);

        // ---- Reading ----

        internal static NoteNode Read(byte[] package) => Read(() => new Reader(package));

        /// <summary>A note's XAML by itself, whose pictures come from <paramref name="picture"/> by the address the XAML
        /// has for them. Null stands for an address that is none.</summary>
        internal static NoteNode ReadText(byte[] xaml, Func<string, NotePicture?> picture) => Read(() => new Reader(xaml, picture));

        private static NoteNode Read(Func<Reader> reader)
        {
            try { return reader().Note(); }
            catch (Exception ex) when (ex is XmlException or IOException or FormatException or NotSupportedException)
            {
                throw new InvalidDataException(ex.Message, ex);
            }
        }

        private sealed class Reader
        {
            private readonly Dictionary<string, ZipArchiveEntry> _parts = new(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, NotePicture> _pictures = new(StringComparer.OrdinalIgnoreCase);
            private readonly string _folder = "";
            private readonly byte[] _xaml;
            private readonly Func<string, NotePicture?> _find;

            internal Reader(byte[] xaml, Func<string, NotePicture?> find) => (_xaml, _find) = (xaml, find);

            internal Reader(byte[] package)
            {
                var zip = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
                foreach (var entry in zip.Entries)
                {
                    string name = "/" + entry.FullName;
                    if (_parts.ContainsKey(name)) throw new InvalidDataException("Two parts share the name " + name + ".");
                    _parts.Add(name, entry);
                }
                var links = Xml(Bytes(Part("/_rels/.rels"))).Root!.Elements(Rel + "Relationship")
                    .Where(r => (string?)r.Attribute("Type") == EntryRelationship).ToList();
                if (links.Count != 1 || (string?)links[0].Attribute("Target") is not { Length: > 0 } target)
                    throw new InvalidDataException("The package does not name one document.");
                string document = target[0] == '/' ? target : "/" + target;
                _folder = document.Substring(0, document.LastIndexOf('/') + 1);
                _xaml = Bytes(Part(document));
                _find = InPackage;
            }

            internal NoteNode Note()
            {
                var root = Xml(_xaml).Root!;
                if (root.Name != Wpf + "Section") throw new InvalidDataException("The document is not a note.");
                return NoteTree.WithoutEmpty(Node(root, 0));
            }

            private ZipArchiveEntry Part(string name) =>
                _parts.TryGetValue(name, out var part) ? part : throw new InvalidDataException("The package has no part " + name + ".");

            // Only pictures that belong to the note. A share or a web address is never opened.
            private NotePicture Picture(string source) => _find(source) ??
                throw new InvalidDataException(PictureName.IsMatch(source) ? "The package has no part " + source + "." : "A picture points outside the note.");

            private NotePicture? InPackage(string source)
            {
                var m = PictureName.Match(source);
                if (!m.Success || !_parts.TryGetValue(_folder + m.Groups[1].Value, out var part)) return null;
                if (!_pictures.TryGetValue(part.FullName, out var picture))
                    _pictures[part.FullName] = picture = new NotePicture(Bytes(part), m.Groups[2].Value.ToLowerInvariant());
                return picture;
            }

            private RawXaml Raw(XElement x, int depth)
            {
                RefuseDeeper(x, depth);
                Dictionary<string, NotePicture>? pictures = null;
                foreach (var a in x.DescendantsAndSelf().Attributes())
                    if (_find(a.Value) is { } picture) (pictures ??= [])[a.Value] = picture;
                return new RawXaml(new XElement(x), pictures);
            }

            // Without a call for each level, because copying and writing an element have one and run out of stack.
            private static void RefuseDeeper(XElement x, int depth)
            {
                for (var at = x; ;)
                {
                    if (depth > DeepestNesting) throw new InvalidDataException("The note is nested too deeply.");
                    if (at.Elements().FirstOrDefault() is { } inner) { at = inner; depth++; continue; }
                    while (at != x && !at.ElementsAfterSelf().Any()) { at = at.Parent!; depth--; }
                    if (at == x) return;
                    at = at.ElementsAfterSelf().First();
                }
            }

            private NoteNode Node(XElement x, int depth)
            {
                if (depth > DeepestNesting) throw new InvalidDataException("The note is nested too deeply.");
                if (x.Name.Namespace != Wpf || !Enum.TryParse(x.Name.LocalName, out NodeKind kind) ||
                    kind == NodeKind.Unknown || kind.ToString() != x.Name.LocalName)
                    return NoteNode.Unknown(Raw(x, depth));

                NotePicture? picture = null;
                var attributes = new List<KeyValuePair<XName, string>>();
                foreach (var a in x.Attributes())
                    // Not how WPF writes a picture, but it reads one written so.
                    if (kind == NodeKind.Image && a.Name == "Source" && _find(a.Value) is { } shown) picture = shown;
                    else if (a.Name != "xmlns") attributes.Add(new(a.Name, a.Value));

                var children = new List<NoteNode>();
                var properties = new List<RawXaml>();
                var text = new StringBuilder();
                foreach (var child in x.Nodes())
                    switch (child)
                    {
                        case XText t when kind == NodeKind.Run: text.Append(t.Value); break;
                        // Text straight inside a paragraph or span is a run without its tag.
                        case XText t when HoldsInlines(kind): children.Add(NoteNode.Run(t.Value)); break;
                        case XText t when !string.IsNullOrWhiteSpace(t.Value): throw new InvalidDataException("Text inside " + kind + ".");
                        case XElement e when kind == NodeKind.Image && e.Name == Wpf + "Image.Source" && PlainSource(e) is { } source:
                            picture = Picture(source);
                            break;
                        case XElement e when e.Name.LocalName.IndexOf('.') >= 0: properties.Add(Raw(e, depth + 1)); break;
                        case XElement e when kind == NodeKind.Run: throw new InvalidDataException("An element inside a run: " + e.Name.LocalName);
                        case XElement e: children.Add(Node(e, depth + 1)); break;
                    }
                return NoteNode.Read(kind, attributes, properties, children, text.ToString(), picture);
            }

            /// <summary>The picture's address when its source is written the way WPF writes it.</summary>
            private static string? PlainSource(XElement source)
            {
                if (source.HasAttributes || source.Elements().Count() != 1 || source.Element(Wpf + "BitmapImage") is not { IsEmpty: true } bitmap) return null;
                return bitmap.Attributes().All(a => a.Name == "UriSource" || (a.Name == "CacheOption" && a.Value == "OnLoad"))
                    ? (string?)bitmap.Attribute("UriSource") ?? "" : null;
            }

            private static XDocument Xml(byte[] part)
            {
                using var reader = XmlReader.Create(new MemoryStream(part),
                    new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CheckCharacters = false });
                return BoundedXml.Load(reader, LoadOptions.PreserveWhitespace);
            }

            private static byte[] Bytes(ZipArchiveEntry part)
            {
                using var from = part.Open();
                var to = new MemoryStream();
                var buffer = new byte[81920];
                for (int n; (n = from.Read(buffer, 0, buffer.Length)) > 0;)
                {
                    // Counted while unpacking: the size a zip declares is not to be trusted.
                    if (to.Length + n > LargestPart) throw new InvalidDataException("A part is too large.");
                    to.Write(buffer, 0, n);
                }
                return to.ToArray();
            }
        }

        internal static bool HoldsInlines(NodeKind kind) => kind is NodeKind.Paragraph or NodeKind.Span or
            NodeKind.Bold or NodeKind.Italic or NodeKind.Underline or NodeKind.Hyperlink;

        // ---- Writing ----

        /// <summary>The note's XAML by itself, with the address <paramref name="addressOf"/> gives each picture.</summary>
        internal static byte[] WriteText(NoteNode note, Func<NotePicture, string> addressOf)
        {
            if (note.Kind != NodeKind.Section) throw new ArgumentException("A note is a Section.", nameof(note));
            var xaml = new MemoryStream();
            // Line endings as character codes: the next reader would turn a bare CR into LF.
            using (var w = XmlWriter.Create(xaml, new XmlWriterSettings
                   { OmitXmlDeclaration = true, Encoding = new UTF8Encoding(false), NewLineHandling = NewLineHandling.Entitize }))
                WriteNode(w, note, addressOf, root: true);
            return xaml.ToArray();
        }

        internal static byte[] Write(NoteNode note)
        {
            var parts = new PictureParts();
            byte[] xaml = WriteText(note, parts.AddressOf);
            var output = new MemoryStream();
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            {
                void Put(string name, byte[] bytes, CompressionLevel level)
                {
                    using var s = zip.CreateEntry(name, level).Open();
                    s.Write(bytes, 0, bytes.Length);
                }
                Put("Xaml/Document.xaml", xaml, CompressionLevel.Optimal);
                Put("_rels/.rels", Relationships([("/Xaml/Document.xaml", EntryRelationship)]), CompressionLevel.Optimal);
                // Pictures are packed already, so they are stored as they are.
                foreach (var (name, picture) in parts.All) Put("Xaml/" + name, picture.Bytes, CompressionLevel.NoCompression);
                if (parts.All.Count > 0)
                    Put("Xaml/_rels/Document.xaml.rels", Relationships(parts.All.Select(p => ("/Xaml/" + p.Name, ComponentRelationship))), CompressionLevel.Optimal);
                Put("[Content_Types].xml", ContentTypes(parts.All.Select(p => p.Picture.Extension).Distinct()), CompressionLevel.Optimal);
            }
            return output.ToArray();
        }

        /// <summary>The picture files of the note being written, each stored once.</summary>
        private sealed class PictureParts
        {
            private readonly Dictionary<string, string> _names = [];
            private readonly Dictionary<NotePicture, string> _known = [];
            internal List<(string Name, NotePicture Picture)> All { get; } = [];

            internal string AddressOf(NotePicture picture)
            {
                if (_known.TryGetValue(picture, out string? address)) return address;
                using var sha = SHA256.Create();
                string key = picture.Extension + Convert.ToBase64String(sha.ComputeHash(picture.Bytes));
                if (!_names.TryGetValue(key, out string? name))
                {
                    _names[key] = name = "Image" + (All.Count + 1) + "." + picture.Extension;
                    All.Add((name, picture));
                }
                return _known[picture] = "./" + name;
            }
        }

        private static void WriteNode(XmlWriter w, NoteNode n, Func<NotePicture, string> addressOf, bool root = false)
        {
            if (n.Kind == NodeKind.Unknown) { WriteRaw(w, n.Raw!, addressOf); return; }
            w.WriteStartElement(n.Kind.ToString(), Wpf.NamespaceName);
            if (root)
            {
                w.WriteAttributeString("xmlns", Wpf.NamespaceName);   // first, where WPF puts it
                if (!n.Attributes.Any(a => a.Key == XNamespace.Xml + "space")) w.WriteAttributeString("xml", "space", null, "preserve");
            }
            foreach (var a in n.Attributes)
                if (a.Key.Namespace == XNamespace.Xml) w.WriteAttributeString("xml", a.Key.LocalName, null, a.Value);
                else if (a.Key.Namespace == XNamespace.Xmlns) w.WriteAttributeString("xmlns", a.Key.LocalName, null, a.Value);
                else w.WriteAttributeString(a.Key.LocalName, a.Key.NamespaceName, Writable(a.Value));
            foreach (var p in n.Properties) WriteRaw(w, p, addressOf);
            if (n.Picture != null)
            {
                w.WriteStartElement("Image.Source", Wpf.NamespaceName);
                w.WriteStartElement("BitmapImage", Wpf.NamespaceName);
                w.WriteAttributeString("UriSource", addressOf(n.Picture));
                w.WriteAttributeString("CacheOption", "OnLoad");
                w.WriteEndElement();
                w.WriteEndElement();
            }
            // WPF drops a lone CR on load, joining two lines. Its own save writes every ending as LF.
            if (n.Text.Length > 0) w.WriteString(Writable(n.Text.Replace("\r\n", "\n").Replace('\r', '\n')));
            foreach (var child in n.Children) WriteNode(w, child, addressOf);
            if (n.Kind is NodeKind.LineBreak or NodeKind.Image) w.WriteEndElement(); else w.WriteFullEndElement();
        }

        private static void WriteRaw(XmlWriter w, RawXaml raw, Func<NotePicture, string> addressOf)
        {
            if (raw.Pictures.Count == 0) { raw.Element.WriteTo(w); return; }
            // Pictures are numbered afresh on every write, so the names inside have to follow.
            var copy = new XElement(raw.Element);
            foreach (var a in copy.DescendantsAndSelf().Attributes())
                if (raw.Pictures.TryGetValue(a.Value, out var picture)) a.Value = addressOf(picture);
            copy.WriteTo(w);
        }

        /// <summary>Text without the characters XML cannot hold, which would make the note unreadable.</summary>
        private static string Writable(string s)
        {
            StringBuilder? sb = null;
            for (int i = 0; i < s.Length; i++)
            {
                if (i + 1 < s.Length && XmlConvert.IsXmlSurrogatePair(s[i + 1], s[i])) { sb?.Append(s, i, 2); i++; }
                else if (XmlConvert.IsXmlChar(s[i])) sb?.Append(s[i]);
                else (sb ??= new StringBuilder(s, 0, i, s.Length)).Append('�');
            }
            return sb?.ToString() ?? s;
        }

        private static byte[] Relationships(IEnumerable<(string Target, string Type)> items)
        {
            int id = 0;
            return Utf8(new XElement(Rel + "Relationships", items.Select(i => new XElement(Rel + "Relationship",
                new XAttribute("Type", i.Type), new XAttribute("Target", i.Target), new XAttribute("Id", "R" + ++id)))));
        }

        private static byte[] ContentTypes(IEnumerable<string> extensions)
        {
            var root = new XElement(Types + "Types");
            void Add(string extension, string type) => root.Add(new XElement(Types + "Default",
                new XAttribute("Extension", extension), new XAttribute("ContentType", type)));
            Add("xaml", "application/vnd.ms-wpf.xaml+xml");
            Add("rels", "application/vnd.openxmlformats-package.relationships+xml");
            foreach (string e in extensions)
                Add(e, e switch { "jpg" => "image/jpeg", "tif" => "image/tiff", _ => "image/" + e });
            return Utf8(root);
        }

        private static byte[] Utf8(XElement root)
        {
            var ms = new MemoryStream();
            using (var w = XmlWriter.Create(ms, new XmlWriterSettings { Encoding = new UTF8Encoding(false) })) root.Save(w);
            return ms.ToArray();
        }
    }
}
