using System.Text;
using System.Xml.Linq;
using KillerNotes.Documents;

namespace KillerNotes.Engine.Tests
{
    /// <summary>
    /// Notes in a short form, so a test can show what it starts with and what it ends with: P is a
    /// paragraph, L, I a list and its items, T, R, C a table, its rows and cells, B, S, U bold,
    /// struck and underlined text, A a link, BR a line break and X a picture.
    /// </summary>
    internal static class Notes
    {
        internal static NoteNode From(string note) =>
            NoteNode.Create(NodeKind.Section, [.. XElement.Parse("<N>" + note + "</N>", LoadOptions.PreserveWhitespace).Elements().Select(Block)]);

        private static NoteNode Block(XElement x)
        {
            NoteNode[] Below() => [.. x.Elements().Select(Block)];
            return x.Name.LocalName switch
            {
                "P" => NoteNode.Paragraph([.. x.Nodes().Select(Inline)]),
                "L" => NoteNode.Create(NodeKind.List, Below()).With("MarkerStyle", "Disc"),
                "I" => NoteNode.Create(NodeKind.ListItem, Below()),
                "T" => NoteNode.Create(NodeKind.Table, NoteNode.Create(NodeKind.TableRowGroup, Below())),
                "R" => NoteNode.Create(NodeKind.TableRow, Below()),
                "C" => NoteNode.Create(NodeKind.TableCell, Below()),
                _ => throw new ArgumentException(x.Name.LocalName),
            };
        }

        private static NoteNode Inline(XNode x) => x switch
        {
            XText t => NoteNode.Run(t.Value),
            XElement { Name.LocalName: "BR" } => NoteNode.Create(NodeKind.LineBreak),
            XElement { Name.LocalName: "A" } a => NoteNode.Create(NodeKind.Hyperlink, [.. a.Nodes().Select(Inline)]).With("NavigateUri", "https://example.com/"),
            XElement e => Formatted(e),
            _ => throw new ArgumentException(x.ToString()),
        };

        private static NoteNode Formatted(XElement e) => e.Name.LocalName switch
        {
            "B" => NoteNode.Run(e.Value).With("FontWeight", "Bold"),
            "S" => NoteNode.Run(e.Value).With("TextDecorations", "Strikethrough"),
            "U" => NoteNode.Run(e.Value).With("TextDecorations", "Underline"),
            _ => throw new ArgumentException(e.Name.LocalName),
        };

        /// <summary>The short form of a note. Empty runs are left out, since nobody can see them.</summary>
        internal static string Show(NoteNode note)
        {
            var text = new StringBuilder();
            foreach (var block in note.Children) Show(block, text);
            return text.ToString();
        }

        private static void Show(NoteNode n, StringBuilder text)
        {
            if (n.Kind == NodeKind.Run)
            {
                if (n.Text.Length == 0) return;
                var tags = new List<string>();
                if (n["FontWeight"] == "Bold") tags.Add("B");
                if (NoteFormat.DecorationsOf(n).Contains("Strikethrough")) tags.Add("S");
                if (NoteFormat.DecorationsOf(n).Contains("Underline")) tags.Add("U");
                foreach (string t in tags) text.Append('<').Append(t).Append('>');
                text.Append(n.Text);
                foreach (string t in Enumerable.Reverse(tags)) text.Append("</").Append(t).Append('>');
                return;
            }
            string name = n.Kind switch
            {
                NodeKind.Paragraph => "P", NodeKind.List => n["MarkerStyle"] == "Decimal" ? "N" : "L", NodeKind.ListItem => "I", NodeKind.Table => "T",
                NodeKind.TableRow => "R", NodeKind.TableCell => "C", NodeKind.Hyperlink => "A", NodeKind.LineBreak => "BR", NodeKind.InlineUIContainer => "X", _ => "",
            };
            if (name is "BR" or "X") { text.Append('<').Append(name).Append("/>"); return; }
            if (name.Length > 0) text.Append('<').Append(name).Append('>');
            foreach (var child in n.Children) Show(child, text);
            if (name.Length > 0) text.Append("</").Append(name).Append('>');
        }
    }
}
