// ═══════════════════════════════════════════════════════════
//  WIKILINK NAVIGATION  -  Ctrl+Click a [[link]] to follow it
// ═══════════════════════════════════════════════════════════
//
// Deliberately NOT implemented by turning [[...]] into Hyperlink elements. Doing that would write
// link markup into the stored XamlPackage, which means: the text you typed is no longer the text
// on disk, a markdown note could not carry links at all (it stores source, not a document), the
// undo stack fills with rewrites nobody asked for, and renaming a note would leave dead elements
// behind. The link lives in the TEXT, exactly as it was typed, and this file is a reader of it -
// the same rule syntax highlighting follows.
//
// Ctrl+Click is the gesture, matching the hyperlink behavior already in Links.cs, so there is one
// way to follow a link in this editor rather than two.

using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    public partial class MainWindow
    {
        private void InitWikiLinks()
        {
            // PREVIEW, so it lands before the editor moves the caret to the click point. Handled
            // only when a link is actually under the pointer, so an ordinary Ctrl+Click still does
            // whatever it did before.
            Editor.PreviewMouseLeftButtonDown += (_, e) =>
            {
                if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
                if (TargetUnder(e.GetPosition(Editor)) is not string target) return;
                e.Handled = true;
                FollowWikiLink(target);
            };

            // The hand says "this is clickable" before you commit to the click, which is the only
            // affordance a link has when it is plain text rather than a styled element.
            Editor.PreviewMouseMove += (_, e) =>
            {
                if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
                var point = e.GetPosition(Editor);
#if NET48
                bool link = TargetUnder(point) != null;   // a web link's hand is the RichTextBox's own
                Editor.Cursor = link ? Cursors.Hand : null;
#else
                ShowHand(TargetUnder(point) != null || Editor.LinkAt(point) != null);
#endif
            };
            Editor.PreviewKeyUp += (_, e) =>
            {
                if (e.Key is not (Key.LeftCtrl or Key.RightCtrl)) return;
#if NET48
                Editor.Cursor = null;
#else
                ShowHand(false);
#endif
            };
        }

        /// <summary>The link target under a point in the editor, or null. The offset is measured
        /// the same way SaveCurrentNote measures the text it parses, so the two agree.</summary>
        private string? TargetUnder(Point pt)
        {
#if NET48
            try
            {
                var pos = Editor.GetPositionFromPoint(pt, true);
                return pos == null ? null : TargetAtPosition(pos);
            }
            catch (InvalidOperationException) { return null; }   // document changed under the hit test
#else
            var at = Editor.PositionAt(pt);
            return Editor.LineAt(at.Block) is { } line ? WikiLinks.TargetAt(line.Text, at.Offset) : null;
#endif
        }

#if NET48
        /// <summary>The link target at a position, found in the paragraph that holds it. A link
        /// never crosses a line ending, so the paragraph is all there is to search, and this runs
        /// on every mouse move while Ctrl is down: a large note's whole text is not copied each time.</summary>
        internal static string? TargetAtPosition(TextPointer pos)
        {
            if (pos.Paragraph is not { } paragraph) return null;
            string text = new TextRange(paragraph.ContentStart, paragraph.ContentEnd).Text;
            int offset = new TextRange(paragraph.ContentStart, pos).Text.Length;
            return WikiLinks.TargetAt(text, offset);
        }
#endif

        /// <summary>Opens the note a link points at. An unresolved target OFFERS TO CREATE IT
        /// rather than doing nothing: writing the link before the note exists is the normal way
        /// to use these, so the dead end is the moment the note should get made.</summary>
        private void FollowWikiLink(string target)
        {
            long id = NoteStore.ResolveTitle(target);
            if (id >= 0)
            {
                if (!SaveCurrentNote(refreshList: false)) return;
                if (!_notes.Any(n => n.Id == id)) SearchBox.Text = "";   // the search is hiding it; OpenNote only finds what the list shows
                OpenNote(id);
                SelectNoteInList(id);
                return;
            }

            if (NoteStore.IsReadOnly)
            {
                FlashStatus(string.Format(Loc("Str_St_ReadOnly"), NoteStore.ReadOnlyOwner));
                return;
            }

            var confirm = new Controls.ConfirmDialog(
                string.Format(Loc("Str_Dlg_WikiNewHead"), target),
                Loc("Str_Dlg_WikiNewBody"),
                Loc("Str_Btn_Create")) { Owner = this };
            confirm.ShowDialog();
            if (!confirm.Confirmed) return;

            if (!SaveCurrentNote(refreshList: false)) return;
            long created = NoteStore.Create(target);
            if (created < 0) return;
            SearchBox.Text = "";   // a filtered list would hide the new note
            RefreshList();
            OpenNote(created);
            SelectNoteInList(created);
        }

        /// <summary>Puts the sidebar selection on a note without re-entering OpenNote - the list
        /// selection handler would open it a second time.</summary>
        private void SelectNoteInList(long id)
        {
            var row = _sidebarItems.OfType<Note>().FirstOrDefault(n => n.Id == id)
                      ?? _notes.FirstOrDefault(n => n.Id == id);
            if (row == null) return;
            // _syncingSelection is the flag the list's own SelectionChanged checks before opening
            // a note. Without it, setting the selection here opens the note a SECOND time, which
            // every other programmatic-selection site in the app already guards against.
            _syncingSelection = true;
            NotesList.SelectedItem = row;
            NotesList.ScrollIntoView(row);
            _syncingSelection = false;
        }
    }
}
