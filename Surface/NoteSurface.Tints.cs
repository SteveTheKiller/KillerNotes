using System.Runtime.CompilerServices;
using Avalonia.Media;
using KillerNotes.Documents;

namespace KillerNotes.Surface
{
    /// <summary>A color over part of a line, in place of the one the note gives it.</summary>
    internal readonly record struct NoteTint(int Start, int Length, IBrush Brush)
    {
        /// <summary>The colors of a line after an edit in it, until it has new ones: those before the edit stay, those
        /// after it move along, and what was typed has none.</summary>
        internal static NoteTint[] Moved(IReadOnlyList<NoteTint> tints, string was, string now)
        {
            int head = was.AsSpan().CommonPrefixLength(now), tail = 0;
            while (tail < Math.Min(was.Length, now.Length) - head && was[^(tail + 1)] == now[^(tail + 1)]) tail++;
            var moved = new List<NoteTint>();
            foreach (var tint in tints)
            {
                int end = tint.Start + tint.Length, after = Math.Max(tint.Start, was.Length - tail);
                if (tint.Start < head) moved.Add(tint with { Length = Math.Min(end, head) - tint.Start });
                if (end > after) moved.Add(tint with { Start = after + now.Length - was.Length, Length = end - after });
            }
            return [.. moved];
        }
    }

    // Colors that are drawn and never stored: the syntax colors of a note with code in it. A line keeps them for as long
    // as it is the same object, which is until an edit changes it.
    internal sealed partial class NoteSurface
    {
        private readonly ConditionalWeakTable<NoteNode, NoteTint[]> _tints = [];

        internal IReadOnlyList<NoteTint> TintsOf(NoteNode line) => _tints.TryGetValue(line, out var tints) ? tints : [];

        /// <summary>Gives lines their colors, in order and without overlaps. An empty list takes them off.</summary>
        internal void Tint(IReadOnlyCollection<(NoteNode Line, NoteTint[] Tints)> lines)
        {
            var changed = new HashSet<NoteNode>(ReferenceEqualityComparer.Instance);
            foreach (var (line, tints) in lines)
            {
                if (TintsOf(line).SequenceEqual(tints)) continue;
                changed.Add(line);
                if (tints.Length == 0) _tints.Remove(line); else _tints.AddOrUpdate(line, tints);
            }
            if (changed.Count == 0) return;
            for (int i = 0; i < _blocks.Count; i++)
                if (!_blocks[i].IsGuess && (changed.Contains(_blocks[i].Node) || (_blocks[i].Node.Kind != NodeKind.Paragraph && _blocks[i].Node.Descendants().Any(changed.Contains))))
                    Again(i, Enough(_tops[i]));
            if (_blocks.Count > 0) Stack();
            InvalidateArrange();
            InvalidateVisual();
        }
    }
}
