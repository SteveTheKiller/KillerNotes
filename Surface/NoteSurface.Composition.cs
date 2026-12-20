using System.Globalization;
using Avalonia;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Media;
using KillerNotes.Documents;

namespace KillerNotes.Surface
{
    // Typed text and input methods. Text still being composed is laid out as if it were in the note,
    // which wraps the line as it will be, but the note itself only gets what is committed.
    internal sealed partial class NoteSurface
    {
        private Composer _composer = null!;
        private string? _compose;
        private int _composeCaret;
        private bool _typesOver;   // the Insert key: a typed character takes the place of the next one in its line

        protected override void OnTextInput(TextInputEventArgs e)
        {
            base.OnTextInput(e);
            if (e.Handled || !IsOwn(e) || e.Text is not { Length: > 0 } typed) return;
            // Enter, Backspace and the like also come as characters. They were dealt with as keys,
            // except that the Enter of an on-screen keyboard is only ever the character \n.
            string text = string.Concat(typed.Where(c => !char.IsControl(c) || c == '\n' || (c == '\t' && typed.Length > 1)));
            e.Handled = true;
            if (text.Length == 0) return;
            _column = null;
            _compose = null;
            int expected = _composer.Selection.Start + typed.Length;
            if (_typesOver && !IsReadOnly && !Editor.HasSelection && text != "\n")
            {
                var (from, to) = (Editor.Caret, Editor.Caret);
                for (int i = new StringInfo(text).LengthInTextElements; i > 0 && to.Offset < Editor.Blocks[to.Block].Length; i--) to = Step(to, 1);
                if (to.Block == from.Block && to != from) Editor.Select(from, to);
            }
            Editor.Insert(text);
            _composer.Typed(expected);
        }

        private void Compose(string? text, int? caret)
        {
            if (IsReadOnly) return;
            if (string.IsNullOrEmpty(text))
            {
                if (_compose == null) return;
                _compose = null;
            }
            else
            {
                if (_compose == null && Editor.HasSelection) Editor.DeleteSelection();   // as typing would
                _compose = text;
                _composeCaret = Math.Clamp(caret ?? text.Length, 0, text.Length);
            }
            _caretOn = _followCaret = true;
            Refresh();
        }

        private NoteNode Composed()
        {
            if (_compose == null) return Editor.Note;
            var block = Editor.Blocks[Editor.Caret.Block];
            if (!block.IsParagraph) return Editor.Note;
            return NoteTree.Replace(Editor.Note, block.Path, block.Path.Length,
                block.Node.WithChildren(NoteInlines.Insert(block.Node.Children, Editor.Caret.Offset, _compose)));
        }

        private bool IsComposed(int block) => _compose != null && block == Editor.Caret.Block && Editor.Blocks[block].IsParagraph;

        // Between places in the note and places in what is shown.
        private int ShownOffset(NotePosition at) => !IsComposed(at.Block) || at.Offset < Editor.Caret.Offset ? at.Offset
            : at.Offset == Editor.Caret.Offset ? at.Offset + _composeCaret : at.Offset + _compose!.Length;

        private int NoteOffset(int block, int shown) => !IsComposed(block) || shown <= Editor.Caret.Offset ? shown
            : Math.Max(Editor.Caret.Offset, shown - _compose!.Length);

        private void DrawComposition(DrawingContext context)
        {
            if (!IsComposed(Editor.Caret.Block)) return;
            var (place, at) = Find(Editor.Caret.Block);
            foreach (var rect in place.Text!.Range(Editor.Caret.Offset, Editor.Caret.Offset + _compose!.Length))
                context.FillRectangle(Look.Text, new(at.X + rect.X, at.Y + rect.Bottom - 2, rect.Width, 1));
        }

        private void TellInputMethod() => _composer.RaiseChanges();

        /// <summary>The note as an input method sees it: the paragraph the caret was put in, and those
        /// typed after it. A keyboard counts on from what it sent, so Enter must not move the start.</summary>
        private sealed class Composer(NoteSurface surface) : TextInputMethodClient
        {
            private const int MostLines = 50, MostText = 20_000;

            private int _first, _last, _count = surface.Editor.Blocks.Count;
            private (NoteNode Note, int First, int Last, string Text)? _text;
            private string? _told;
            private TextSelection _selection;
            private int? _expected;
            private Rect _place;

            private NoteEditor Editor => surface.Editor;

            public override Visual TextViewVisual => surface;
            public override bool SupportsPreedit => true;
            public override bool SupportsSurroundingText => true;
            public override Rect CursorRectangle => surface._blocks.Count == 0 ? default : surface.CaretRect(Editor.Caret);

            public override string SurroundingText
            {
                get
                {
                    // Asked for many times with every key.
                    if (_text is not { } text || !ReferenceEquals(text.Note, Editor.Note) || (text.First, text.Last) != (_first, _last))
                        _text = text = (Editor.Note, _first, _last, string.Join('\n', Enumerable.Range(_first, _last - _first + 1).Select(surface.TextOf)));
                    return text.Text;
                }
            }

            /// <summary>Whether the input method selected what is selected now, which it does to replace it.</summary>
            internal bool IsReplacing { get; private set; }

            public override TextSelection Selection
            {
                get => new(OffsetOf(Editor.Start), OffsetOf(Editor.End));
                set
                {
                    if (value == Selection || (value.Start == value.End && value.Start == _expected)) return;
                    Editor.Select(PlaceOf(value.Start), PlaceOf(value.End));
                    IsReplacing = Editor.HasSelection;
                }
            }

            private int OffsetOf(NotePosition at)
            {
                if (at.Block < _first) return 0;
                if (at.Block > _last) return SurroundingText.Length;
                return at.Offset + Enumerable.Range(_first, at.Block - _first).Sum(i => Editor.Blocks[i].Length + 1);
            }

            private NotePosition PlaceOf(int offset)
            {
                int block = _first;
                for (; block < _last && offset > Editor.Blocks[block].Length; block++) offset -= Editor.Blocks[block].Length + 1;
                return new(block, offset);
            }

            /// <summary>Some keyboards put the caret where what they sent should have left it. When Enter only
            /// took a line out of its list, that is not where the caret is.</summary>
            internal void Typed(int expected) => _expected = Selection.End == expected ? null : expected;

            public override void SetPreeditText(string? preeditText) => SetPreeditText(preeditText, null);
            public override void SetPreeditText(string? preeditText, int? cursorPos) => surface.Compose(preeditText, cursorPos);

            private void Follow()
            {
                int caret = Editor.Caret.Block, last = _last + Editor.Blocks.Count - _count;
                _count = Editor.Blocks.Count;
                if (caret >= _first && caret <= last && last < _count && IsOneText(_first, last)) { _last = last; return; }
                _first = _last = caret;
                // The keyboard has to start over with the new text, but not in the middle of what it is doing.
                Avalonia.Threading.Dispatcher.UIThread.Post(Abandon);
            }

            private bool IsOneText(int first, int last)
            {
                if (last - first >= MostLines) return false;
                for (int i = first + 1, length = Editor.Blocks[first].Length; i <= last; i++)
                    if ((length += Editor.Blocks[i].Length) > MostText || !NoteTree.SameCell(Editor.Note, Editor.Blocks[first], Editor.Blocks[i])) return false;
                return true;
            }

            internal void RaiseChanges()
            {
                _expected = null;
                IsReplacing = false;
                Follow();
                if (_told != SurroundingText)
                {
                    _told = SurroundingText;
                    RaiseSurroundingTextChanged();
                }
                if (Selection != _selection)
                {
                    _selection = Selection;
                    RaiseSelectionChanged();
                }
            }

            internal void RaisePlace()
            {
                if (CursorRectangle == _place) return;
                _place = CursorRectangle;
                RaiseCursorRectangleChanged();
            }

            internal void AskForKeyboard() => RaiseInputPaneActivationRequested();
            internal void Abandon() => RequestReset();
        }
    }
}
