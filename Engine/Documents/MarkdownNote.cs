using System.Text;
using KillerNotes.Services;

namespace KillerNotes.Documents
{
    /// <summary>
    /// The source text of a markdown note as a document and as stored bytes. It is stored as a rich
    /// note with one paragraph for each line, so that versions from before markdown notes can open
    /// it, and it comes back exactly as it was typed. Services/MarkdownBlob.cs does the same with WPF.
    /// </summary>
    internal static class MarkdownNote
    {
        internal static NoteNode ToNote(string text) => NoteNode.Create(NodeKind.Section,
            [.. text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(line =>
                (line.Length > 0 ? NoteNode.Paragraph(NoteNode.Run(line)) : NoteNode.Paragraph()).With("Margin", "0,0,0,0"))]);

        /// <summary>The source text in a document, formatting aside. Throws for what text cannot hold,
        /// such as a picture, so that a save never loses one without a word.</summary>
        internal static string TextOf(NoteNode note) => string.Join("\n", note.Children.Select(Block));

        private static string Block(NoteNode block) => block.Kind switch
        {
            NodeKind.Paragraph => string.Concat(block.Children.Select(Inline)),
            NodeKind.Section or NodeKind.List or NodeKind.ListItem or NodeKind.Table or NodeKind.TableRowGroup or NodeKind.TableCell => TextOf(block),
            NodeKind.TableRow => string.Join("\t", block.Children.Select(Block)),
            _ => throw new InvalidOperationException("Markdown cannot hold this."),
        };

        private static string Inline(NoteNode inline) => inline.Kind switch
        {
            NodeKind.Run => inline.Text,
            NodeKind.LineBreak => "\n",
            _ when NoteInlines.IsSpan(inline.Kind) => string.Concat(inline.Children.Select(Inline)),
            _ => throw new InvalidOperationException("Markdown cannot hold this."),
        };

        internal static byte[] Encode(string text) => NotePackage.Write(ToNote(text));

        /// <summary>Notes from the first version with markdown are the plain bytes of the text.</summary>
        internal static string Decode(byte[]? blob)
        {
            if (blob == null || blob.Length == 0) return "";
            return PackageParts.IsPackage(blob) ? TextOf(NotePackage.Read(blob)) : new UTF8Encoding(false).GetString(blob);
        }
    }
}
