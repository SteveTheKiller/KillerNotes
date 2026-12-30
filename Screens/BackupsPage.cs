using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>A folder somebody picked, which Android lets the app write to again after a restart.</summary>
    internal sealed class PickedFolder(IStorageFolder folder) : IBackupFolder
    {
        public async Task<IReadOnlyList<string>> Names()
        {
            var names = new List<string>();
            await foreach (var item in folder.GetItemsAsync()) if (item is IStorageFile) names.Add(item.Name);
            return names;
        }

        public async Task<Stream> Create(string name) =>
            await ((await folder.CreateFileAsync(name)) ?? throw new IOException(name)).OpenWriteAsync();

        public async Task<Stream> Open(string name) => await (await File(name)).OpenReadAsync();

        public async Task Delete(string name) => await (await File(name)).DeleteAsync();

        private async Task<IStorageFile> File(string name) =>
            await folder.GetFileAsync(name) ?? throw new FileNotFoundException(name);
    }

    /// <summary>One in the app's own storage, which is where sync keeps its backups.</summary>
    internal sealed class AppFolder(string path) : IBackupFolder
    {
        public Task<IReadOnlyList<string>> Names() => Task.FromResult<IReadOnlyList<string>>([.. Directory.EnumerateFiles(path).Select(p => Path.GetFileName(p))]);
        public Task<Stream> Create(string name) => Task.FromResult<Stream>(File.Create(Path.Combine(path, name)));
        public Task<Stream> Open(string name) => Task.FromResult<Stream>(File.OpenRead(Path.Combine(path, name)));
        public Task Delete(string name) { File.Delete(Path.Combine(path, name)); return Task.CompletedTask; }
    }

    /// <summary>Backups of the open database to a folder outside the app, by hand and when the app is left.</summary>
    internal sealed class BackupsPage : Page
    {
        internal BackupsPage(AppView app) : base(app) => Fill();

        internal override bool HoldsNote => false;

        private static DateTime? Last(Settings s, string dbFile) =>
            DateTime.TryParse(s[PhoneBackup.LastSetting(dbFile)], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var when) ? when : null;

        /// <summary>What the Settings line says under its title.</summary>
        internal static string Summary(AppView app)
        {
            var w = app.Kit.W;
            if (app.Settings[PhoneBackup.FolderSetting] == null) return w["Bk_NoFolder"];
            return Last(app.Settings, NoteStore.ActiveDbFile) is { } last ? w.Of("Bk_Last", w.OfRegion(last.ToLocalTime().ToString("g", CultureInfo.CurrentCulture))) : w["Bk_Never"];
        }

        private void Fill()
        {
            var s = App.Settings;
            var all = new StackPanel();
            all.Children.Add(Line(W["Bk_Folder"], s[PhoneBackup.FolderNameSetting] ?? W["Bk_PickFolderTitle"], K.Icon("right", 14, "MutedTextBrush"), () => _ = PickFolder()));

            int days = PhoneBackup.Days(s[PhoneBackup.DaysSetting]);
            string Every(int d) => W[d == 1 ? "Bk_Daily" : d == 7 ? "Bk_Weekly" : "About_IdleLockOff"];
            Pick(all, W["Bk_Interval"], W["Phone_BackupWhen"], Every(days),
                PhoneBackup.DayChoices.Select(d => (Every(d), d == days, (Action)(() => s.Set(PhoneBackup.DaysSetting, d)))));
            int keep = PhoneBackup.Keep(s[PhoneBackup.KeepSetting]);
            Pick(all, W["Bk_Keep"], null, keep.ToString(CultureInfo.CurrentCulture),
                PhoneBackup.KeepChoices.Select(k => (k.ToString(CultureInfo.CurrentCulture), k == keep, (Action)(() => s.Set(PhoneBackup.KeepSetting, k)))));

            var state = K.Text(Summary(App), 14, "MutedTextBrush");
            state.Margin = new(0, 16, 0, 0);
            all.Children.Add(state);
            if (s[FailureSetting] is { Length: > 0 } failure)
            {
                var failed = K.Text(W.Of("Bk_Failed", failure), 13.5, "WarnBrush");
                failed.TextWrapping = TextWrapping.Wrap;
                all.Children.Add(failed);
            }

            var now = K.Primary("export", W["Btn_BackupNow"], () => _ = BackUpNow(), words: true);
            now.Margin = new(0, 16, 0, 0);
            all.Children.Add(now);
            var restore = K.Act("import", W["Btn_RestoreBackup"], () => _ = ChooseRestore(), words: true);
            restore.HorizontalAlignment = HorizontalAlignment.Center;
            all.Children.Add(restore);
            var note = K.Text(W[NoteStore.HasPassword ? "Bk_Note" : "Phone_BackupPlain"], 13, "MutedTextBrush");
            note.TextWrapping = TextWrapping.Wrap;
            note.Margin = new(0, 8, 0, 0);
            all.Children.Add(note);
            Child = Titled(W["Bk_Title"], all);
        }

        private void Pick(StackPanel all, string title, string? hint, string now, IEnumerable<(string Text, bool IsChosen, Action Action)> choices) =>
            all.Children.Add(Line(title, hint, Choice(now), () => Dialogs.List(App, title, choices.Select(c => (c.Text, (string?)null, c.IsChosen, (Action)(() => { c.Action(); Fill(); }))))));

        private const string FailureSetting = "BackupFailure";

        private async Task PickFolder()
        {
            if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } files) return;
            var picked = await App.Pick(() => files.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = W["Bk_PickFolderTitle"] }));
            if (picked.Count == 0) return;
            string? bookmark = picked[0].CanBookmark ? await picked[0].SaveBookmarkAsync() : null;
            if (bookmark == null) { App.Toast(W.Of("Bk_Failed", picked[0].Name)); return; }
            App.Settings[PhoneBackup.FolderSetting] = bookmark;
            App.Settings[PhoneBackup.FolderNameSetting] = picked[0].Name;
            Fill();
        }

        private static async Task<IBackupFolder?> Folder(AppView app)
        {
            if (app.Settings[PhoneBackup.FolderSetting] is not { } bookmark || TopLevel.GetTopLevel(app)?.StorageProvider is not { } files) return null;
            return await app.Host.BackupFolder(files, bookmark);
        }

        private async Task BackUpNow()
        {
            if (!NoteStore.IsOpen || !App.Note.SaveNow()) return;
            if (await Run(App, by: true) is { } name) App.Toast(W.Of("Bk_Done", name));
            Fill();
        }

        // The one that is being written. A second beside it would copy the same notes and push out an older one.
        private static Task? _running;

        /// <summary>Backs up the open database, after one that is still being written. Returns the name
        /// written, or null after saying what went wrong.</summary>
        private static async Task<string?> Run(AppView app, bool by)
        {
            while (_running is { } other) await other;
            var written = new TaskCompletionSource();
            _running = written.Task;
            try { return await Write(app, by); }
            finally
            {
                _running = null;
                written.SetResult();
            }
        }

        private static async Task<string?> Write(AppView app, bool by)
        {
            var w = app.Kit.W;
            if (NoteStore.CaptureBackupSource() is not { } source) return null;
            string dbFile = NoteStore.ActiveDbFile;
            try
            {
                if (await Folder(app) is not { } folder) { if (by) app.Toast(w["Bk_NoFolder"]); return null; }
                string name = await PhoneBackup.Run(folder, app.Host.CacheFolder, DateTime.Now, PhoneBackup.Keep(app.Settings[PhoneBackup.KeepSetting]), source, dbFile);
                app.Settings[PhoneBackup.LastSetting(dbFile)] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                app.Settings[FailureSetting] = null;
                return name;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                app.Settings[FailureSetting] = ex.Message;
                if (by) app.Toast(w.Of("Bk_Failed", ex.Message));
                return null;
            }
        }

        /// <summary>When the app is left: a backup, if one is due. It reads the database through a
        /// connection of its own, so locking the app meanwhile does not stop it.</summary>
        internal static void IfDue(AppView app)
        {
            if (_running != null || !NoteStore.IsOpen || app.Settings[PhoneBackup.FolderSetting] == null) return;
            int days = PhoneBackup.Days(app.Settings[PhoneBackup.DaysSetting]);
            if (!PhoneBackup.IsDue(Last(app.Settings, NoteStore.ActiveDbFile), days, DateTime.UtcNow)) return;
            app.Watch(Run(app, by: false));
        }

        private async Task ChooseRestore()
        {
            string dbFile = NoteStore.ActiveDbFile, none = W["Bk_NoFolder"];
            // Those that sync has made are in the app, also when no folder was picked or it can't be reached.
            var mine = SyncBackup.Of(dbFile).Select(path => (Name: Path.GetFileName(path), Folder: (IBackupFolder)new AppFolder(SyncBackup.Place(dbFile)), Icon: "sync")).ToList();
            try
            {
                if (await Folder(App) is { } folder)
                {
                    mine.AddRange(PhoneBackup.Of(await folder.Names(), dbFile).Select(name => (name, folder, "database")));
                    none = W["Bk_Empty"];
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); App.Toast(none = W.Of("Bk_Failed", ex.Message)); }
            if (mine.Count == 0) { App.Toast(none); return; }
            Dialogs.List(App, W["Btn_RestoreBackup"], mine.OrderByDescending(one => one.Name, StringComparer.Ordinal)
                .Select(one => (one.Name, (string?)one.Icon, false, (Action)(() => _ = Restore(one.Folder, one.Name)))));
        }

        private async Task Restore(IBackupFolder folder, string name)
        {
            try
            {
                string file = await PhoneBackup.Restore(folder, name);
                App.Toast(W.Of("Bk_Restored", file));
            }
            catch (InvalidDataException) { App.Toast(W["Phone_NoDatabase"]); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); App.Toast(W.Of("Bk_Failed", ex.Message)); }
        }
    }
}
