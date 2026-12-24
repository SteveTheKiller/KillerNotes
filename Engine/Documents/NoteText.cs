using System.Globalization;
using System.Text;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Documents
{
    /// <summary>
    /// A rich note as plain text, character for character what WPF's TextRange.Text gives for the
    /// whole document. Search, snippets and wikilinks are stored from this text, so the two have to
    /// agree. Lines end in CR LF on every system for the same reason.
    /// </summary>
    internal static class NoteText
    {
        private const string LineEnd = "\r\n";

        internal static string Of(NoteNode note)
        {
            var text = new StringBuilder();
            Blocks(note, text, LineEnd);
            return text.ToString();
        }

        /// <summary>The words inside the note's sketches. They are stored after its own text, as the Windows
        /// app does it, so that a search finds them and the first line stays the note's.</summary>
        internal static string OfSketches(NoteNode note, Func<string, Attachment?> held)
        {
            var labels = new List<string>();
            foreach (var picture in note.Descendants().Where(n => n.Kind == NodeKind.Image))
                if (Attachments.TryParseMarker(picture["ToolTip"], out _, out string hash) && held(hash) is { Kind: AttachmentKind.Sketch } sketch)
                    foreach (var o in SketchData.Deserialize(sketch.Payload))
                        if (o is { Kind: SketchKind.Text, Text: { } words } && !string.IsNullOrWhiteSpace(words)) labels.Add(words.Trim());
            return string.Join("\n", labels);
        }

        /// <param name="onlyEnd">What ends a block that is alone in its parent: a tab in a table
        /// cell with another cell after it, so a row reads as one line.</param>
        private static void Blocks(NoteNode parent, StringBuilder text, string onlyEnd = LineEnd)
        {
            string end = parent.Children.Count == 1 ? onlyEnd : LineEnd;
            for (int i = 0; i < parent.Children.Count; i++)
            {
                var block = parent.Children[i];
                switch (block.Kind)
                {
                    case NodeKind.Paragraph:
                        Inlines(block, text);
                        text.Append(end);
                        break;
                    case NodeKind.BlockUIContainer:
                        text.Append(' ').Append(end);
                        break;
                    case NodeKind.TableRow:
                        for (int cell = 0; cell < block.Children.Count; cell++)
                            Blocks(block.Children[cell], text, cell < block.Children.Count - 1 ? "\t" : LineEnd);
                        break;
                    case NodeKind.List:
                        for (int item = 0; item < block.Children.Count; item++)
                        {
                            text.Append(ListMarker.For(block, item)).Append('\t');
                            Blocks(block.Children[item], text);
                        }
                        break;
                    default:
                        Blocks(block, text);
                        break;
                }
            }
        }

        private static void Inlines(NoteNode parent, StringBuilder text)
        {
            foreach (var inline in parent.Children)
                switch (inline.Kind)
                {
                    case NodeKind.Run: text.Append(inline.Text); break;
                    case NodeKind.LineBreak: text.Append(LineEnd); break;
                    case NodeKind.InlineUIContainer or NodeKind.Image: text.Append(' '); break;
                    case NodeKind.Floater or NodeKind.Figure:
                        text.Append(LineEnd);
                        Blocks(inline, text);
                        break;
                    default: Inlines(inline, text); break;
                }
        }
    }

    /// <summary>What stands in front of a list item.</summary>
    internal static class ListMarker
    {
        internal static string For(NoteNode list, int item)
        {
            int start = int.TryParse(list["StartIndex"], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 1;
            int number = start + item;
            return list["MarkerStyle"] switch
            {
                "None" => "",
                "Circle" => "○",
                "Square" => "□",
                "Box" => "■",
                "Decimal" => number.ToString(CultureInfo.InvariantCulture) + ".",
                "LowerLatin" => Latin(number) + ".",
                "UpperLatin" => Latin(number).ToUpperInvariant() + ".",
                "LowerRoman" => Roman(number),
                "UpperRoman" => Roman(number).ToUpperInvariant(),
                _ => "•",
            };
        }

        // a to z, then aa, ab and so on.
        private static string Latin(int number)
        {
            string letters = "";
            for (int n = number; n > 0; n = (n - 1) / 26) letters = (char)('a' + (n - 1) % 26) + letters;
            return letters;
        }

        private static readonly (int Value, string Letters)[] RomanParts =
        [
            (1000, "m"), (900, "cm"), (500, "d"), (400, "cd"), (100, "c"), (90, "xc"),
            (50, "l"), (40, "xl"), (10, "x"), (9, "ix"), (5, "v"), (4, "iv"), (1, "i"),
        ];

        private static string Roman(int number)
        {
            // Roman numerals stop there, and WPF then writes the bare number with no period.
            if (number > 3999) return number.ToString(CultureInfo.InvariantCulture);
            var letters = new StringBuilder();
            foreach (var (value, part) in RomanParts)
                for (; number >= value; number -= value) letters.Append(part);
            return letters.Append('.').ToString();
        }
    }
}
