using KillerNotes.Documents;

namespace KillerNotes.Surface.Tests
{
    internal static class Samples
    {
        /// <summary>A note with one of everything the surface draws.</summary>
        internal static NoteNode Everything()
        {
            static NoteNode Run(string text, string? property = null, string? value = null) =>
                property == null ? NoteNode.Run(text) : NoteNode.Run(text).With(property, value);
            static NoteNode Line(string text) => NoteNode.Paragraph(NoteNode.Run(text));
            static NoteNode Cell(string text, string? background = null) => NoteNode.Create(NodeKind.TableCell, Line(text))
                .With("BorderThickness", "0,0,1,1").With("BorderBrush", "#FF808080").With("Padding", "6,3,6,3").With("Background", background);
            static NoteNode Row(params NoteNode[] cells) => NoteNode.Create(NodeKind.TableRow, cells);
            static NoteNode Item(params NoteNode[] blocks) => NoteNode.Create(NodeKind.ListItem, blocks);

            return NoteNode.Create(NodeKind.Section,
                NoteNode.Paragraph(Run("A heading", "FontSize", "26").With("FontWeight", "Bold")),
                NoteNode.Paragraph(Run("Plain, "), Run("bold", "FontWeight", "Bold"), Run(", "), Run("italic", "FontStyle", "Italic"), Run(", "),
                    Run("underlined", "TextDecorations", "Underline"), Run(", "), Run("struck", "TextDecorations", "Strikethrough"), Run(", "),
                    Run("red", "Foreground", "#FFDD504B"), Run(", "), Run("marked", "Background", "#FFFFE066"), Run(", "),
                    Run("bigger", "FontSize", "20"), Run(" and "),
                    NoteNode.Create(NodeKind.Hyperlink, Run("a link")).With("NavigateUri", "https://example.com/")),
                Line("This line is long enough to need a second row, because the window it is drawn in is only so wide and the words keep coming."),
                Line("In the middle").With("TextAlignment", "Center"),
                NoteNode.Create(NodeKind.List, Item(Line("First")), Item(Line("Second"),
                    NoteNode.Create(NodeKind.List, Item(Line("Deeper"))).With("MarkerStyle", "Circle"))).With("MarkerStyle", "Disc"),
                NoteNode.Create(NodeKind.List, Item(Line("Nine")), Item(Line("Ten"))).With("MarkerStyle", "Decimal").With("StartIndex", "9"),
                NoteNode.Create(NodeKind.Table, NoteNode.Create(NodeKind.TableRowGroup,
                        Row(Cell("Name", "#FFE0E0E0"), Cell("What it does", "#FFE0E0E0")),
                        Row(Cell("Row one"), Cell("Text in a cell that has to wrap onto another row of the same cell to fit in it")),
                        Row(Cell("Row two"), Cell("Short"))))
                    .With("Margin", "0,6,0,6").With("BorderThickness", "1,1,0,0").With("BorderBrush", "#FF808080"),
                Line("שלום עולם, this line runs right to left").With("FlowDirection", "RightToLeft"),
                Line("The end"));
        }
    }
}
