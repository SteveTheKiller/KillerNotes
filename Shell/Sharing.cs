using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Data.Sqlite;
using KillerNotes.Controls;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    // Sharing between techs: .kndb (a whole database) and .knote (one note - literally a
    // one-note KillerNotes database, optionally SQLCipher-encrypted with a share password).
    // Receiving: double-click a file (App registers the HKCU associations) and this picks
    // it up after launch. Sending: right-click a note > "Share note...", or the Databases
    // dialog > "Export as .kndb...".
    public partial class MainWindow
    {
        /// <summary>Routes a double-clicked .kndb/.knote after the database has opened.
        /// Internal: also called by App for paths forwarded from a blocked second launch
        /// (single-instance pipe).</summary>
        internal void HandlePendingOpenFile()
        {
            string? path = App.PendingOpenFile;
            App.PendingOpenFile = null;
            if (path == null) return;
            if (_security.IsLocked)
            {
                // Kept for the unlock, which runs this again (LockNow.cs).
                App.PendingOpenFile = path;
                StatusText.Text = string.Format(Loc("Str_St_LockedOpenFile"), Path.GetFileName(path));
                return;
            }
            if (!NoteStore.IsOpen) return;

            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".kndb")
            {
                AddSharedDatabase(path);
                return;
            }
            // Linux hands over every plain text file, so any other name is one too.
            if (ext is not (".knote" or ".rtf" or ".log" or ".html" or ".htm") && !ImgExts.Contains(ext))
            {
                ImportTextFile(path);
                return;
            }
            // Explorer can hand over the same file twice in a moment; a .knote has no memory of
            // being imported, so the second request would make a second copy.
            try
            {
                var (key, hash) = FolderImporter.SourceOf(path);
                if (ext == ".knote")
                {
                    if (!_recentOpens.TryOpen(key, hash, DateTime.Now, () => ImportSharedNote(path)))
                        StatusText.Text = string.Format(Loc("Str_St_AlreadyOpening"), Path.GetFileName(path));
                    return;
                }
                if (!_recentOpens.First(key, hash, DateTime.Now))
                {
                    StatusText.Text = string.Format(Loc("Str_St_AlreadyOpening"), Path.GetFileName(path));
                    return;
                }
            }
            catch (IOException) { /* unreadable here; the import below reports it */ }
            if (ext == ".knote") ImportSharedNote(path);
            else ImportFiles([path]);
        }

        private readonly RecentOpens _recentOpens = new();

        /// <summary>A .md, .markdown or .txt from Explorer's Open with, or Ctrl+O: the folder
        /// import's rules for one file (front matter, Markdown as written, a .txt as plain text).
        /// A file already imported unchanged opens the note it became instead of a copy. Returns
        /// the note's id, or -1.</summary>
        private long ImportTextFile(string path)
        {
            if (NoteStore.IsReadOnly)
            {
                StatusText.Text = string.Format(Loc("Str_St_ReadOnly"), NoteStore.ReadOnlyOwner);
                return -1;
            }
            try
            {
                if (new FileInfo(path).Length > FolderImporter.DefaultMaxBytes)
                {
                    StatusText.Text = string.Format(Loc("Str_St_FileTooLarge"), Path.GetFileName(path));
                    return -1;
                }
                var plan = FolderImporter.PlanFile(path, NoteStore.ImportState());
                long id;
                if (plan.Notes.Count == 0)
                {
                    var (key, hash) = FolderImporter.SourceOf(path);
                    if (NoteStore.ImportedNoteFor(key, hash) is not long existing) return -1;
                    id = existing;
                    StatusText.Text = string.Format(Loc("Str_St_OpenedAgain"), Path.GetFileName(path));
                }
                else
                {
                    id = NoteStore.ImportBatch(FolderImporter.Prepare(plan, null, System.Threading.CancellationToken.None))[0];
                    StatusText.Text = Loc("Str_St_Imported1");
                }
                SearchBox.Text = "";   // a filtered list would hide it
                RefreshList();
                OpenNote(id);
                SelectNoteInList(id);
                return id;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
            {
                StatusText.Text = string.Format(Loc("Str_St_ImportFailedFile"), Path.GetFileName(path), ex.Message);
                return -1;
            }
        }

        // .kndb: copied into the data folder and switched to; the previous database
        // stays available in Manage databases.
        private void AddSharedDatabase(string path)
        {
            var confirm = new ConfirmDialog(
                string.Format(Loc("Str_Dlg_AddDbHead"), Path.GetFileName(path)),
                Loc("Str_Dlg_AddDbBody"),
                Loc("Str_Btn_Add")) { Owner = this };
            confirm.ShowDialog();
            if (!confirm.Confirmed) return;

            try
            {
                // Before the copy: a save that fails stops here, with nothing left in the data folder.
                if (!SaveCurrentNote(refreshList: false)) return;
                string name = Path.GetFileNameWithoutExtension(path) + ".db";
                for (int i = 2; File.Exists(Path.Combine(NoteStore.DbDir, name)); i++)
                    name = $"{Path.GetFileNameWithoutExtension(path)}-{i}.db";
                Directory.CreateDirectory(NoteStore.DbDir);
                File.Copy(path, Path.Combine(NoteStore.DbDir, name));

                string prevFile = NoteStore.ActiveDbFile;
                CloseGroupManager();
                NoteStore.Close();
                App.SetSetting("ActiveDatabase", name);
                ForgetDbPassword();   // SecurityHost.cs - a different file, its password is not ours
                _currentId = -1;
                if (!OpenDatabase(exitOnCancel: false, lockOnFail: false))
                {
                    // Unlock canceled - fall back to the previous database.
                    App.SetSetting("ActiveDatabase", prevFile);
                    RestoreDbPassword();   // SecurityHost.cs
                    OpenDatabase(exitOnCancel: false);
                }
            }
            catch (Exception ex) { StatusText.Text = string.Format(Loc("Str_St_AddDbFailed"), ex.Message); }
        }

        // .knote: its note(s) are imported into the CURRENT database, prompting for the
        // share password when the file is encrypted.
        private bool ImportSharedNote(string path)
        {
            var confirm = new ConfirmDialog(
                string.Format(Loc("Str_Dlg_ImportNoteHead"), Path.GetFileName(path)),
                Loc("Str_Dlg_ImportNoteBody"),
                Loc("Str_Btn_Import")) { Owner = this };
            confirm.ShowDialog();
            if (!confirm.Confirmed) return false;

            bool imported = false;
            try
            {
                int count;
                if (NoteStore.IsEncryptedFile(path))
                {
                    string heading = Loc("Str_Pw_SharedHead");
                    while (true)
                    {
                        var dlg = new PasswordDialog(heading,
                            string.Format(Loc("Str_Pw_SharedBody"), Path.GetFileName(path)),
                            Loc("Str_Btn_Unlock")) { Owner = this };
                        dlg.ShowDialog();
                        if (!dlg.Confirmed) return false;
                        try { count = NoteStore.ImportNotes(path, dlg.Password); break; }
                        catch (SqliteException ex) when (IsWrongPassword(ex)) { heading = Loc("Str_Pw_WrongPw"); }
                    }
                }
                else
                {
                    count = NoteStore.ImportNotes(path, null);
                }
                imported = true;
                RefreshList();
                StatusText.Text = count == 1
                    ? Loc("Str_St_NoteImported1")
                    : string.Format(Loc("Str_St_NoteImportedN"), count);
                return true;
            }
            catch (Exception ex) { StatusText.Text = string.Format(Loc("Str_St_ImportFailed"), ex.Message); return imported; }
        }

        // ---- Sending: right-click a note > Share note... ----

        /// <summary>Whether opening a shared file failed because the password was wrong: the
        /// engine cannot read the file with that key, which it reports as "not a database".
        /// Any other failure is a real problem with the file and is shown as one.</summary>
        internal static bool IsWrongPassword(SqliteException error) => error.SqliteErrorCode == 26;   // SQLITE_NOTADB

        internal static string SafeFileName(string title)
        {
            string safe = string.Join("-", title.Split(Path.GetInvalidFileNameChars(),
                StringSplitOptions.RemoveEmptyEntries)).Trim();
            if (safe.Length == 0) return "note";
            // Windows resolves these names to devices whatever follows them, so "NUL.knote" is no file.
            int dot = safe.IndexOf('.');
            string stem = dot < 0 ? safe : safe[..dot];
            return ReservedDeviceNames.Contains(stem.TrimEnd()) ? stem + "_" + safe[stem.Length..] : safe;
        }

        private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        };

        private void ShareNote_Click(object sender, RoutedEventArgs e)
        {
            var n = ((sender as MenuItem)?.DataContext as Note)
                    ?? SidebarSelectedNote();
            if (n == null) return;
            if (!SaveCurrentNote(refreshList: false)) return;

            var dlg = new Controls.FileDialog(Controls.FileDialogMode.Save)
            {
                Filter = "KillerNotes shared note (*.knote)|*.knote",
                FileName = SafeFileName(n.Title) + ".knote",
            };
            if (dlg.ShowDialog(this) != true) return;

            var pw = new PasswordDialog(
                Loc("Str_Pw_ShareHead"),
                Loc("Str_Pw_ShareBody"),
                Loc("Str_Btn_Share"), showConfirm: true) { Owner = this };
            pw.ShowDialog();
            if (!pw.Confirmed) return;
            if (pw.Password != pw.PasswordConfirm)
            {
                StatusText.Text = Loc("Str_St_NothingShared");
                return;
            }

            try
            {
                NoteStore.ExportNote(n.Id, dlg.FileName,
                    string.IsNullOrEmpty(pw.Password) ? null : pw.Password);
                StatusText.Text = string.Format(Loc("Str_St_SharedTo"), dlg.FileName);
            }
            catch (Exception ex) { StatusText.Text = string.Format(Loc("Str_St_ShareFailed"), ex.Message); }
        }

        // ---- Sending: drag a note straight out of the sidebar ----
        // Standard shell drag-out (CF_HDROP, the Outlook-attachment mechanism): the .knote
        // is exported to %TEMP% first, then offered as a file drop - Teams, Outlook, and
        // Explorer all accept it. Drag-outs are UNENCRYPTED (there is no sane way to
        // prompt for a password mid-drag); use right-click > Share note... for a protected
        // copy.

        private readonly KillerNotes.Controls.DragGate<Note> _noteDrag = new();

        private void NotesList_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            _groupDrag.Release();   // cleared each press; GroupHeader_Press re-arms it for a header
            _noteDrag.Press(NoteUnderMouse(e.OriginalSource), e.GetPosition(null));
        }

        /// <summary>Disarms both sidebar drags on every left release in the window, after the
        /// header's own release handler has had its look (handledEventsToo, bubbling). Without it
        /// a fast click left its press armed, and the next click's pointer move started a drag of
        /// the previous note that Windows held until another click dropped it (DragGate.cs).
        /// Called once from the constructor.</summary>
        private void WireDragRelease() =>
            this.AddHandler(UIElement.MouseLeftButtonUpEvent,
                new MouseButtonEventHandler((_, _) => { _noteDrag.Release(); _groupDrag.Release(); }),
                handledEventsToo: true);

        private static Note? NoteUnderMouse(object? source)
        {
            var d = source as DependencyObject;
            while (d != null && d is not ListBoxItem)
                d = VisualTreeHelper.GetParent(d);
            // A trashed note is not draggable: it has no place in the order and should not be
            // handed to Explorer as a .knote either (Trash.cs).
            return d is ListBoxItem { DataContext: Note { IsDeleted: false } n } ? n : null;
        }

        private void NotesList_PreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (TryStartGroupDrag(e)) return;   // Groups.cs: dragging a header reorders / re-nests the group
            if (_noteDrag.TryTake(e.GetPosition(null), e.LeftButton == System.Windows.Input.MouseButtonState.Pressed) is not Note note) return;
            try
            {
                if (!SaveCurrentNote(refreshList: false)) return;
                // The same drag serves in-list reorder (#4): the note id rides along and
                // the NotesList drop handler (Groups.cs) recognizes its own drag by it.
                // The .knote is written only if an external target asks for it (NoteDragData.cs).
                var data = new NoteDragData(note.Id, note.Title, NoteDragData.DefaultTempRoot,
                    path => NoteStore.ExportNote(note.Id, path, null));
                _noteDragOut = true;   // keep NotesList_Drop from re-importing our own file
                _noteReordered = false;
                DragDropEffects result;
                try { result = DragDrop.DoDragDrop(NotesList, data, DragDropEffects.Copy); }
                finally { _noteDragOut = false; ClearInsertionLine(); }
                // Only announce when an EXTERNAL target actually accepted the drop; a
                // canceled drag returns None, and an in-list reorder announces itself.
                if (result == DragDropEffects.Copy && !_noteReordered && data.FileWritten)
                    FlashStatus(string.Format(Loc("Str_St_DragReady"), SafeFileName(note.Title)));
            }
            catch (Exception ex) { FlashStatus(string.Format(Loc("Str_St_DragFailed"), ex.Message)); }
        }
    }
}
