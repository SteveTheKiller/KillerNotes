using System.Xml.Linq;

namespace KillerNotes.Documents
{
    /// <summary>The elements KillerNotes writes into a rich note. Anything else is kept as it was
    /// read (Unknown) and written back untouched.</summary>
    internal enum NodeKind
    {
        Unknown,
        Section, Paragraph, List, ListItem, Table, TableRowGroup, TableRow, TableCell, BlockUIContainer,
        Run, Span, Bold, Italic, Underline, Hyperlink, LineBreak, InlineUIContainer, Floater, Figure, Image,
    }

    /// <summary>A picture's file exactly as stored. It is never decoded or packed again here.</summary>
    internal sealed class NotePicture(byte[] bytes, string extension)
    {
        public byte[] Bytes { get; } = bytes;

        /// <summary>The file type, lower case and without the dot.</summary>
        public string Extension { get; } = extension;
    }

    /// <summary>XAML this code keeps without reading it: a property such as Table.Columns, or an
    /// element it does not know. Pictures it names travel with it.</summary>
    internal sealed class RawXaml(XElement element, IReadOnlyDictionary<string, NotePicture>? pictures = null)
    {
        private static readonly Dictionary<string, NotePicture> None = [];

        /// <summary>Shared between documents, so it must never be changed.</summary>
        public XElement Element { get; } = element;

        /// <summary>The pictures the XAML names, under the names it uses for them.</summary>
        public IReadOnlyDictionary<string, NotePicture> Pictures { get; } = pictures ?? None;
    }

    /// <summary>
    /// One element of a rich note. A node never changes: every edit makes new nodes for what it
    /// touched and shares the rest. That makes undo a matter of keeping the old document, and lets
    /// whatever draws a note skip every block whose node is still the same object.
    /// </summary>
    internal sealed class NoteNode
    {
        private static readonly NoteNode[] NoChildren = [];
        private static readonly KeyValuePair<XName, string>[] NoAttributes = [];
        private static readonly RawXaml[] NoProperties = [];

        private NoteNode(NodeKind kind) => Kind = kind;

        private NoteNode(NoteNode from)
        {
            Kind = from.Kind;
            Children = from.Children;
            Attributes = from.Attributes;
            Properties = from.Properties;
            Text = from.Text;
            Picture = from.Picture;
            Raw = from.Raw;
        }

        public NodeKind Kind { get; private init; }
        public IReadOnlyList<NoteNode> Children { get; private init; } = NoChildren;

        /// <summary>The attributes in the order they are written, as XAML spells them.</summary>
        public IReadOnlyList<KeyValuePair<XName, string>> Attributes { get; private init; } = NoAttributes;

        /// <summary>Properties written as elements, such as Table.Columns.</summary>
        public IReadOnlyList<RawXaml> Properties { get; private init; } = NoProperties;

        /// <summary>A Run's characters. Empty for everything else.</summary>
        public string Text { get; private init; } = "";

        /// <summary>An Image's picture. Null when the note says it some way this code keeps as raw XAML.</summary>
        public NotePicture? Picture { get; private init; }

        /// <summary>The whole element, for Unknown only.</summary>
        public RawXaml? Raw { get; private init; }

        // ---- Making nodes ----

        public static NoteNode Create(NodeKind kind, params NoteNode[] children) => new(kind) { Children = children };
        public static NoteNode Run(string text) => new(NodeKind.Run) { Text = text };
        public static NoteNode Paragraph(params NoteNode[] inlines) => Create(NodeKind.Paragraph, inlines);
        public static NoteNode Image(NotePicture picture) => new(NodeKind.Image) { Picture = picture };
        public static NoteNode Unknown(RawXaml raw) => new(NodeKind.Unknown) { Raw = raw };

        internal static NoteNode Read(NodeKind kind, IReadOnlyList<KeyValuePair<XName, string>> attributes,
            IReadOnlyList<RawXaml> properties, IReadOnlyList<NoteNode> children, string text, NotePicture? picture) =>
            new(kind) { Attributes = attributes, Properties = properties, Children = children, Text = text, Picture = picture };

        // ---- Changed copies ----

        public NoteNode WithChildren(IReadOnlyList<NoteNode> children) => new(this) { Children = children };
        public NoteNode WithText(string text) => new(this) { Text = text };
        public NoteNode WithKind(NodeKind kind) => new(this) { Kind = kind };

        /// <summary>The node with one of the properties written as an element swapped for another.</summary>
        public NoteNode WithProperty(RawXaml old, RawXaml changed) =>
            new(this) { Properties = [.. Properties.Select(p => ReferenceEquals(p, old) ? changed : p)] };

        /// <summary>The node with a property set to what only an element can say. The plain value of it goes.</summary>
        public NoteNode WithProperty(string name, RawXaml value)
        {
            var bare = With(name, null);
            return new(bare) { Properties = [.. bare.Properties, value] };
        }

        /// <summary>The node with a property set to a plain value, or cleared with null. Either way
        /// the same property written as an element goes, since a note cannot hold both.</summary>
        public NoteNode With(string name, string? value)
        {
            var attributes = Attributes.ToList();
            int at = attributes.FindIndex(a => a.Key.NamespaceName.Length == 0 && a.Key.LocalName == name);
            if (value == null) { if (at >= 0) attributes.RemoveAt(at); }
            else
            {
                // A leading brace starts a markup extension in XAML, so a literal one is escaped.
                var stored = new KeyValuePair<XName, string>(name, value.StartsWith("{", StringComparison.Ordinal) ? "{}" + value : value);
                if (at >= 0) attributes[at] = stored; else attributes.Add(stored);
            }
            return new(this) { Attributes = attributes, Properties = [.. Properties.Where(p => !Names(p, name))] };
        }

        // ---- Reading ----

        /// <summary>A property's plain value, or null when it is not set here as one.</summary>
        public string? this[string name]
        {
            get
            {
                foreach (var a in Attributes)
                    if (a.Key.NamespaceName.Length == 0 && a.Key.LocalName == name)
                        return a.Value.StartsWith("{}", StringComparison.Ordinal) ? a.Value.Substring(2) : a.Value;
                return null;
            }
        }

        /// <summary>A property written as an element, or null.</summary>
        public RawXaml? Property(string name) => Properties.FirstOrDefault(p => Names(p, name));

        // Run.TextDecorations and Inline.TextDecorations are the same property.
        private static bool Names(RawXaml property, string name)
        {
            string local = property.Element.Name.LocalName;
            return local.Length > name.Length && local[local.Length - name.Length - 1] == '.' && local.EndsWith(name, StringComparison.Ordinal);
        }

        /// <summary>Every node below this one, in document order.</summary>
        public IEnumerable<NoteNode> Descendants()
        {
            foreach (var child in Children)
            {
                yield return child;
                foreach (var below in child.Descendants()) yield return below;
            }
        }
    }
}
