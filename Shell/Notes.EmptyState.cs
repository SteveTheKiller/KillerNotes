using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using KillerNotes.Controls;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    // Empty-state interactions, delete, editor visibility, shutdown.
    public partial class MainWindow
    {
        // ---- Empty-state interactions (no note open) ----

        private void EmptyState_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (!NoteStore.IsOpen || WelcomePanel.IsVisible) return;   // the welcome buttons say what a click does
            CreateNewNote(focusTitle: false);
        }

        private void EmptyState_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = NoteStore.IsOpen && !_noteDragOut ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private void EmptyState_Drop(object sender, DragEventArgs e)
        {
            if (!NoteStore.IsOpen || _noteDragOut) return;
            // Document files become their own notes (ImportExport.cs); images and raw
            // text keep the original behavior of starting one fresh note carrying them.
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Any(IsDocImport))
            {
                ImportFiles(files);
                return;
            }
            CreateNewNote(focusTitle: false);
            if (!HandleEditorDrop(e))   // Editor.cs (images); text lands below
            {
                string? txt = e.Data.GetData(DataFormats.UnicodeText) as string
                           ?? e.Data.GetData(DataFormats.Text) as string;
                if (!string.IsNullOrEmpty(txt)) { Editor.AppendText(txt); MarkDirty(); }
            }
        }

        private void DeleteNote_Click(object sender, RoutedEventArgs e)
        {
            var sel = SidebarSelection();
            if (sel.Count > 1) { DeleteNotesWithConfirm(sel); return; }
            // ContextMenu DataContext propagation is unreliable (menu lives outside the
            // visual tree), so fall back to the list selection.
            var n = (sender as MenuItem)?.DataContext as Note ?? SidebarSelectedNote();   // NoteCard.cs
            if (n == null) return;
            DeleteNoteWithConfirm(n);
        }

        // Shared by the context menu and the Delete key (Shortcuts.cs). Delete moves the note
        // to the trash (Trash.cs); on a note already there it deletes for good.
        /// <summary>The delete confirm's promise follows Manage databases' trash period, and says
        /// nothing about days when automatic cleanup is off.</summary>
        internal static string DeleteNoteBody(int days) => days > 0
            ? string.Format(LocaleManager.Loc("Str_Dlg_DeleteNoteBody"), days)
            : LocaleManager.Loc("Str_Dlg_DeleteNoteBodyKept");

        private void DeleteNoteWithConfirm(Note n)
        {
            if (RefuseReadOnly()) return;   // Notes.Document.cs
            if (n.IsDeleted) { DeleteForeverWithConfirm([n]); return; }

            var dlg = new ConfirmDialog(
                string.Format(Loc("Str_Dlg_DeleteNoteHead"), n.Title),
                DeleteNoteBody(TrashRetention.Days),
                Loc("Str_Btn_Delete")) { Owner = this };
            dlg.Destructive();
            dlg.ShowDialog();
            if (!dlg.Confirmed) return;

            if (n.Id == _currentId)
            {
                if (!SaveCurrentNote(refreshList: false)) return;
                SaveNotePosition();                    // freshest caret/scroll into the row first
            }
            NoteStore.Trash(n.Id);
            if (n.Id == _currentId) CloseCurrentNote();   // Trash.cs
            long id = n.Id;
            PushUndo(() => { NoteStore.Restore(id); RefreshList(preserveScroll: true); });   // ActionUndo.cs
            RefreshList(preserveScroll: true);
            StatusText.Text = Loc("Str_St_NoteDeleted");
            OpenStartupNote();   // never drop back to the empty screen
        }

        // Mass delete for a Ctrl/Shift multi-selection: one confirm, one list refresh. A
        // selection made entirely inside the trash deletes for good; a mixed one trashes the
        // live notes and leaves the trashed ones where they are.
        private void DeleteNotesWithConfirm(List<Note> notes)
        {
            if (notes.Count == 0 || RefuseReadOnly()) return;   // Notes.Document.cs
            if (notes.All(x => x.IsDeleted)) { DeleteForeverWithConfirm(notes); return; }
            notes = [.. notes.Where(x => !x.IsDeleted)];
            if (notes.Count == 1) { DeleteNoteWithConfirm(notes[0]); return; }

            var dlg = new ConfirmDialog(
                string.Format(Loc("Str_Dlg_DeleteNotesHead"), notes.Count),
                DeleteNoteBody(TrashRetention.Days),
                Loc("Str_Btn_Delete")) { Owner = this };
            dlg.Destructive();
            dlg.ShowDialog();
            if (!dlg.Confirmed) return;

            if (notes.Any(x => x.Id == _currentId))
            {
                if (!SaveCurrentNote(refreshList: false)) return;
                SaveNotePosition();   // freshest caret/scroll into the row first
            }
            var ids = notes.Select(x => x.Id).ToList();
            foreach (long id in ids)
            {
                NoteStore.Trash(id);
                if (id == _currentId) CloseCurrentNote();   // Trash.cs
            }
            PushUndo(() => { foreach (long id in ids) NoteStore.Restore(id); RefreshList(preserveScroll: true); });
            RefreshList(preserveScroll: true);
            StatusText.Text = string.Format(Loc("Str_St_NotesDeleted"), notes.Count);
            OpenStartupNote();   // never drop back to the empty screen
        }

        // ---- Editor pane visibility ----

        private void ShowEditor(bool visible)
        {
            EmptyState.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
            if (visible) ShowWelcome(false);   // Welcome.cs - a note is open, so the notepad is not empty
            else SetSaveState(SaveIndicator.Hidden);   // SaveState.cs - no note, nothing to save
            TitleArea.Visibility = Editor.Visibility =
                visible ? Visibility.Visible : Visibility.Collapsed;
            if (visible)
            {
                ApplyFormatMode();
                if (FormatBar.Visibility == Visibility.Visible) PopInFormatBar();
            }
            else
            {
                FormatBar.Visibility = Visibility.Collapsed;
                PreviewMenuItem.Visibility = Visibility.Collapsed;
                PreviewTitleBtn.Visibility = Visibility.Collapsed;
                SetPreviewMode(PreviewMode.Source, persist: false);   // Preview.cs - tear down the browser
                OutlineList.Items.Clear();   // Headings.cs - no note, no outline
                OutlineEmpty.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>The fade calls the first close off and closes again when it is done. On Linux a logout
        /// asks through the same event, and calling that off would call off the logout.</summary>
        internal static bool MayFade(CancelEventArgs e) =>
#if NET48
            true;
#else
            e is not WindowClosingEventArgs { CloseReason: WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown };
#endif

        // Save on close; Chrome.cs saves window placement in OnClosed.
        protected override void OnClosing(CancelEventArgs e)
        {
            // Close to system tray: hide before the fade, the note save and closing the store.
#if NET48
            if (_tray.HideInstead(e)) return;
#else
            if (_tray.KeepRunning(e)) return;   // Linux/KeepRunning.cs, named as Killendar's is beside the kit's stub
            if (_tray.Exiting) _closeFadeComplete = true;   // Exit closes once, with no fade
#endif
            if (!ConfirmQuitWhileLocked()) { e.Cancel = true; return; }   // LockNow.cs
            CancelBackgroundJob();   // VaultExport.cs - an export removes its partial folder, an import writes nothing
            if (!SaveCurrentNote(refreshList: false))
            {
                e.Cancel = true;
                _quitAccepted = false;   // LockNow.cs - the quit is off, so the held edits stay held
                RootGrid.BeginAnimation(UIElement.OpacityProperty, null);
                RootGrid.Opacity = 1;
                _closeFadeComplete = false;
                return;
            }
            if (!_closeFadeComplete && IsLoaded && RootGrid.Opacity > 0.01 && MayFade(e))
            {
                e.Cancel = true;
                var fade = new DoubleAnimation(RootGrid.Opacity, 0,
                    TimeSpan.FromMilliseconds(Anim.FadeMs))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
                };
                fade.Completed += (_, _) =>
                {
                    _closeFadeComplete = true;
                    Dispatcher.BeginInvoke(new Action(Close));
                };
                RootGrid.BeginAnimation(UIElement.OpacityProperty, fade);
                return;
            }
            CloseGroupManager();
            _security.FinishRekey();   // SecurityController - backups finish moving to the new password
            NoteStore.Close();
            base.OnClosing(e);
        }
    }
}
