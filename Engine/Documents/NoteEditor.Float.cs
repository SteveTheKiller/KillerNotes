using System.Globalization;

namespace KillerNotes.Documents
{
    /// <summary>
    /// Pictures that stand beside the text. As the Windows app stores them, one is a Floater at the end of a line,
    /// on one side of the page, and it takes its place from the top of that line down. Its margin is how far it
    /// stands from that side.
    /// </summary>
    internal static class NoteFloat
    {
        /// <summary>The empty space around the picture. It is part of the Floater's width.</summary>
        internal const double Gutter = 6;

        /// <summary>The room a picture leaves beside it in a table cell.</summary>
        internal const double CellRoom = 12;

        internal static bool Is(NoteNode node) => node.Kind == NodeKind.Floater && node.Descendants().Any(n => n.Kind == NodeKind.Image);

        internal static bool IsRight(NoteNode floater) => floater["HorizontalAlignment"] == "Right";

        internal static NoteNode Placed(NoteNode floater, bool right, double margin, double width) => floater
            .With("Width", Number(width + Gutter * 2)).With("HorizontalAlignment", right ? "Right" : "Left")
            .With("Margin", right ? $"0,0,{Number(margin)},0" : $"{Number(margin)},0,0,0");

        internal static NoteNode Around(params NoteNode[] picture) => NoteNode.Create(NodeKind.Floater, NoteNode.Create(NodeKind.BlockUIContainer, picture))
            .With("Padding", Number(Gutter)).With("BorderThickness", "0");

        internal static string Number(double value) => Math.Round(Math.Max(0, value), 2).ToString(CultureInfo.InvariantCulture);
    }

    // Moving and sizing pictures.
    internal sealed partial class NoteEditor
    {
        /// <summary>What the note would be with a picture somewhere else, and where the picture is then.</summary>
        internal sealed record MovedPicture(NoteNode Note, NotePosition Picture, NotePosition From);

        /// <summary>A picture beside the text of a line. It cannot stand beside the text of a table cell or beside a rule,
        /// so it goes to the nearest line above that has room for it. Null when there is none.</summary>
        /// <param name="line">The number of the block. Past the last one, the note gets empty lines down to it.</param>
        /// <param name="margin">How far it is from its side of the page.</param>
        /// <param name="width">How wide the picture is shown.</param>
        internal MovedPicture? Floated(NotePosition picture, int line, bool right, double margin, double width)
        {
            if (Lifted(picture) is not var (note, holder)) return null;
            if (line >= Blocks.Count) note = note.WithChildren([.. note.Children, .. Enumerable.Range(Blocks.Count, line + 1 - Blocks.Count).Select(_ => NoteNode.Paragraph())]);
            var blocks = NoteTree.BlocksOf(note);
            bool Takes(int at) => blocks[at].IsParagraph && !IsRule(blocks[at].Node) && NoteTree.DepthOf(note, blocks[at].Path, NodeKind.TableCell) < 0;
            while (line >= 0 && !Takes(line)) line--;
            if (line < 0) return null;
            var floater = NoteFloat.Placed(holder.Kind == NodeKind.Floater ? holder : NoteFloat.Around(Content(holder)), right, margin, width);
            return AtEndOf(note, blocks[line], line, floater, picture);
        }

        /// <summary>A picture at the end of the first line of the cell that a block is in. The column becomes wide
        /// enough for it. Null when the block is in no cell.</summary>
        internal MovedPicture? PutInCell(NotePosition picture, int block, double width)
        {
            if (block < 0 || block >= Blocks.Count || Lifted(picture) is not var (note, holder)) return null;
            var path = Blocks[block].Path;
            int depth = NoteTree.DepthOf(note, path, NodeKind.TableCell);
            if (depth < 3) return null;
            var table = NoteTree.At(note, path, depth - 3);
            var row = NoteTree.At(note, path, depth - 1);
            int column = row.Children.Take(path[depth - 1]).Sum(cell => int.TryParse(cell["ColumnSpan"], out int span) ? Math.Max(1, span) : 1);
            note = NoteTree.Replace(note, path, depth - 3, NoteTableStyle.Widened(table, column, width + NoteFloat.CellRoom));

            var cell = NoteTree.At(note, path, depth);
            if (!cell.Children.Any(n => n.Kind == NodeKind.Paragraph)) note = NoteTree.Replace(note, path, depth, cell.WithChildren([.. cell.Children, NoteNode.Paragraph()]));
            var blocks = NoteTree.BlocksOf(note);
            int line = blocks.FindIndex(b => b.IsParagraph && b.Path.Length == depth + 1 && b.Path.Take(depth).SequenceEqual(path.Take(depth)));
            return AtEndOf(note, blocks[line], line, NoteNode.Create(NodeKind.InlineUIContainer, Content(holder)), picture);
        }

        private static MovedPicture AtEndOf(NoteNode note, NoteBlock line, int number, NoteNode inline, NotePosition from) =>
            new(NoteTree.Replace(note, line.Path, line.Path.Length, line.Node.WithChildren(NoteInlines.Join(line.Node.Children, [inline]))), new(number, line.Length), from);

        private static NoteNode[] Content(NoteNode holder) =>
            holder.Kind == NodeKind.Image ? [holder]
            : holder.Children is [{ Kind: NodeKind.BlockUIContainer } inside] ? [.. inside.Children] : [.. holder.Children];

        // The note without a picture that stands in a line or beside one, and what held it. A picture in a link, or
        // with a line of its own, stays where it is, as it does on Windows.
        private (NoteNode Note, NoteNode Holder)? Lifted(NotePosition at)
        {
            if (PictureAt(at) == null || Blocks[at.Block] is not { IsParagraph: true } block) return null;
            var (before, rest) = NoteInlines.Split(block.Node.Children, at.Offset);
            var (one, after) = NoteInlines.Split(rest, 1);
            return one is [{ Kind: NodeKind.Image or NodeKind.InlineUIContainer or NodeKind.Floater } holder]
                ? (With(block, block.Node.WithChildren(NoteInlines.Join(before, after))), holder) : null;
        }

        /// <summary>Puts a picture where it was moved to. Nothing happens when that is where it was.</summary>
        internal bool Take(MovedPicture moved)
        {
            if (NoteTableStyle.Same(moved.Note, _note)) return false;
            NotePosition Kept(NotePosition p) => p.Block == moved.From.Block && p.Offset > moved.From.Offset ? new(p.Block, p.Offset - 1) : p;
            return Commit(moved.Note, Kept(Anchor), Kept(Caret));
        }

        /// <summary>What the note would be with a picture in another size. It keeps its proportions.</summary>
        /// <param name="page">How wide the page is, which a picture beside the text has to stay on.</param>
        internal NoteNode Sized(NotePosition at, double width, double page)
        {
            if (PictureAt(at) is not { } old) return _note;
            return WithHolder(at, holder =>
            {
                holder = Swap(holder, old, old.With("Width", NoteFloat.Number(width)).With("Height", null).With("MaxWidth", null));
                if (holder.Kind != NodeKind.Floater) return holder;
                bool right = NoteFloat.IsRight(holder);
                double[] margin = [.. (holder["Margin"] ?? "0").Split(',').Select(s => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double side) ? side : 0)];
                double from = margin.Length == 4 ? margin[right ? 2 : 0] : margin[0];
                return NoteFloat.Placed(holder, right, Math.Min(from, page - width - NoteFloat.Gutter * 2), width);
            });
        }

        internal bool SizePicture(NotePosition at, double width, double page) => Commit(Sized(at, width, page), Anchor, Caret);

        /// <summary>Whether what starts at a position is a picture beside the text of a line.</summary>
        internal bool IsFloat(NotePosition at) => at.Block >= 0 && at.Block < Blocks.Count && Blocks[at.Block] is { IsParagraph: true } block &&
            block.Node.Children.Any(NoteFloat.Is) && HolderAt(at) is { } holder && NoteFloat.Is(holder);

        /// <summary>Takes a picture out. The caret stays.</summary>
        internal bool RemovePicture(NotePosition at)
        {
            if (PictureAt(at) == null) return false;
            if (Lifted(at) is not var (note, _))
            {
                Select(at, at with { Offset = at.Offset + 1 });
                return DeleteSelection();
            }
            NotePosition Kept(NotePosition p) => p.Block == at.Block && p.Offset > at.Offset ? p with { Offset = p.Offset - 1 } : p;
            return Commit(note, Kept(Anchor), Kept(Caret));
        }

        // Nobody sees a picture beside the text as a part of the line, so Backspace and Delete go past it.
        private void PastFloats(int way)
        {
            var block = Blocks[Caret.Block];
            if (!block.IsParagraph || !block.Node.Children.Any(NoteFloat.Is)) return;
            int at = Caret.Offset;
            while (HolderAt(new(Caret.Block, way < 0 ? at - 1 : at)) is { } holder && NoteFloat.Is(holder)) at += way;
            Anchor = Caret = new(Caret.Block, at);
        }
    }
}
