using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KillerNotes.Services;

namespace KillerNotes.Controls
{
    // Backups for one database (1.3.1): the schedule settings, the copies that exist in the
    // backup folder, Back up now, and Restore, which copies a backup into the data folder as a
    // NEW database and hands its name back so the Databases dialog can select it. Settings are
    // saved as they change; there is no OK to forget.
    internal partial class BackupDialog : Window
    {
        private bool _closeFaded;

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (Anim.FadeOutAndClose(this, ref _closeFaded)) { e.Cancel = true; return; }
            base.OnClosing(e);
        }

        private readonly string _dbFile;
        private readonly bool _loading = true;   // the combos fire SelectionChanged while being set up
        private bool _busy;                       // a backup or test restore is running off the UI thread

        /// <summary>The database file a restore created, or null.</summary>
        public string? RestoredDatabase { get; private set; }

        private static string Loc(string key) =>
            Application.Current.TryFindResource(key) as string ?? key;

        public BackupDialog(string dbFile)
        {
            _dbFile = dbFile;
            InitializeComponent();
            DialogShortcuts.Button(this, BrowseBtn, "Ctrl+O", Key.O, ModifierKeys.Control);
            DialogShortcuts.Button(this, BackupNowBtn, "Ctrl+B", Key.B, ModifierKeys.Control);
            DialogShortcuts.Button(this, RestoreBtn, "Ctrl+R", Key.R, ModifierKeys.Control);
            DialogShortcuts.Button(this, TestRestoreBtn, "Ctrl+T", Key.T, ModifierKeys.Control);
            DialogShortcuts.Button(this, DoneBtn, "Enter", Key.Enter);
            DialogShortcuts.Bind(this, DoneBtn, "Esc", Key.Escape, ModifierKeys.None, CloseUnlessBusy);
            DialogShortcuts.Describe(DoneBtn, "Enter / Esc");
            DialogShortcuts.Describe(TitleBar, "Esc");
            DialogShortcuts.Bind(this, EnableBox, "Alt+E", Key.E, ModifierKeys.Alt, () =>
            {
                EnableBox.IsChecked = EnableBox.IsChecked != true;
                Setting_Changed(this, new RoutedEventArgs());
            });
            DialogShortcuts.Bind(this, IntervalBox, "Alt+I", Key.I, ModifierKeys.Alt, () => { IntervalBox.Focus(); IntervalBox.IsDropDownOpen = true; });
            DialogShortcuts.Bind(this, KeepBox, "Alt+K", Key.K, ModifierKeys.Alt, () => { KeepBox.Focus(); KeepBox.IsDropDownOpen = true; });
            Loaded += (_, _) => Anim.FadeIn(RootBorder);

            DbName.Text = dbFile;
            EnableBox.IsChecked = BackupService.Hours > 0;
            FolderBox.Text = BackupService.Folder ?? "";
            SelectByTag(IntervalBox, (BackupService.Hours > 0 ? BackupService.Hours : BackupService.DefaultHours).ToString());
            SelectByTag(KeepBox, BackupService.Keep.ToString());
            _loading = false;
            Refresh();
        }

        private static void SelectByTag(ComboBox box, string tag)
        {
            foreach (var obj in box.Items)
                if (obj is ComboBoxItem item && (item.Tag as string) == tag) { box.SelectedItem = item; return; }
            box.SelectedIndex = 0;
        }

        private static int TagOf(ComboBox box, int fallback) =>
            box.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag as string, out int v) ? v : fallback;

        // ---- Settings ----

        private void Setting_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            int hours = EnableBox.IsChecked == true ? TagOf(IntervalBox, BackupService.DefaultHours) : 0;
            BackupService.Settings.Set(BackupService.HoursSetting, hours.ToString());
            BackupService.Settings.Set(BackupService.KeepSetting, TagOf(KeepBox, BackupService.DefaultKeep).ToString());
            UpdateStatus();
        }

        private void Browse_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new FileDialog(FileDialogMode.Folder)
            {
                Title = Loc("Str_Bk_PickFolderTitle"),
                InitialDirectory = BackupService.Folder ?? "",
                AcceptHighlightedFolder = true,
            };
            string? picked = dlg.ShowDialog(this) == true ? dlg.FileName : null;
            if (string.IsNullOrWhiteSpace(picked)) return;
            BackupService.Settings.Set(BackupService.FolderSetting, picked!);
            FolderBox.Text = picked;
            Refresh();
        }

        // ---- The list ----

        private void Refresh()
        {
            BackupList.Items.Clear();
            string? folder = BackupService.Folder;
            var backups = folder == null ? [] : BackupService.ListBackups(folder, _dbFile);
            // Those that sync has made are beside the notepad, also when no folder was picked.
            var bySync = SyncBackup.Of(_dbFile);
            backups = [.. backups.Concat(bySync.Select(path => new FileInfo(path))).OrderByDescending(f => BackupService.StampOf(f.Name), StringComparer.Ordinal)];
            foreach (var f in backups)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                var name = new TextBlock { Text = f.Name, FontSize = 12 };
                name.SetResourceReference(TextBlock.FontFamilyProperty, "SidebarFont");
                var meta = new TextBlock
                {
                    Text = $"   {Math.Max(1, f.Length / 1024):N0} KB" + (bySync.Contains(f.FullName) ? "   " + Loc("Str_Sync_Title") : ""),
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                meta.SetResourceReference(TextBlock.FontFamilyProperty, "SidebarFont");
                meta.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
                row.Children.Add(name);
                row.Children.Add(meta);
                var item = new ListBoxItem { Tag = f.FullName, Content = row };
                System.Windows.Automation.AutomationProperties.SetName(item, name.Text + meta.Text);
                BackupList.Items.Add(item);
            }
            EmptyText.Visibility = backups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            RestoreBtn.IsEnabled = false;
            TestRestoreBtn.IsEnabled = backups.Count > 0;
            BackupNowBtn.IsEnabled = folder != null;
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            if (BackupService.Folder == null) { DlgStatus.Text = Loc("Str_Bk_NoFolder"); return; }
            DlgStatus.Text = BackupService.LastBackup(_dbFile) is DateTime t
                ? string.Format(Loc("Str_Bk_Last"), t.ToString("yyyy-MM-dd HH:mm"))
                : Loc("Str_Bk_Never");
            // A failure since the last success stays in view until a backup works (1.6.0).
            if (BackupService.StateOf(_dbFile, DateTime.Now) == BackupState.Failing && BackupService.LastFailure(_dbFile) is { } f)
                DlgStatus.Text += " " + string.Format(Loc("Str_Bk_WarnFailingTip"), f.When.ToString("yyyy-MM-dd HH:mm"), f.Reason);
        }

        private void BackupList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
            RestoreBtn.IsEnabled = !_busy && BackupList.SelectedItem != null;

        // Copying and checking a large notepad takes a while, so it runs on a worker thread and the
        // buttons that act on the backups wait until it is done.
        private void SetBusy(bool busy)
        {
            _busy = busy;
            BackupNowBtn.IsEnabled = !busy && BackupService.Folder != null;
            TestRestoreBtn.IsEnabled = !busy && BackupList.Items.Count > 0;
            RestoreBtn.IsEnabled = !busy && BackupList.SelectedItem != null;
        }

        // ---- Actions ----

        private async void BackupNow_Click(object sender, RoutedEventArgs e)
        {
            if (BackupService.Folder is not string folder) { DlgStatus.Text = Loc("Str_Bk_NoFolder"); return; }
            // The open notepad's file and key are read here, on the UI thread: the worker backs up
            // through its own connection, so autosave, MCP commands and a lock closing the store
            // cannot reach it.
            var live = BackupService.CaptureLive(_dbFile);
            SetBusy(true);
            try
            {
                string path = await Task.Run(() => BackupService.BackupNow(folder, _dbFile, DateTime.Now, BackupService.Keep, live));
                SetBusy(false);
                Refresh();
                DlgStatus.Text = string.Format(Loc("Str_Bk_Done"), Path.GetFileName(path));
            }
            catch (Exception ex)
            {
                SetBusy(false);
                DlgStatus.Text = string.Format(Loc("Str_Bk_Failed"), ex.Message);
            }
        }

        private void Restore_Click(object sender, RoutedEventArgs e)
        {
            if ((BackupList.SelectedItem as ListBoxItem)?.Tag is not string path) return;
            try
            {
                RestoredDatabase = BackupService.RestoreToDataFolder(path, DateTime.Now);
                DlgStatus.Text = string.Format(Loc("Str_Bk_Restored"), RestoredDatabase);
            }
            catch (Exception ex)
            {
                DlgStatus.Text = string.Format(Loc("Str_Bk_Failed"), ex.Message);
            }
        }

        /// <summary>Test restore (1.6.0): the selected backup, or the newest, read back from a
        /// temporary copy with its password, and set beside the notepad's own counts when known.</summary>
        private async void TestRestore_Click(object sender, RoutedEventArgs e)
        {
            var row = BackupList.SelectedItem as ListBoxItem ?? (BackupList.Items.Count > 0 ? BackupList.Items[0] as ListBoxItem : null);
            if (row?.Tag is not string path) return;
            string name = Path.GetFileName(path);
            bool encrypted = NoteStore.IsEncryptedFile(path);
            string heading = Loc("Str_Bk_TestHead");
            RestoreCheck check;
            while (true)
            {
                string? password = null;
                if (encrypted)
                {
                    var prompt = new PasswordDialog(heading, string.Format(Loc("Str_Bk_TestPwBody"), name), Loc("Str_Btn_TestRestore")) { Owner = this };
                    prompt.ShowDialog();
                    if (!prompt.Confirmed) return;
                    password = prompt.Password;
                }
                var cursor = Mouse.OverrideCursor;
                Mouse.OverrideCursor = Cursors.Wait;
                SetBusy(true);
                try
                {
                    check = await Task.Run(() => BackupService.TestRestore(path, password));
                    break;
                }
                catch (Microsoft.Data.Sqlite.SqliteException) when (encrypted)
                {
                    heading = Loc("Str_Pw_WrongPw");
                }
                catch (Exception ex)
                {
                    DlgStatus.Text = string.Format(Loc("Str_Bk_TestFailed"), name, ex.Message);
                    return;
                }
                finally { Mouse.OverrideCursor = cursor; SetBusy(false); }
            }

            if (!check.Passed)
            {
                string why = check.Integrity != "ok" ? check.Integrity
                    : string.Format(Loc("Str_Bk_TestBadAttachments"), check.DamagedAttachments, check.Attachments);
                DlgStatus.Text = string.Format(Loc("Str_Bk_TestFailed"), name, why);
                return;
            }
            string text = string.Format(Loc("Str_Bk_TestPassed"), name, check.Notes, check.Attachments);
            if (BackupService.CensusFor(_dbFile) is { } live)
                text += " " + string.Format(Loc("Str_Bk_TestLive"), live.Notes, live.Attachments);
            DlgStatus.Text = text;
        }

        // Closing mid-copy would drop the result the user is waiting for.
        private void CloseUnlessBusy() { if (!_busy) Close(); }

        private void Close_Click(object sender, RoutedEventArgs e) => CloseUnlessBusy();
    }
}
