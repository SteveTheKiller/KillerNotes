using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using KillerNotes.Documents;

namespace KillerNotes.Surface
{
    // The lines under misspelled words. They are drawn and never stored. Only a line of the note that is drawn is
    // checked, and then not again for as long as it is the same object, which is until an edit changes it.
    internal sealed partial class NoteSurface
    {
        private static readonly ImmutablePen Wrong = new(new ImmutableSolidColorBrush(Color.FromRgb(0xE8, 0x11, 0x23)), 1);

        private readonly ConditionalWeakTable<NoteNode, IReadOnlyList<(int Start, int Length)>> _spelling = [];
        private NoteNode _spelled;
        private bool _typing;

        /// <summary>Finds the misspelled words in the text of a line. Null when spelling is not checked.</summary>
        internal Func<string, IReadOnlyList<(int Start, int Length)>>? Misspelled
        {
            get;
            set
            {
                field = value;
                _spelling.Clear();
                InvalidateVisual();
            }
        }

        /// <summary>A word that is being typed is not wrong yet.</summary>
        private void FollowTyping()
        {
            _typing = !ReferenceEquals(_spelled, Editor.Note);
            _spelled = Editor.Note;
        }

        private void DrawSpelling(DrawingContext context, PlacedBlock place, Point at, int block)
        {
            // What is shown can be other text than the note's: one being looked at, or one being composed.
            if (Misspelled == null || _preview != null || place.Text == null || IsComposed(block)) return;
            var line = Editor.Blocks[block].Node;
            if (!_spelling.TryGetValue(line, out var words)) _spelling.Add(line, words = Misspelled(NoteInlines.Text(line)));
            at += place.Rect.Position;
            foreach (var (start, length) in words)
            {
                if (_typing && IsFocused && Editor.Caret is var caret && caret.Block == block && caret.Offset > start && caret.Offset <= start + length) continue;
                double baseline = place.Text.BaselineAt(start), top = double.NaN;
                foreach (var part in place.Text.Range(start, start + length))
                {
                    if (double.IsNaN(top)) top = part.Y;
                    double y = at.Y + part.Y + baseline - top + 2;   // a word can go on in the next row
                    if (y < -4 || y > _viewport.Height) continue;
                    DrawWave(context, at.X + part.X, at.X + part.Right, Math.Round(y) + 0.5);
                }
            }
        }

        private static void DrawWave(DrawingContext context, double from, double to, double y)
        {
            var wave = new StreamGeometry();
            using (var line = wave.Open())
            {
                line.BeginFigure(new(from, y + 2), false);
                bool up = true;
                for (double x = from + 2; x < to; x += 2, up = !up) line.LineTo(new(x, up ? y : y + 2));
                line.EndFigure(false);
            }
            context.DrawGeometry(null, Wrong, wave);
        }
    }
}
