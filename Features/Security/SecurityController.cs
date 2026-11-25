using System;
using System.IO;
using Microsoft.Data.Sqlite;
using KillerNotes.Controls;
using KillerNotes.Services;

namespace KillerNotes.Features.Security
{
    /// <summary>
    /// Password protection + database lifecycle: unlock-on-launch, the title-bar lock button
    /// (set / change / remove), the unlock screen's "New database" escape hatch (a forgotten
    /// password can never be recovered - AES-256 by design - but the app must stay usable), and the
    /// Manage databases dialog for switching between files.
    /// </summary>
    internal sealed class SecurityController
    {
        private readonly ISecurityHost _host;

        private string? _previousPassword;   // the notepad a switch left, until the switch lands
        private string? _dbPassword;     // password of the open db, reused for silent reopens
        private string? _pendingStatus;  // status line to show after the list refresh
        private string? _openedDatabase;

        internal SecurityController(ISecurityHost host) => _host = host;

        /// <summary>Opens the active database at launch; canceling the unlock exits the app.</summary>
        internal void OpenAtLaunch() => Open(exitOnCancel: true);

        /// <summary>Forgets the session password. Called when switching to a different file, whose
        /// password is not ours to try.</summary>
        internal void ForgetSessionPassword()
        {
            _previousPassword = _dbPassword;
            _dbPassword = null;
        }

        /// <summary>A switch that did not land: the notepad it left takes its own password back, so
        /// going back to it does not ask again.</summary>
        internal void RestoreSessionPassword()
        {
            _dbPassword = _previousPassword ?? _dbPassword;
            _previousPassword = null;
        }

        /// <summary>Opens the active database, prompting to unlock when encrypted. Returns
        /// false when the user cancels (the app exits instead when exitOnCancel is set) or the
        /// open fails; either way the locked screen is up, so no stale notes stay on screen.
        /// A caller with a notepad to fall back on passes lockOnFail false, so a canceled
        /// switch closes nothing, and opens the fallback with the default.</summary>
        internal bool Open(bool exitOnCancel, bool lockOnFail = true)
        {
            try
            {
                if (NoteStore.IsEncrypted())
                {
                    // Silent retry with the session's known password first, so the Manage
                    // databases round trip and db switches never re-prompt needlessly.
                    if (_dbPassword != null)
                    {
                        try { NoteStore.Open(_dbPassword); }
                        catch (SqliteException) { }
                    }
                    if (!NoteStore.IsOpen && !PromptUnlock(exitOnCancel)) return exitOnCancel || !lockOnFail ? false : ShowLockedAfterFailedOpen();
                }
                else
                {
                    NoteStore.Open();
                    _dbPassword = null;
                }
            }
            catch (Exception ex)
            {
                _host.SetStatus(string.Format(_host.Loc("Str_St_OpenDbFailed"), ex.Message));
                return lockOnFail && ShowLockedAfterFailedOpen();
            }
            return FinishOpen();
        }

        /// <summary>Nothing is open and nothing is locked yet: the shell still shows the previous
        /// notepad's rows, and every click on one reads a closed store. The locked screen offers
        /// Unlock and Manage databases, which is the way out. Always returns false.</summary>
        private bool ShowLockedAfterFailedOpen()
        {
            if (NoteStore.IsOpen || IsLocked) return false;
            _dbPassword = _previousPassword = null;   // a locked screen holds no key, as Lock now does not
            _host.EnterLocked(keepUnsavedEdits: false);
            IsLocked = true;
            return false;
        }

        /// <summary>Everything after the store itself is open: warnings, navigation, the note list.</summary>
        private bool FinishOpen()
        {
            _previousPassword = null;
            WarnNetworkFolder();
            WarnReadOnly();
            string database = Path.GetFullPath(NoteStore.DbPath);
            if (!string.Equals(database, _openedDatabase, StringComparison.OrdinalIgnoreCase))
            {
                _host.ClearNavigation();
                _openedDatabase = database;
            }
            _host.ApplyReadOnlyState();
            _host.LoadNotes();
            _host.ShowLockState(NoteStore.HasPassword);
            if (IsLocked)
            {
                IsLocked = false;
                _host.LeaveLocked();
            }
            if (_pendingStatus != null) { _host.SetStatus(_pendingStatus); _pendingStatus = null; }
            return true;
        }

        // ---- Lock now ----
        // The title-bar lock above manages encryption; this ends an unlocked session. Only a
        // database with a password can lock: without one the file on disk is readable anyway,
        // and hiding the window would only pretend.

        internal bool IsLocked { get; private set; }

        internal bool CanLockNow => !IsLocked && NoteStore.IsOpen && NoteStore.HasPassword;

        /// <summary>Saves, takes the notes off screen, closes the store and forgets the password.
        /// A manual lock never throws away an edit: a failed save keeps the note open instead.
        /// An automatic one (Windows lock, sleep, idle) has nobody at the keyboard to read that,
        /// so it locks anyway and the shell holds the unsaved edits until the unlock.</summary>
        internal bool LockNow(bool automatic)
        {
            if (!CanLockNow) return false;
            bool saved = _host.SaveOpenNote();
            if (!saved && !automatic)
            {
                _host.SetStatus(_host.Loc("Str_St_LockSaveFailed"));
                return false;
            }
            _host.EnterLocked(keepUnsavedEdits: !saved);
            NoteStore.Close();
            _dbPassword = null;
            IsLocked = true;
            return true;
        }

        /// <summary>The locked screen's Unlock: the usual prompt, which keeps its New database and
        /// Open other escapes. Canceling leaves the app locked rather than quitting it.</summary>
        internal bool Unlock() => !IsLocked || Open(exitOnCancel: false);

        /// <summary>Unlocks with a known password (tests, and any caller that already asked).</summary>
        internal bool Unlock(string password)
        {
            if (!IsLocked) return true;
            try { NoteStore.Open(password); }
            catch (SqliteException) { return false; }
            _dbPassword = password;
            return FinishOpen();
        }

        /// <summary>One-time warning when the data folder is on a network location: SQLite over
        /// SMB with two writers corrupts, and the lock file only mitigates. Remembered per folder,
        /// so changing the data folder to a different share warns once more.</summary>
        private void WarnNetworkFolder()
        {
            if (!NoteStore.IsNetworkPath(NoteStore.DbDir)) return;
            if (string.Equals(App.GetSetting("NetworkWarnedFolder"), NoteStore.DbDir, StringComparison.OrdinalIgnoreCase)) return;
            App.SetSetting("NetworkWarnedFolder", NoteStore.DbDir);

            var dlg = new ConfirmDialog(
                _host.Loc("Str_Net_WarnHead"),
                string.Format(_host.Loc("Str_Net_WarnBody"), NoteStore.DbDir),
                _host.Loc("Str_Btn_OK")) { Owner = _host.Window };
            dlg.CancelButton.Visibility = System.Windows.Visibility.Collapsed;
            dlg.ShowDialog();
        }

        /// <summary>Tells the user the database opened read-only and which host owns it.</summary>
        private void WarnReadOnly()
        {
            if (!NoteStore.IsReadOnly) return;
            var dlg = new ConfirmDialog(
                _host.Loc("Str_Net_ReadOnlyHead"),
                string.Format(_host.Loc("Str_Net_ReadOnlyBody"), NoteStore.ReadOnlyOwner),
                _host.Loc("Str_Btn_OK")) { Owner = _host.Window };
            dlg.CancelButton.Visibility = System.Windows.Visibility.Collapsed;
            dlg.ShowDialog();
        }

        private bool PromptUnlock(bool exitOnCancel)
        {
            string heading = _host.Loc("Str_Pw_UnlockHead");
            string? error = null;
            while (true)
            {
                var dlg = new PasswordDialog(heading,
                    string.Format(_host.Loc("Str_Pw_Protected"), NoteStore.ActiveDbFile),
                    _host.Loc("Str_Btn_Unlock"),
                    extraText: _host.Loc("Str_Pw_NewDbBtn"),
                    extra2Text: _host.Loc("Str_Btn_OpenOther"),
                    showCancel: false) { Owner = _host.Window };
                // The 1.7.0 unlock layout: the file's name as the title, a failed attempt as a
                // line under the box rather than a changed heading.
                dlg.UseUnlockLayout(NoteStore.ActiveDbFile, error);
                dlg.ShowDialog();

                if (dlg.ExtraClicked)
                {
                    if (StartFreshDatabase()) return true;
                    continue;   // declined the confirm - back to the unlock prompt
                }
                if (dlg.Extra2Clicked)
                {
                    // Switch to a different existing database: Manage databases picks it,
                    // the ActiveDatabase setting flips, and the loop re-prompts for the new
                    // file's password. A canceled pick just falls back to the current file.
                    // If the picked file isn't encrypted, open it here instead - PromptUnlock
                    // is only for encrypted ones, and prompting for a password against a
                    // no-password DB would be a dead-end.
                    var pick = new DatabasesDialog { Owner = _host.Window };
                    pick.ShowDialog();
                    if (pick.SelectedDatabase != null &&
                        !string.Equals(pick.SelectedDatabase, NoteStore.ActiveDbFile, StringComparison.OrdinalIgnoreCase))
                    {
                        App.SetSetting("ActiveDatabase", pick.SelectedDatabase);
                        _dbPassword = null;
                        heading = _host.Loc("Str_Pw_UnlockHead");
                        error = null;   // fresh file - drop the last file's wrong-password line
                        if (!NoteStore.IsEncrypted())
                        {
                            NoteStore.Open();
                            return true;
                        }
                    }
                    continue;
                }
                if (!dlg.Confirmed)
                {
                    // Quit outright: a plain Close would only hide the window when Close to system
                    // tray is on, leaving a locked app running in the notification area.
                    if (exitOnCancel) System.Windows.Application.Current.Shutdown();
                    return false;
                }
                try
                {
                    NoteStore.Open(dlg.Password);
                    _dbPassword = string.IsNullOrEmpty(dlg.Password) ? null : dlg.Password;
                    return true;
                }
                catch (SqliteException) { error = _host.Loc("Str_Pw_WrongPw"); }
            }
        }

        // The escape hatch for a forgotten password: the data in the locked file is not
        // recoverable (that is the point of the encryption), but the app must not be a
        // brick. The locked file is kept on disk and stays visible in Manage databases.
        private bool StartFreshDatabase()
        {
            var confirm = new ConfirmDialog(
                _host.Loc("Str_Dlg_FreshHead"),
                _host.Loc("Str_Dlg_FreshBody"),
                _host.Loc("Str_Btn_StartNew")) { Owner = _host.Window };
            confirm.ShowDialog();
            if (!confirm.Confirmed) return false;

            string archived = NoteStore.ArchiveDatabase();
            NoteStore.Open();
            _dbPassword = null;
            _pendingStatus = string.Format(_host.Loc("Str_St_FreshDb"), Path.GetFileName(archived));
            return true;
        }

        // ---- Manage databases (title-bar button) ----
        // The store is closed for the duration of the dialog, so every file - including
        // the active one - can be renamed or deleted safely. Reopening afterwards reuses
        // the session password silently where it still fits.

        /// <summary>Makes a database the active one. The registry setting in the app; tests point
        /// it at the demo seam instead.</summary>
        internal Action<string> SetActiveDatabase { get; set; } = name => App.SetSetting("ActiveDatabase", name);

        internal void ShowDatabases()
        {
            if (IsLocked)
            {
                // The locked notepad is already closed and its note put away, so the dialog can
                // open a different one, or make a new one, without the forgotten password.
                var pick = new DatabasesDialog { Owner = _host.Window };
                pick.ShowDialog();
                ApplyLockedSelection(pick.SelectedDatabase);
                return;
            }
            if (!NoteStore.IsOpen) { ShowLockedAfterFailedOpen(); return; }   // nothing to count or save
            if (!_host.SaveOpenNote()) return;
            string prevFile = NoteStore.ActiveDbFile;
            // Test restore in Backups compares a backup with these; the store is closed below.
            try { BackupService.RememberCensus(prevFile, NoteStore.Census()); } catch (SqliteException) { }
            NoteStore.Close();

            var dlg = new DatabasesDialog { Owner = _host.Window };
            dlg.ShowDialog();

            if (dlg.SelectedDatabase != null &&
                !string.Equals(dlg.SelectedDatabase, NoteStore.ActiveDbFile, StringComparison.OrdinalIgnoreCase))
            {
                App.SetSetting("ActiveDatabase", dlg.SelectedDatabase);
                ForgetSessionPassword();   // different file - its password is not ours to try
            }

            _host.ClearEditor();
            if (!Open(exitOnCancel: false, lockOnFail: false))
            {
                // Unlock of the chosen db was canceled - fall back to the previous one.
                App.SetSetting("ActiveDatabase", prevFile);
                RestoreSessionPassword();
                Open(exitOnCancel: false);
            }
        }

        /// <summary>What Manage databases picked on the locked screen. The locked database asks for
        /// its password; another one opens and leaves the locked screen. Nothing picked, a
        /// canceled unlock or a failed open stays locked on the old one. True once a database is
        /// open.</summary>
        internal bool ApplyLockedSelection(string? selected)
        {
            if (!IsLocked || selected == null) return false;
            // A rename in the dialog has already moved the active setting with the file.
            string locked = NoteStore.ActiveDbFile;
            bool other = !string.Equals(selected, locked, StringComparison.OrdinalIgnoreCase);
            if (other)
            {
                SetActiveDatabase(selected);
                _dbPassword = null;   // different file - its password is not ours to try
            }
            if (Open(exitOnCancel: false)) return true;
            if (NoteStore.IsOpen) NoteStore.Close();
            if (other) SetActiveDatabase(locked);
            return false;
        }

        // ---- Lock button: set / change / remove the password ----

        /// <summary>True when the store has no password, or when <paramref name="ask"/> returns the
        /// one in use. An open database is not proof enough: anyone at an unlocked session could
        /// otherwise remove the encryption, and with it decrypt every backup, or set a password the
        /// owner does not know.</summary>
        internal static bool CurrentPasswordConfirmed(Func<string?> ask)
        {
            if (!NoteStore.HasPassword) return true;
            return ask() is string typed && NoteStore.IsCurrentPassword(typed);
        }

        internal void ToggleLock()
        {
            if (!NoteStore.IsOpen) return;
            if (!_host.SaveOpenNote()) return;

            try
            {
                if (!NoteStore.HasPassword)
                {
                    var dlg = new PasswordDialog(
                        _host.Loc("Str_Pw_SetHead"),
                        _host.Loc("Str_Pw_SetBody") + "\n\n" + _host.Loc("Str_Pw_OldCopies"),
                        _host.Loc("Str_Btn_Encrypt"), showConfirm: true) { Owner = _host.Window };
                    dlg.ShowDialog();
                    if (!dlg.Confirmed || string.IsNullOrEmpty(dlg.Password)) return;
                    if (dlg.Password != dlg.PasswordConfirm)
                    {
                        _host.SetStatus(_host.Loc("Str_St_PwMismatch"));
                        return;
                    }
                    string? before = NoteStore.CaptureBackupSource()?.Password;
                    NoteStore.SetPassword(dlg.Password);
                    _dbPassword = dlg.Password;
                    _host.SetStatus(_host.Loc("Str_St_Encrypted"));
                    RekeyBackups(before, dlg.Password);
                }
                else
                {
                    // The change, the removal and the backup re-key after them all wait on this.
                    bool cancelled = false;
                    if (!CurrentPasswordConfirmed(() =>
                        {
                            var ask = new PasswordDialog(
                                _host.Loc("Str_Pw_CurrentHead"),
                                _host.Loc("Str_Pw_CurrentBody"),
                                _host.Loc("Str_Btn_OK")) { Owner = _host.Window };
                            ask.ShowDialog();
                            cancelled = !ask.Confirmed;
                            return ask.Confirmed ? ask.Password : null;
                        }))
                    {
                        if (!cancelled) _host.SetStatus(_host.Loc("Str_Pw_WrongPw"));
                        return;
                    }
                    var dlg = new PasswordDialog(
                        _host.Loc("Str_Pw_ChangeHead"),
                        _host.Loc("Str_Pw_ChangeBody") + "\n\n" + _host.Loc("Str_Pw_OldCopies"),
                        _host.Loc("Str_Btn_Apply"), showConfirm: true) { Owner = _host.Window };
                    dlg.ShowDialog();
                    if (!dlg.Confirmed) return;
                    if (dlg.Password != dlg.PasswordConfirm)
                    {
                        _host.SetStatus(_host.Loc("Str_St_PwMismatch"));
                        return;
                    }
                    string? before = NoteStore.CaptureBackupSource()?.Password;
                    NoteStore.SetPassword(string.IsNullOrEmpty(dlg.Password) ? null : dlg.Password);
                    _dbPassword = string.IsNullOrEmpty(dlg.Password) ? null : dlg.Password;
                    _host.SetStatus(_host.Loc(NoteStore.HasPassword ? "Str_St_PwChanged" : "Str_St_PwRemoved"));
                    RekeyBackups(before, _dbPassword);
                }
            }
            catch (Exception ex)
            {
                _host.SetStatus(string.Format(_host.Loc("Str_St_PwFailed"), ex.Message));
            }
            _host.ShowLockState(NoteStore.HasPassword);
        }

        // Backups taken before the change would otherwise keep the old password, or none, so a
        // password changed after a leak would not protect history. The password has already
        // changed and said so; this runs off the UI thread (a few key derivations per backup,
        // maybe on a network folder, froze the window), one change after another so a second
        // change re-keys from the first one's password. The status line only speaks up again
        // when backups were left under an earlier password or the folder could not be listed.
        private System.Threading.Tasks.Task _rekey = System.Threading.Tasks.Task.CompletedTask;

        private void RekeyBackups(string? oldPassword, string? newPassword)
        {
            if (BackupService.Folder is not string folder) return;
            string dbFile = NoteStore.ActiveDbFile;
            var ui = _host.Window.Dispatcher;
            _rekey = _rekey.ContinueWith(_ =>
            {
                BackupService.RekeyResult result;
                try { result = BackupService.RekeyBackups(folder, dbFile, oldPassword, newPassword); }
                catch (Exception ex) { result = new BackupService.RekeyResult(0, 0, ex.Message); }
                if (result.Error == null && result.Skipped == 0) return;
                ui.BeginInvoke(new Action(() => _host.SetStatus(result.Error != null    // strings are UI-thread resources
                    ? string.Format(_host.Loc("Str_St_BackupsNotReached"), result.Error)
                    : string.Format(_host.Loc("Str_St_BackupsNotRekeyed"), result.Skipped))));
            }, System.Threading.Tasks.TaskScheduler.Default);
        }

        /// <summary>Waits for a re-key still running. Pool threads die with the process, so
        /// quitting right after a password change would otherwise leave backups on the old
        /// password without a word. The main window calls this as it closes.</summary>
        internal void FinishRekey() => _rekey.Wait();
    }
}
