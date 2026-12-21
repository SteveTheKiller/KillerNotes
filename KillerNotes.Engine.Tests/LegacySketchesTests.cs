using System.Linq;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>Before 1.6.0 a note kept its sketches by number, counted over its pictures the way that version walked
    /// them: pictures on their own line and in lines, also in lists and tables, but none in a section, a span or a
    /// floater. Taking such a note over hangs each sketch on the picture that number was counted on.</summary>
    public sealed class LegacySketchesTests
    {
        private static NoteNode Picture(string name) => NoteNode.Image(new NotePicture([1], "png")).With("Name", name);

        private static NoteNode Inline(string name) => NoteNode.Create(NodeKind.InlineUIContainer, Picture(name));

        [Fact]
        public void TheOldCountTakesThePicturesThatVersionReached()
        {
            var note = NoteNode.Create(NodeKind.Section,
                NoteNode.Create(NodeKind.BlockUIContainer, Picture("a")),
                NoteNode.Paragraph([NoteNode.Run("x"), Inline("b"), NoteNode.Create(NodeKind.Span, Inline("in span"))]),
                NoteNode.Create(NodeKind.Section, NoteNode.Create(NodeKind.BlockUIContainer, Picture("in section"))),
                NoteNode.Create(NodeKind.List, NoteNode.Create(NodeKind.ListItem, NoteNode.Paragraph([Inline("c")]))),
                NoteNode.Paragraph([NoteNode.Create(NodeKind.Floater, NoteNode.Paragraph([Inline("in floater")]))]),
                NoteNode.Create(NodeKind.Table, NoteNode.Create(NodeKind.TableRowGroup, NoteNode.Create(NodeKind.TableRow,
                    NoteNode.Create(NodeKind.TableCell, NoteNode.Create(NodeKind.BlockUIContainer, Picture("d")))))),
                NoteNode.Paragraph([Inline("e")]));

            var counted = LegacySketches.Pictures(note).Select(path => NoteTree.At(note, path, path.Length)["Name"]);

            Assert.Equal(["a", "b", "c", "d", "e"], counted);
        }
    }
}
