using System.Globalization;
using System.Text;
using System.Xml.Linq;
using KillerNotes.Services;

namespace KillerNotes.Documents
{
    /// <summary>
    /// Tells whether two saves of a note say and show the same. Their bytes cannot: Windows writes the font,
    /// size and text color of the device into every note and packs it differently each time, and the same bold
    /// word can be written in several ways. So a note is brought into one form first, and its hash is compared.
    ///
    /// Only what is listed here is left out. Whatever this code does not know counts, because a difference
    /// that is none costs a needless copy, while an edit nobody noticed would be lost.
    /// </summary>
    internal static class NoteForm
    {
        // Goes into every hash. A change to the form needs a new number, and then every note differs once.
        private const string Version = "KillerNotes form 1";

        /// <summary>What text takes from the elements around it.</summary>
        private static readonly string[] OfText = ["FontFamily", "FontSize", "FontStyle", "FontWeight", "FontStretch", "Foreground"];

        /// <summary>What a paragraph takes from the elements around it.</summary>
        private static readonly string[] OfLines = ["TextAlignment", "LineHeight", "LineStackingStrategy", "IsHyphenationEnabled"];

        private static readonly Dictionary<string, string> Standard = new(StringComparer.Ordinal)
        {
            ["FontSize"] = "13",   // the size of the note itself, in every app
            ["FontStyle"] = "Normal", ["FontWeight"] = "Normal", ["FontStretch"] = "Normal", ["TextAlignment"] = "Left",
            ["LineHeight"] = "Auto", ["LineStackingStrategy"] = "MaxHeight", ["IsHyphenationEnabled"] = "False",
            ["BaselineAlignment"] = "Baseline",
        };

        internal static string HashOf(byte[]? content, bool isMarkdown)
        {
            var form = new StringBuilder(Version);
            try
            {
                Add(form, isMarkdown ? "markdown" : "rich");
                if (isMarkdown) Add(form, MarkdownNote.Decode(content).Replace("\r\n", "\n").Replace('\r', '\n'));
                else if (content is { Length: > 0 }) new Writer(NotePackage.Read(content)).Note(form);
            }
            catch (Exception ex) when (content != null && ex is InvalidDataException or InvalidOperationException)
            {
                form = new StringBuilder(Version);
                Add(form, "unreadable");
                Add(form, Attachments.HashOf(content ?? []));
            }
            return Attachments.HashOf(Encoding.UTF8.GetBytes(form.ToString()));
        }

        // With its length in front, so that no text can look like the end of itself.
        private static void Add(StringBuilder form, string s) =>
            form.Append(s.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(s);

        /// <summary>What applies where an element stands: the settings from around it, the lines through its text
        /// and the colored ground it is on.</summary>
        private sealed record Place(Dictionary<string, string> Settings, string[] Lines, string? Behind, string? Ground, bool InLink)
        {
            internal string? this[string name] => Settings.TryGetValue(name, out string? value) ? value : null;
        }

        private sealed class Writer(NoteNode note)
        {
            // What Windows assumes for a note that does not say.
            private readonly string _font = note["FontFamily"] ?? "Segoe UI";
            private readonly string? _ink = note["Foreground"] is { } ink ? Value("Foreground", ink) : null;

            internal void Note(StringBuilder form)
            {
                var blocks = new List<(string Form, bool IsText)>();
                Blocks(note, new Place(new(StringComparer.Ordinal), [], null, null, false), blocks);
                // Windows ends a note with a line for the caret when a table, picture or rule would be its last block.
                if (blocks.Count > 0 && blocks[blocks.Count - 1].IsText && note.Children[note.Children.Count - 1] is { Kind: NodeKind.Paragraph } last && !HasContent(last) &&
                    (blocks.Count == 1 || !blocks[blocks.Count - 2].IsText)) blocks.RemoveAt(blocks.Count - 1);
                foreach (var block in blocks) form.Append(block.Form);
            }

            // A section that only passes settings on is not there.
            private void Blocks(NoteNode parent, Place place, List<(string Form, bool IsText)> blocks)
            {
                var inside = Inside(parent, place);
                foreach (var child in parent.Children)
                {
                    if (child.Kind == NodeKind.Section && Own(child).Count == 0 && child.Properties.Count == 0) { Blocks(child, inside, blocks); continue; }
                    var form = new StringBuilder();
                    Element(form, child, inside);
                    blocks.Add((form.ToString(), child.Kind == NodeKind.Paragraph && Number(Inside(child, inside)["FontSize"]) != "2"));
                }
            }

            private void Element(StringBuilder form, NoteNode node, Place place)
            {
                form.Append('(');
                Add(form, node.Kind.ToString());
                if (node.Kind == NodeKind.Unknown) { Raw(form, node.Raw); form.Append(')'); return; }
                var inside = Inside(node, place);
                var own = Own(node);
                if (node.Kind == NodeKind.Paragraph)
                {
                    foreach (string name in OfLines) if (inside[name] is { } value) own[name] = value;
                    // The size of a line without text is its height.
                    if (!HasContent(node)) foreach (string name in OfText) if (inside[name] is { } value) own[name] = value;
                }
                if (node.Picture != null && !Attachments.TryParseMarker(node["ToolTip"], out _, out _)) own["Picture"] = HashOf(node.Picture);
                // The lines of a table and the shade of its header take their color from the theme they are drawn in.
                bool grid = node.Kind is NodeKind.Table or NodeKind.TableCell, header = NoteTableStyle.Shade(node) != null;
                if (grid) own.Remove("BorderBrush");
                if (grid && NoteTableStyle.Pattern(node) is var pattern and not TableLinePattern.Solid) own["BorderBrush"] = pattern.ToString();
                if (header) own["Background"] = "Header";
                Settings(form, own);
                foreach (var property in node.Properties.Where(p => Name(p.Element) is var name && name != NoteFormat.Decorations &&
                             !(grid && name == "BorderBrush") && !(header && name == "Background")).OrderBy(p => p.Element.Name.LocalName, StringComparer.Ordinal))
                    Raw(form, property);
                if (NotePackage.HoldsInlines(node.Kind)) Line(form, node, inside);
                else if (NoteTree.Holds(node.Kind))
                {
                    var blocks = new List<(string Form, bool IsText)>();
                    Blocks(node, place, blocks);
                    foreach (var block in blocks) form.Append(block.Form);
                }
                else foreach (var child in node.Children) Element(form, child, inside);
                form.Append(')');
            }

            // ---- Text ----

            private void Line(StringBuilder form, NoteNode line, Place inside)
            {
                string look = "";
                var text = new StringBuilder();
                Inlines(line, inside);
                Flush();

                void Flush()
                {
                    if (text.Length == 0) return;
                    form.Append('(').Append(look);
                    Add(form, text.ToString());
                    form.Append(')');
                    text.Clear();
                }

                void Inlines(NoteNode parent, Place place)
                {
                    foreach (var child in parent.Children)
                    {
                        if (child.Kind == NodeKind.Run)
                        {
                            if (child.Text.Length == 0) continue;
                            string own = Look(child, Inside(child, place));
                            if (own != look) { Flush(); look = own; }
                            text.Append(child.Text.Replace("\r\n", "\n").Replace('\r', '\n'));
                        }
                        // A span that only formats is what its runs look like.
                        else if (child.Kind != NodeKind.Hyperlink && NoteInlines.IsSpan(child.Kind) && Own(child).Count == 0 &&
                                 child.Properties.All(p => Name(p.Element) == "TextDecorations")) Inlines(child, Inside(child, place));
                        else { Flush(); Element(form, child, place); }
                    }
                }
            }

            private string Look(NoteNode run, Place at)
            {
                var look = Own(run);
                foreach (string name in OfText) if (at[name] is { } value) look[name] = value;
                foreach (string name in at.Settings.Keys.Where(k => k.StartsWith("Typography.", StringComparison.Ordinal))) look[name] = at.Settings[name];

                // Up to 2.0.0 subscript was stored another way. Opening the note on Windows turns it into this one.
                if (at[Variants] is "Subscript" or "Superscript")
                {
                    look.Remove(Variants);
                    if (look.TryGetValue("BaselineAlignment", out string? shift) && shift is "Subscript" or "Superscript") { }
                    else
                    {
                        look["BaselineAlignment"] = at.Settings[Variants];
                        string size = at["FontSize"] ?? Standard["FontSize"];
                        if (double.TryParse(size, NumberStyles.Float, CultureInfo.InvariantCulture, out double points))
                            look["FontSize"] = Number((points * 2 / 3).ToString("R", CultureInfo.InvariantCulture)) ?? size;
                    }
                }

                // Every app draws the text color of a theme in its own, except dark text on a light highlight.
                bool onLight = at.Ground != null && Luminance(at.Ground) >= 0.5;
                if (at["Foreground"] is { } chosen && IsOfATheme(chosen) && !(onLight && Luminance(chosen) < 0.5)) look.Remove("Foreground");
                if (at["Foreground"] == null && onLight && !at.InLink && _ink != null && IsOfATheme(_ink) && Luminance(_ink) < 0.5) look["Foreground"] = _ink;

                if (at.Behind != null) look["Background"] = at.Behind;
                if (at.Lines.Length > 0) look[NoteFormat.Decorations] = string.Join(",", at.Lines);
                var form = new StringBuilder();
                Settings(form, look);
                foreach (var property in run.Properties.Where(p => Name(p.Element) != NoteFormat.Decorations)) Raw(form, property);
                return form.ToString();
            }

            private static bool HasContent(NoteNode paragraph) =>
                paragraph.Descendants().Any(n => n.Kind == NodeKind.Run ? n.Text.Length > 0 : !NoteInlines.IsSpan(n.Kind));

            // ---- Settings ----

            private const string Variants = NoteEditor.Variants;

            private Place Inside(NoteNode node, Place place)
            {
                var settings = new Dictionary<string, string>(place.Settings, StringComparer.Ordinal);
                bool link = place.InLink || node.Kind == NodeKind.Hyperlink;
                foreach (string name in OfText.Concat(OfLines))
                    if (NoteFormat.Own(node, name) is { } own) Set(name, Value(name, own));
                foreach (var a in node.Attributes)
                    if (a.Key.LocalName.StartsWith("Typography.", StringComparison.Ordinal)) Set(a.Key.LocalName, a.Value);
                if (link) settings.Remove("Foreground");   // a link has the color of links

                bool inline = node.Kind == NodeKind.Run || NoteInlines.IsSpan(node.Kind);
                string? ground = node["Background"] is { } g && Value("Background", g) is var color && !IsOfATheme(color) ? color : null;
                var lines = place.Lines;
                if (inline)
                    lines = [.. lines.Concat(NoteFormat.DecorationsOf(node)).Where(d => !link || d != "Underline").Distinct().OrderBy(d => d, StringComparer.Ordinal)];
                return new Place(settings, lines, inline ? ground ?? place.Behind : null, ground ?? place.Ground, link);

                void Set(string name, string value)
                {
                    if (IsStandard(name, value)) settings.Remove(name); else settings[name] = value;
                }
            }

            private bool IsStandard(string name, string value) => name switch
            {
                "FontFamily" => string.Equals(value, _font, StringComparison.OrdinalIgnoreCase),
                "Foreground" => value == _ink,
                "Typography.StandardLigatures" or "Typography.ContextualLigatures" or "Typography.ContextualAlternates" or "Typography.Kerning" => value == "True",
                _ when name.StartsWith("Typography.", StringComparison.Ordinal) => value is "False" or "Normal" or "0",
                _ => Standard.TryGetValue(name, out string? standard) && value == standard,
            };

            /// <summary>What an element sets that is its own business: neither passed on nor worked out by the app
            /// that draws it, as the direction of a line is.</summary>
            private Dictionary<string, string> Own(NoteNode node)
            {
                var own = new Dictionary<string, string>(StringComparer.Ordinal);
                bool inline = node.Kind == NodeKind.Run || NoteInlines.IsSpan(node.Kind);
                foreach (var a in node.Attributes)
                {
                    string name = a.Key.LocalName;
                    if (a.Key.Namespace == XNamespace.Xml || a.Key.Namespace == XNamespace.Xmlns || name == "FlowDirection" ||
                        OfText.Contains(name) || OfLines.Contains(name) ||
                        name.StartsWith("Typography.", StringComparison.Ordinal) || name.StartsWith("NumberSubstitution.", StringComparison.Ordinal) ||
                        inline && name is "Background" or NoteFormat.Decorations) continue;
                    string value = Value(name, a.Value);
                    if (IsStandard(name, value) || name == "Background" && IsOfATheme(value)) continue;
                    own[a.Key.ToString()] = value;
                }
                return own;
            }
        }

        private static void Settings(StringBuilder form, Dictionary<string, string> settings)
        {
            form.Append('[');
            foreach (var s in settings.OrderBy(s => s.Key, StringComparer.Ordinal)) { Add(form, s.Key); Add(form, s.Value); }
            form.Append(']');
        }

        // ---- XAML kept as it is ----

        private static string Name(XElement property) => property.Name.LocalName.Substring(property.Name.LocalName.IndexOf('.') + 1);

        private static void Raw(StringBuilder form, RawXaml? raw)
        {
            if (raw != null) Xml(raw.Element);

            void Xml(XElement x)
            {
                form.Append('(');
                Add(form, x.Name.ToString());
                Settings(form, x.Attributes().Where(a => !a.IsNamespaceDeclaration).ToDictionary(a => a.Name.ToString(),
                    a => raw.Pictures.TryGetValue(a.Value, out var picture) ? HashOf(picture) : Value(a.Name.LocalName, a.Value)));
                foreach (var child in x.Nodes())
                    if (child is XElement element) Xml(element);
                    else if (child is XText text && !string.IsNullOrWhiteSpace(text.Value)) Add(form, text.Value);
                form.Append(')');
            }
        }

        // A gray picture counts as the one it stands for.
        private static string HashOf(NotePicture picture) => MissingPicture.Read(picture.Bytes)?.Hash ?? Attachments.HashOf(picture.Bytes);

        // ---- Values ----

        private static string Value(string name, string value)
        {
            if (value.Length > 0 && value[0] == '#') return (value.Length == 7 ? "#FF" + value.Substring(1) : value).ToUpperInvariant();
            if (name is "Margin" or "Padding" or "BorderThickness")
            {
                string?[] sides = [.. value.Split(',').Select(Number)];
                if (sides.All(s => s != null))
                    return string.Join(",", sides.Length switch
                    {
                        1 => [sides[0], sides[0], sides[0], sides[0]],
                        2 => [sides[0], sides[1], sides[0], sides[1]],
                        _ => sides,
                    });
            }
            return Number(value) ?? value;
        }

        // The two frameworks print the last digits differently, and nobody sees a ten thousandth.
        private static string? Number(string? value) =>
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && Math.Abs(number) < 1e9
                ? Math.Round((decimal)number, 4).ToString("0.####", CultureInfo.InvariantCulture) : null;

        /// <summary>Black, white and the grays near them are the text and the page of some theme. All apps draw this
        /// line in the same place (Shell/Editor.Format.cs, Surface/ParagraphLayout.cs).</summary>
        private static bool IsOfATheme(string color) => Channels(color) is var (a, r, g, b) &&
            (a == 0 || Math.Max(Math.Abs(r - g), Math.Max(Math.Abs(g - b), Math.Abs(r - b))) <= 24 && Luminance(color) is < 0.2 or >= 0.6);

        private static double Luminance(string color)
        {
            static double Linear(int v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
            return Channels(color) is var (_, r, g, b) ? 0.2126 * Linear(r) + 0.7152 * Linear(g) + 0.0722 * Linear(b) : 0;
        }

        private static (int A, int R, int G, int B)? Channels(string color) =>
            color.Length == 9 && color[0] == '#' && uint.TryParse(color.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint argb)
                ? ((int)(argb >> 24), (int)(argb >> 16 & 255), (int)(argb >> 8 & 255), (int)(argb & 255)) : null;
    }
}
