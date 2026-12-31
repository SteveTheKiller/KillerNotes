using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using KillerFamily.Sync;
using Microsoft.Data.Sqlite;
using KillerNotes.Controls;
using KillerNotes.Models;
using KillerNotes.Services;
#if !NET48
using KillerNotes.Surface;
#endif

namespace KillerNotes.Shell
{
    // Sync (Engine/NoteSync.cs) as the window sees it: which note it has to leave alone, and what has to be shown again when
    // something arrives from another device. In a notepad without sync none of it does anything.
    public partial class MainWindow
    {
        private NoteSync? _sync;
        // The sidebar shows what arrived a moment later, because many notes can come one after the other.
        private readonly DispatcherTimer _arrivedTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
        private bool _listIsOld;

        /// <summary>What <see cref="EngineHost.SyncMeans"/> needs on a computer. Its keys lie apart from the notepads, sealed by
        /// Windows or the desktop's key ring, and nothing is made or asked before somebody uses sync.</summary>
        internal static SyncMeans WaysToSync()
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KillerNotes", "sync");
#if NET48
            return NoteSync.Means(folder, new SyncWindowsSeal());
#else
            var ring = new SyncKeyring(AppInfo.DisplayName);
            var means = NoteSync.Means(folder, new SyncKeySeal(ring.Find));
            means.AskAgain = ring.Again;
            return means;
#endif
        }

        /// <summary>A notepad is on the screen, with everything back in it that was held for it, or it has another password.</summary>
        private void StartSync()
        {
            if (_sync == null)
            {
                _sync = new NoteSync(OnWindowThread) { Busy = NotesInUse, Roles = GroupRolesNow, NoTitle = () => Loc("Str_Untitled"), Show = ShowArrived, Began = TakeStamp };
                _arrivedTimer.Tick += (_, _) => ShowArrivedInList();
                _sync.Changed += ShowSyncState;
                Closed += (_, _) => _sync.End();   // a locked notepad would be counted for without end
            }
            TakeStamp();
            _sync.Start();
            ShowSyncState();
        }

        /// <summary>The sign in the title bar, and how much has arrived on the locked screen.</summary>
        private void ShowSyncState()
        {
            if (_sync?.Host is { } host)
            {
                SyncSign.Show(SyncButton, host, SyncBrief.Writer(Loc), Loc(host.Arrived is > 0 ? "Str_Sync_Locked" : "Str_Btn_Unlock"));
                if (!_security.IsLocked) SyncButton.ToolTip += "\n" + KeysOf("Str_Sync_Title");   // while it's locked, the key does nothing
            }
            else SyncButton.Visibility = Visibility.Collapsed;
            LockedArrivedText.Text = SyncBrief.Locked(_sync, Loc) ?? "";
            LockedArrivedText.Visibility = LockedArrivedText.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private bool _atSync;

        private void SyncButton_Click(object sender, RoutedEventArgs e)
        {
            if (_security.IsLocked) { _security.Unlock(); return; }
            if (_sync?.Host is not { IsOpen: true } host || !SaveCurrentNote(refreshList: false)) return;
            var app = new SyncDialogApp(Path.GetFileNameWithoutExtension(NoteStore.ActiveDbFile), SyncBrief.Writer(Loc))
            {
                Unprotected = () => NoteStore.HasPassword ? null : (Loc("Str_Sync_NoPassword"), Loc("Str_Btn_Encrypt"), _security.ToggleLock),
                Places = [(Loc("Str_Bk_Title"), () => BackupWarning_Click(this, new RoutedEventArgs()))],   // Backup.cs
                Update = ShowAboutOverlay,   // looks for the newer version by itself
            };
            _atSync = true;
            try { new SyncDialog(this, host, new SyncDesk(host, Environment.MachineName, SyncBrief.JoinPage, BackupBeforeSync), app).ShowDialog(); }
            finally { _atSync = false; }
        }

        /// <summary>Before anything of another device comes in. Null, or why there is none.</summary>
        private async Task<string?> BackupBeforeSync()
        {
            string file = NoteStore.ActiveDbFile;
            if (!SaveCurrentNote(refreshList: false) || NoteStore.CaptureBackupSource() is not { } source) return "";   // the status line says what's wrong with the note
            try
            {
                await Task.Run(() => SyncBackup.Make(source, file, DateTime.Now));
                return null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException) { return ex.Message; }
        }

        // Sync can be turned on with a note open. Until then nobody but this window could change that one.
        private void TakeStamp() { if (_currentId >= 0) _openStamp ??= NoteStore.StampNow(_currentId); }

        // Behind typing and drawing.
        private async Task<bool> OnWindowThread(Func<bool> work, CancellationToken stop) =>
            await Dispatcher.InvokeAsync(work, DispatcherPriority.Background, stop);

        /// <summary>The open note while something in it isn't saved, the mouse or an input method has hold of something, a drawing in
        /// it is on the sketch pad, or a dialog is open that can have an answer for a place in it, which the sync window never has.
        /// And the notes a question is about. What others changed in them waits, and if both changed a text, both are kept.</summary>
        private IReadOnlyCollection<long> NotesInUse() =>
            _currentId >= 0 && (_dirty || EditorIsHeld || ComponentDispatcher.IsThreadModal && !_atSync
                || _sketchEditTarget is { } drawing && ImageInDocument(drawing)) ? [_currentId, .. _asked] : _asked;

#if NET48
        private bool EditorIsHeld => EditorGestureInFlight;
#else
        private bool EditorIsHeld => Editor.Surface.IsInUse || NoteSurface.IsComposing(TitleBox);
#endif

        private IReadOnlyCollection<long> _asked = [];

        /// <summary>Asks before something is done with notes whose text was read already, and is written after a yes. What
        /// arrives for them in between would be written over.</summary>
        private bool AskAbout(IEnumerable<long> notes, ConfirmDialog question)
        {
            _asked = [.. notes];
            try { question.ShowDialog(); }
            finally { _asked = []; }
            return question.Confirmed;
        }

        private static GroupRoles GroupRolesNow() => new(DbScopedSetting(TemplatesGroupSetting), DbScopedSetting(DailyGroupSetting));

        private void ShowArrived(SyncResult arrived)
        {
            if (arrived.Roles is { } roles)
            {
                foreach (var (name, path) in new[] { (TemplatesGroupSetting, roles.Templates), (DailyGroupSetting, roles.Daily) })
                    if (DbScopedSetting(name) != path) SetDbScopedSetting(name, path);
                NoteStore.SyncRolesApplied(roles);
            }
            if (arrived.Notes.Count == 0 && !arrived.Lists) return;
            _listIsOld = true;
            _arrivedTimer.Start();
            if (_currentId >= 0 && arrived.Notes.Contains(_currentId)) ShowOpenNoteAgain();
        }

        private void ShowArrivedInList()
        {
            RefreshList(preserveScroll: true);   // stops the timer
            RefreshBacklinks();
        }

        private void ShowOpenNoteAgain()
        {
            var note = NoteStore.GetNote(_currentId);
            if (note == null) CloseCurrentNote();   // Trash.cs
            RefreshList(preserveScroll: true);      // first, because it writes over the status line
            if (note == null) OpenStartupNote();
            else if (_loadFailed || note.IsDeleted != _currentInTrash || NoteStore.StampNow(note.Id) != _openStamp)
                OpenNote(note.Id);                  // the caret and the reading position stay
            else
            {
                // Another color or group is no reason to lose the undo history.
                ApplyTitleColor(note);
                ApplySpellCheck(note.SpellCheck);
                if (_syntaxHighlight != note.SyntaxHighlight) LoadSyntaxHighlightState(note.SyntaxHighlight);
            }
        }

        /// <summary>Another text is in the open note by now, although a note in use is left alone. That one stays, and what the
        /// editor holds goes into a note of its own beside it, which is the open one from here on.</summary>
        private void SaveBeside(byte[] content, string plain, IEnumerable<string> links, IEnumerable<Attachment> attachments)
        {
            bool drawsHere = _sketchSession?.CanPrint(_currentId) == true;
            (_currentId, _openStamp) = NoteStore.SaveBeside(_currentId, TitleBox.Text ?? "", _currentFormat, content, plain, links, attachments);
            if (drawsHere) _sketchSession = new SketchSession(_currentId);
            if (NoteStore.DemoDbFile == null) App.SetSetting("LastNote", $"{NoteStore.ActiveDbFile}|{_currentId}");
            if (NoteStore.GetNote(_currentId) is { } beside) OnNoteOpenedInEditor(beside);   // NoteTabs.cs
            _listIsOld = true;
            _arrivedTimer.Start();
        }
    }
}
