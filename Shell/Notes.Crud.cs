using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using KillerNotes.Controls;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    // New note, startup note, and per-note title color.
    public partial class MainWindow
    {
        // ---- New / delete ----

        private void NewNote_Click(object sender, RoutedEventArgs e) => CreateNewNote(focusTitle: true);

        // The button/Ctrl+N path focuses the title for naming; the click-the-empty-space
        // path drops straight into the body so typing starts immediately.
        // format: 0 = rich text (every existing caller), 1 = markdown. Defaulted so the button,
        // Ctrl+N and the click-the-empty-space path are untouched; only the context-menu entry
        // for a new markdown note passes anything else.
        private void CreateNewNote(bool focusTitle, int format = 0)
        {
            if (!NoteStore.IsOpen || RefuseReadOnly()) return;   // Notes.Document.cs
            if (!SaveCurrentNote(refreshList: false)) return;
            long created = NoteStore.Create(Loc("Str_Untitled"), format);
            if (created < 0) return;
            SearchBox.Text = "";   // a filtered list would hide the new note
            // Keep the chosen sort and reveal the new row wherever it belongs.
            RefreshList(preserveScroll: true);
            // OpenNote moves _currentId itself: it needs the note being left to record it in the
            // navigation history and to save where it was left.
            OpenNote(created);
            _syncingSelection = true;
            var newRow = _sidebarItems.OfType<Note>().FirstOrDefault(n => n.Id == created);
            NotesList.SelectedItem = newRow;
            _syncingSelection = false;
            if (newRow != null)
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_currentId == newRow.Id)
                    {
                        // Ensure virtualization has produced the row before asking the
                        // ListBox to reveal it beneath what may be a tall group section.
                        NotesList.UpdateLayout();
                        NotesList.ScrollIntoView(newRow);
                        ResolveAndUpdateNotesFade();
                    }
                }), DispatcherPriority.Loaded);
            if (NewNoteStartsInTitle(focusTitle)) { TitleBox.Focus(); TitleBox.SelectAll(); }
            else Editor.Focus();
        }

        /// <summary>App Settings' "Start new notes in the body" (issue 33): a paste right after
        /// Ctrl+N lands in the note instead of the title. Off by default.</summary>
        internal const string NewNoteInBodySetting = "NewNoteInBody";

        /// <summary>Whether a new note opens with the cursor in its title. Only the paths that ask
        /// for the title can get it, and the setting sends those to the body too.</summary>
        internal static bool NewNoteStartsInTitle(bool askedForTitle) =>
            askedForTitle && App.GetSetting(NewNoteInBodySetting) != "1";

        /// <summary>The app always opens INTO a note - no "make a new note" screen. Reopens
        /// the last open note (per database, "LastNote" setting), falls back to the most
        /// recently modified, and only creates an empty Untitled when the database has no
        /// notes at all - launching into a phantom "Untitled" row a user never asked for
        /// (and could not delete, because deleting recreated it) was #2.
        /// Called after the db opens and after deleting the open note.</summary>
        private void OpenStartupNote()
        {
            if (!NoteStore.IsOpen || _currentId >= 0) return;
            // The active tab closed with its note (trash, delete): its neighbor comes forward.
            if (OpenNeighborTab()) { Editor.Focus(); return; }   // NoteTabs.cs

            // A filtered-out library is not an empty one: clear the search first so the
            // fallbacks below see every note (mirrors CreateNewNote).
            if (_notes.Count == 0 && !string.IsNullOrEmpty(SearchBox.Text))
                SearchBox.Text = "";   // TextChanged refreshes the list synchronously

            // Same-database round trip (Manage databases canceled, lock/unlock): reopen exactly
            // the note that was open, not whatever the LastNote setting or the most-recent
            // fallback would pick. In-memory (SecurityHost.cs), so it holds in demo sessions,
            // which never write the LastNote setting.
            Note? target = null;
            if (_resumeNoteId >= 0 &&
                string.Equals(_resumeDb, NoteStore.ActiveDbFile, StringComparison.OrdinalIgnoreCase))
                target = _notes.FirstOrDefault(n => n.Id == _resumeNoteId);
            _resumeNoteId = -1; _resumeDb = "";

            // "file|id": the remembered id only counts inside the database it was saved in.
            if (target == null && App.GetSetting("LastNote") is string last)
            {
                int sep = last.LastIndexOf('|');
                if (sep > 0 &&
                    string.Equals(last[..sep], NoteStore.ActiveDbFile, StringComparison.OrdinalIgnoreCase) &&
                    long.TryParse(last[(sep + 1)..], out long lastId))
                    target = _notes.FirstOrDefault(n => n.Id == lastId);
            }
            target ??= _notes.OrderByDescending(n => n.Modified).FirstOrDefault();

            if (target != null)
            {
                OpenNote(target.Id);
                _syncingSelection = true;
                NotesList.SelectedItem = target;
                _syncingSelection = false;
                Editor.Focus();
            }
            else if (NotepadIsEmpty())
            {
                // Nothing at all to open (1.6.0, Welcome.cs): three ways to begin rather than a
                // blank note made on the user's behalf.
                ShowEditor(false);
                ShowWelcome(true);
            }
            else
            {
                CreateNewNote(focusTitle: false);
            }
        }

        // ---- Title color (sidebar right-click menu; 1.0.1, #1) ----

        private void TitleColorPick_Click(object sender, RoutedEventArgs e)
        {
            var n = (sender as MenuItem)?.DataContext as Note ?? SidebarSelectedNote();
            if (n != null) PickTitleColor(n);
        }

        private void PickTitleColor(Note n)
        {
            if (!NoteStore.IsOpen || RefuseReadOnly()) return;
            var initial = n.TitleBrush is SolidColorBrush sb ? sb.Color
                : (TryFindResource("TextBrush") as SolidColorBrush)?.Color ?? Colors.White;
            string original = n.TitleColor;
            var dlg = new ColorPickerDialog(GroupDialogOwner, initial);
            // Live preview: recolor the note's sidebar title as the color changes in the
            // picker (TitleColor is notifying). Restore the stored color on cancel.
            dlg.ColorChanged += c => n.TitleColor = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            // Confirmed, not ShowDialog() == true: the close fade nulls DialogResult
            // (ColorPickerDialog.Confirmed doc).
            dlg.ShowDialog();
            if (dlg.Confirmed)
            {
                var c = dlg.SelectedColor;
                long id = n.Id;
                SetNoteTitleColor(n, $"#{c.R:X2}{c.G:X2}{c.B:X2}");
                PushUndo(() => RestoreTitleColor(id, original));
                GroupsChanged?.Invoke();
            }
            else
            {
                n.TitleColor = original;
                if (n.Id == _currentId) ApplyTitleColor(n);
            }
        }

        private void TitleColorReset_Click(object sender, RoutedEventArgs e)
        {
            var n = (sender as MenuItem)?.DataContext as Note ?? NotesList.SelectedItem as Note;
            if (n == null) return;
            string original = n.TitleColor;
            long id = n.Id;
            SetNoteTitleColor(n, "");
            PushUndo(() => RestoreTitleColor(id, original));
            GroupsChanged?.Invoke();
        }

        private void SetNoteTitleColor(Note n, string hex)
        {
            NoteStore.SetTitleColor(n.Id, hex);
            n.TitleColor = hex;
            // Both lists: ReconcileSidebar keeps an older row object than _notes holds, and OpenNote
            // reads _notes, so coloring only the sidebar's copy opened the note white until a refresh.
            foreach (var copy in new[] { _notes.FirstOrDefault(x => x.Id == n.Id),
                                         _sidebarItems.OfType<Note>().FirstOrDefault(x => x.Id == n.Id) })
                if (copy != null) copy.TitleColor = hex;
            if (n.Id == _currentId) ApplyTitleColor(n);
            if (_tabs.Find(n.Id) is { } tab) tab.TitleColor = hex;   // NoteTabs.cs: the tab's label matches
            RepaintRows();
        }

        /// <summary>Repaints the sidebar's rows in place, so their titles, colors and tags read the notes again.</summary>
        private void RepaintRows()
        {
            _syncingSelection = true;
#if NET48
            NotesList.Items.Refresh();
#else
            // Rows out of view are made from their note when they scroll in.
            foreach (var row in NotesList.GetRealizedContainers().OfType<ContentControl>())
                if (row.Presenter is { } face)
                {
                    var note = face.DataContext;
                    face.DataContext = null;
                    face.DataContext = note;
                }
#endif
            _syncingSelection = false;
        }

        // Undo target: restore a note's stored title color by id (the captured Note instance
        // is stale after any refresh). Repaints the row and the open editor's title box.
        private void RestoreTitleColor(long id, string hex)
        {
            NoteStore.SetTitleColor(id, hex);
            RefreshList(preserveScroll: true);
            if (id == _currentId && _notes.FirstOrDefault(x => x.Id == id) is Note m)
                ApplyTitleColor(m);
            GroupsChanged?.Invoke();
        }

    }
}
