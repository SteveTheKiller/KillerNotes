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

        protected override void OnTextInput(TextInputEventArgs e)
        {
            base.OnTextInput(e);
            if (e.Handled || e.Text is not { Length: > 0 } typed) return;
            // Enter, Backspace and the like also come as characters. They were dealt with as keys.
            string text = string.Concat(typed.Where(c => !char.IsControl(c)));
            e.Handled = true;
            if (text.Length == 0) return;
            _column = null;
            _compose = null;
            Editor.Insert(text);
        }

        private void Compose(string? text, int? caret)
        {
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

        /// <summary>The note as an input method sees it: the paragraph the caret is in.</summary>
        private sealed class Composer(NoteSurface surface) : TextInputMethodClient
        {
            private NoteNode? _paragraph;
            private TextSelection _selection;
            private Rect _place;

            private NoteBlock Block => surface.Editor.Blocks[surface.Editor.Caret.Block];

            public override Visual TextViewVisual => surface;
            public override bool SupportsPreedit => true;
            public override bool SupportsSurroundingText => true;
            public override string SurroundingText => surface.TextOf(surface.Editor.Caret.Block);
            public override Rect CursorRectangle => surface._blocks.Count == 0 ? default : surface.CaretRect(surface.Editor.Caret);

            public override TextSelection Selection
            {
                get
                {
                    var (editor, block) = (surface.Editor, surface.Editor.Caret.Block);
                    return new(editor.Start.Block == block ? editor.Start.Offset : 0, editor.End.Block == block ? editor.End.Offset : Block.Length);
                }
                set
                {
                    if (value == Selection) return;
                    int block = surface.Editor.Caret.Block;
                    surface.Editor.Select(new(block, value.Start), new(block, value.End));
                }
            }

            public override void SetPreeditText(string? preeditText) => SetPreeditText(preeditText, null);
            public override void SetPreeditText(string? preeditText, int? cursorPos) => surface.Compose(preeditText, cursorPos);

            internal void RaiseChanges()
            {
                if (!ReferenceEquals(_paragraph, Block.Node))
                {
                    _paragraph = Block.Node;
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
