using System.Collections.Generic;

namespace KillerNotes.Documents
{
    /// <summary>
    /// The pictures a note's sketches were numbered over before 1.6.0, in that numbering. The walk is the Windows app's own
    /// (Services/Sketch.cs, WalkBlocks with legacy set): a picture on its own line or straight in a line counts, also in a
    /// list or a table, and one in a section, a span or a floater never did. The note itself is the outermost section.
    /// </summary>
    internal static class LegacySketches
    {
        /// <summary>The paths of the counted pictures, the first one numbered 0.</summary>
        internal static List<int[]> Pictures(NoteNode note)
        {
            var found = new List<int[]>();
            Blocks(note, [], found);
            return found;
        }

        private static void Blocks(NoteNode parent, List<int> path, List<int[]> found)
        {
            for (int i = 0; i < parent.Children.Count; i++)
            {
                var block = parent.Children[i];
                path.Add(i);
                switch (block.Kind)
                {
                    case NodeKind.BlockUIContainer:
                        Picture(block, path, found);
                        break;
                    case NodeKind.Paragraph:
                        for (int j = 0; j < block.Children.Count; j++)
                            if (block.Children[j].Kind == NodeKind.InlineUIContainer)
                            {
                                path.Add(j);
                                Picture(block.Children[j], path, found);
                                path.RemoveAt(path.Count - 1);
                            }
                        break;
                    case NodeKind.List or NodeKind.ListItem or NodeKind.Table or NodeKind.TableRowGroup or NodeKind.TableRow or NodeKind.TableCell:
                        Blocks(block, path, found);
                        break;
                }
                path.RemoveAt(path.Count - 1);
            }
        }

        // A container holds one picture, as WPF's held one child.
        private static void Picture(NoteNode container, List<int> path, List<int[]> found)
        {
            if (container.Children is [{ Kind: NodeKind.Image }]) found.Add([.. path, 0]);
        }
    }
}
