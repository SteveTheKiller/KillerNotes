// ═══════════════════════════════════════════════════════════
//  NOTE TEXT DIRECTION  -  each line of a note reads its own way
// ═══════════════════════════════════════════════════════════
//
// The interface direction comes from the language (Services/LayoutDirection.cs). A note's body
// and title come from what the user wrote: every paragraph takes the direction of its own first
// letter (Services/NoteTextDirection.cs), so an English note stays left to right in an Arabic
// interface and a Hebrew note reads right to left in an English one.
//
// Three moments set it. Opening a note sets every paragraph inside the load, which is never an
// edit or an undo step. A letter typed into an empty line turns that line before the letter lands
// (a RichTextBox inserts typed text later, at Background priority, so a change block opened here
// could not hold both); undo then takes the letter back first and the turn second. Anything else
// (paste, a delete that removes the first letter, a fast burst of typing) is caught by one pass
// queued after the edit. That pass skips undo and redo: re-turning a line the user just undid
// would add a new step and wipe the redo history.

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    public partial class MainWindow
    {
#if NET48   // Linux\Editor.Linux.cs has its own
        private bool _applyingDirection, _directionQueued;
        private bool IsApplyingDirection => _applyingDirection;
#endif

        private void InitNoteTextDirection()
        {
#if NET48
            Editor.PreviewTextInput += (_, e) =>
            {
                if (_applyingDirection || Editor.IsReadOnly || !Editor.Selection.IsEmpty || string.IsNullOrEmpty(e.Text)) return;
                if (Editor.CaretPosition.Paragraph is not { } line) return;
                if (NoteTextDirection.ForTyping(line, e.Text, CurrentIsMarkdown) is not { } direction) return;
                _applyingDirection = true;
                try { line.FlowDirection = direction; }
                finally { _applyingDirection = false; }
            };
            Editor.TextChanged += (_, e) =>
            {
                if (_applyingDirection || _directionQueued) return;
                if (e.UndoAction is UndoAction.Undo or UndoAction.Redo) return;
                _directionQueued = true;
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    _directionQueued = false;
                    ApplyBodyDirection();
                }));
            };
#endif
            TitleBox.TextChanged += (_, _) => ApplyTitleDirection();
        }

        /// <summary>The open note's title and every paragraph of its body. Called inside a note load,
        /// and when the language switches reading direction (empty lines start on the interface's side).</summary>
        private void ApplyNoteTextDirection()
        {
            ApplyTitleDirection();
            ApplyBodyDirection();
        }

#if NET48   // Linux\Editor.Linux.cs has its own
        private void ApplyBodyDirection()
        {
            _applyingDirection = true;
            try { NoteTextDirection.Apply(Editor.Document, CurrentIsMarkdown, LayoutDirection.Current); }
            finally { _applyingDirection = false; }
        }
#endif

        private void ApplyTitleDirection()
        {
            var direction = TextDirection.Of(TitleBox.Text) ?? LayoutDirection.Current;
            if (TitleBox.FlowDirection != direction) TitleBox.FlowDirection = direction;
        }
    }
}
