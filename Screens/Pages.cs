using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using KillerNotes.Services;
using Microsoft.Data.Sqlite;

namespace KillerNotes.Screens
{
    /// <summary>The first run: a new database, or a copy of one from a computer.</summary>
    internal sealed class WelcomePage : Page
    {
        internal WelcomePage(AppView app) : base(app)
        {
            var copy = K.Act("import", W["Phone_OpenCopy"], () => app.Watch(DatabasesPage.Import(app)), words: true);
            copy.HorizontalAlignment = HorizontalAlignment.Center;
            var note = K.Text(W["Phone_CopyNote"], 13.5, "MutedTextBrush");
            note.TextAlignment = TextAlignment.Center;
            var all = new StackPanel
            {
                Spacing = 18, MaxWidth = 344, Margin = new(28), VerticalAlignment = VerticalAlignment.Center,
                Children = { Brand(), new Border { Height = 12 }, K.Primary("plus", W["Phone_StartNew"], () => DatabasesPage.Create(app, "notes"), words: true), copy, note },
            };
            Child = new DockPanel { Children = { Copyright(), new Scroller(all) } };
        }
    }

    /// <summary>Asks for the password of the database in use.</summary>
    internal sealed class UnlockPage : Page
    {
        private readonly TextBox _box;
        private readonly TextBlock _wrong;
        private readonly Tap _unlock, _other;
        private readonly StackPanel? _byFinger;
        private readonly string _file = NoteStore.ActiveDbFile;

        internal UnlockPage(AppView app) : base(app)
        {
            var circle =new Border { Width = 44, Height = 44, CornerRadius = new(22), Background = K.Veil(0.12), Child = K.Icon("lock", 20, "PrimaryBrush"), Margin = new(0, 0, 14, 0) };
            var what = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { K.Text(_file, 16.5), K.Text(W["Pw_UnlockHead"], 13, "MutedTextBrush") } };
            (var field, _box) = K.Password(W["A11y_Password"]);
            _box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; app.Watch(Unlock(_box.Text ?? "")); } };
            _wrong = K.Text("", 14, "WarnBrush");
            _wrong.IsVisible = false;
            AutomationProperties.SetLiveSetting(_wrong, AutomationLiveSetting.Assertive);
            _unlock = K.Primary("unlock", W["Btn_Unlock"], () => app.Watch(Unlock(_box.Text ?? "")));
            // What other devices have sent since it was locked.
            var arrived = K.Text("", 14);
            arrived.Margin = new(0, 2, 0, 0);
            AutomationProperties.SetLiveSetting(arrived, AutomationLiveSetting.Polite);
            what.Children.Add(arrived);
            void Count() { arrived.Text = SyncBrief.Locked(app.Sync, W.Whole) ?? ""; arrived.IsVisible = arrived.Text.Length > 0; }
            AttachedToVisualTree += (_, _) => { app.Sync.Changed += Count; Count(); };
            DetachedFromVisualTree += (_, _) => app.Sync.Changed -= Count;
            DockPanel.SetDock(circle, Dock.Left);
            var database = new DockPanel { Margin = new(0, 26, 0, 4), Children = { circle, what } };
            var all = new StackPanel { Spacing = 12, MaxWidth = 344, Margin = new(28, 24), VerticalAlignment = VerticalAlignment.Center };
            var brand = Brand(isLow =>
            {
                all.Margin = isLow ? new(28, 4) : new(28, 24);
                all.Spacing = isLow ? 8 : 12;
                database.Margin = isLow ? default : new(0, 26, 0, 4);
            });
            all.Children.AddRange([brand, database, field, _wrong, _unlock]);
            if (app.Host.Fingerprint is { IsReady: true } finger && finger.Holds(_file))
            {
                var round = K.IconButton("fingerprint", W["Phone_UseFingerprint"], () => app.Watch(UseFingerprint()), 34, 72, "PrimaryBrush");
                round.CornerRadius = new(36);
                round.BorderThickness = new(1);
                round.BorderBrush = K.P.Flat("InputBorderBrush");
                round.HorizontalAlignment = HorizontalAlignment.Center;
                round.Margin = new(0, 24, 0, 0);
                var label = K.Text(W["Phone_UseFingerprint"], 13.5, "MutedTextBrush");
                label.HorizontalAlignment = HorizontalAlignment.Center;
                all.Children.Add(_byFinger = new StackPanel { Spacing = 12, Children = { round, label } });
                AttachedToVisualTree += (_, _) => Greet();
            }
            _other = K.Button(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9, Children = { K.Text(W["Pw_OtherDb"], 16, "MutedTextBrush"), K.Icon("down", 11, "MutedTextBrush") } },
                W["Pw_OtherDb"], () => app.Show(new DatabasesPage(app)));
            _other.Padding = new(14, 0);
            _other.HorizontalAlignment = HorizontalAlignment.Center;
            _other.Margin = new(0, 0, 0, 8);
            DockPanel.SetDock(_other, Dock.Bottom);
            Child = new DockPanel { Children = { Copyright(), _other, new Scroller(all) } };
        }

        private bool _asking;

        /// <summary>Asks for the finger by itself, as soon as somebody is there to give it.</summary>
        internal void Greet()
        {
            if (App.Host.Fingerprint is { IsReady: true } finger && finger.Holds(_file))
                Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (!App.IsAway) App.Watch(UseFingerprint()); }, Avalonia.Threading.DispatcherPriority.Background);
        }

        private async Task UseFingerprint()
        {
            if (_asking || App.Host.Fingerprint is not { } finger || !ReferenceEquals(App.Front, this)) return;
            _asking = true;
            try
            {
                string? password = await finger.Get(_file, W.Of("Phone_UnlockTitle", _file), W["Phone_UsePassword"]);
                if (password != null) { await Unlock(password, fromFinger: true); return; }
                // The phone gave the password up, as it does when a new finger was registered.
                if (!finger.Holds(_file)) Say(W["Phone_FingerprintGone"]);
                Kit.Focus(_box);
            }
            finally { _asking = false; }
        }

        private void Say(string text)
        {
            _wrong.Text = text;
            _wrong.IsVisible = true;
            // The phone may not have the password anymore.
            if (_byFinger != null) _byFinger.IsVisible = App.Host.Fingerprint?.Holds(_file) == true;
        }

        internal async Task Unlock(string password, bool fromFinger = false)
        {
            // Another page may have come up over this one while the finger was asked for.
            if (password.Length == 0 || !_unlock.IsEnabled || !ReferenceEquals(App.Front, this)) return;
            // Choosing another database now would change it under the one that is being opened.
            _unlock.IsEnabled = _other.IsEnabled = false;
            _wrong.IsVisible = false;
            Exception? problem;
            try { problem = await App.Unlock(password); }
            finally { _unlock.IsEnabled = _other.IsEnabled = true; }
            if (problem == null) _box.Text = "";
            else if (problem is SqliteException { SqliteErrorCode: 26 })
            {
                if (fromFinger) App.Host.Fingerprint?.Forget(_file);   // changed on another device
                Say(W["Pw_WrongPw"]);
                _box.SelectAll();
                Kit.Focus(_box);
            }
            else
            {
                App.Host.Log(problem);
                Say(W.Of("St_OpenDbFailed", problem.Message));
            }
        }
    }

    /// <summary>The databases on this phone: open one, make one, bring one in, take one out.</summary>
    internal sealed class DatabasesPage : Page
    {
        internal DatabasesPage(AppView app) : base(app) => Fill();

        private void Fill()
        {
            var rows = new StackPanel();
            foreach (var one in Databases.All())
            {
                bool active = one.IsActive && NoteStore.IsOpen;
                var flags = string.Join(", ", new[] { active ? W["Db_FlagActive"] : null, one.IsEncrypted ? W["Db_FlagEncrypted"] : null }.OfType<string>());
                var more = K.IconButton("more", one.File + ", " + W["Card_Actions"], () => Menu(one));
                DockPanel.SetDock(more, Dock.Right);
                rows.Children.Add(new DockPanel { Children = { more, K.Row(one.File, () => Open(App, one.File), one.IsEncrypted ? "lock" : "database", active, flags.Length > 0 ? flags : null) } });
            }
            var create = K.Primary("plus", W["TT_NewDb"], () => Create(App, ""), words: true);
            create.Margin = new(0, 18, 0, 0);
            rows.Children.Add(create);
            var copy = K.Act("import", W["Phone_OpenCopy"], () => App.Watch(Import(App)), words: true);
            copy.HorizontalAlignment = HorizontalAlignment.Center;
            rows.Children.Add(copy);
            var note = K.Text(W["Phone_CopyNote"], 13.5, "MutedTextBrush");
            note.TextAlignment = TextAlignment.Center;
            rows.Children.Add(note);
            Child = Titled(W["Db_Title"], rows);
        }

        private void Menu(Databases.Entry one) => Dialogs.List(App, one.File,
        [
            (W["Btn_Open"], "database", false, () => Open(App, one.File)),
            (W["Ctx_Rename"], "rename", false, () => App.Watch(Rename(one))),
            (W["Phone_SaveCopy"], "export", false, () => App.Watch(SaveCopy(one))),
            (W["Ctx_Delete"], "trash", false, () => App.Watch(Delete(one))),
        ]);

        internal static void Open(AppView app, string file)
        {
            if (app.IsOver) return;   // a copy that was still coming in when the app was left is in the list next time
            if (file == NoteStore.ActiveDbFile && NoteStore.IsOpen) { app.CloseAll(); return; }
            if (!app.PutAway()) return;
            Databases.Choose(file);
            app.CloseAll();
            app.OpenDatabase();
        }

        private async Task Rename(Databases.Entry one)
        {
            string? name = await Dialogs.Line(App, W["Ctx_Rename"], System.IO.Path.GetFileNameWithoutExtension(one.File), W["Btn_Rename"], text => text.Length == 0 ? W["Phone_NeedName"] : null);
            if (name == null) return;
            bool wasOpen = one.IsActive && NoteStore.IsOpen;
            if (wasOpen && !App.PutAway()) return;
            try
            {
                string to = Databases.Rename(one.File, name);
                // The password was kept under the old name.
                if (to != one.File) App.Host.Fingerprint?.Forget(one.File);
                App.Toast(W.Of("Db_Renamed", one.File, to));
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { App.Toast(W.Of("Db_RenameFailed", ex.Message)); }
            if (wasOpen) { App.CloseAll(); App.OpenDatabase(); } else Fill();
        }

        private async Task SaveCopy(Databases.Entry one)
        {
            if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } files || (one.IsActive && NoteStore.IsOpen && !App.Note.SaveNow())) return;
            try
            {
                // Android puts the ending after whatever name it is given.
                var to = await App.Pick(() => files.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = System.IO.Path.GetFileNameWithoutExtension(one.File), DefaultExtension = "db" }));
                if (to == null) return;
                string copy = System.IO.Path.Combine(App.Host.CacheFolder, Guid.NewGuid().ToString("N"));
                try
                {
                    // The open database may have changes that are not in its file yet.
                    if (one.IsActive && NoteStore.CaptureBackupSource() is { } source) await Task.Run(() => NoteStore.BackupFrom(source, copy));
                    else File.Copy(System.IO.Path.Combine(NoteStore.DbDir, one.File), copy);
                    await using var target = await to.OpenWriteAsync();
                    await using var from = File.OpenRead(copy);
                    await from.CopyToAsync(target);
                }
                finally { File.Delete(copy); }
                App.Toast(W.Of("St_ExportedTo", to.Name));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                App.Toast(W.Of("St_ExportFailed", ex.Message));
            }
        }

        private async Task Delete(Databases.Entry one)
        {
            if (!await Dialogs.Ask(App, W.Of("Dlg_DeleteNoteHead", one.File), W["Dlg_DeleteDbBody"], "trash", W["Btn_Delete"])) return;
            bool wasOpen = one.IsActive && NoteStore.IsOpen;
            if (wasOpen) App.PutAway(save: false);
            try
            {
                Databases.Delete(one.File);
                App.Host.Fingerprint?.Forget(one.File);
                App.Toast(W.Of("Db_Deleted", one.File));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Toast(W.Of("Db_DeleteFailed", ex.Message)); }
            if (!one.IsActive) { Fill(); return; }
            App.CloseAll();
            if (Databases.All() is [var first, ..]) { Databases.Choose(first.File); App.OpenDatabase(); }
            else App.Show(new WelcomePage(App), canBack: false);
        }

        /// <summary>Asks for a name and, if wanted, a password.</summary>
        internal static void Create(AppView app, string suggested)
        {
            var (k, w) = (app.Kit, app.Kit.W);
            var name = k.Box(w["Phone_DatabaseName"]);
            name.Text = suggested;
            AutomationProperties.SetName(name, w["Phone_DatabaseName"]);
            var (field, box) = k.Password(w["Phone_PasswordOptional"]);
            var (again, second) = k.Password(w["A11y_ConfirmPassword"]);
            var wrong = k.Text("", 13.5, "WarnBrush");
            wrong.IsVisible = false;
            Dialog dialog = null!;
            var make = k.Primary("tick", w["Btn_Create"], () =>
            {
                string password = box.Text ?? "";
                if (password != (second.Text ?? "")) { wrong.Text = w["Phone_PasswordsDiffer"]; wrong.IsVisible = true; return; }
                if (NoteStore.IsOpen && !app.PutAway()) return;
                string before = NoteStore.ActiveDbFile, file = Databases.Free(name.Text ?? "");
                app.Close(dialog);
                _ = app.Work(() =>
                {
                    Databases.Choose(file);
                    NoteStore.Open();
                    if (password.Length > 0) NoteStore.SetPassword(password);
                }, app.Opened, ex =>
                {
                    // Back to the one before comes first, also when what was begun cannot be removed.
                    Databases.Choose(before);
                    try { Databases.Delete(file); }
                    catch (Exception left) when (left is IOException or UnauthorizedAccessException) { app.Host.Log(left); }
                    if (File.Exists(NoteStore.DbPath)) { app.CloseAll(); app.OpenDatabase(); }
                    app.Toast(w.Of("Db_CreateFailed", ex.Message));
                });
            });
            dialog = Dialogs.Custom(app, w["TT_NewDb"], new StackPanel { Spacing = 10, Children = { k.Field(name), field, again, wrong, k.Text(w["Phone_PasswordLost"], 13, "MutedTextBrush"), make } });
        }

        /// <summary>Brings in a database from a computer as a copy of its own.</summary>
        internal static async Task Import(AppView app)
        {
            var w = app.Kit.W;
            if (TopLevel.GetTopLevel(app)?.StorageProvider is not { } files) return;
            var picked = await app.Pick(() => files.OpenFilePickerAsync(new FilePickerOpenOptions { Title = w["Phone_OpenCopy"] }));
            if (picked.Count == 0) return;
            string file;
            try
            {
                await using var from = await picked[0].OpenReadAsync();
                file = await Databases.Import(from, picked[0].Name);
            }
            catch (InvalidDataException) { app.Toast(w["Phone_NoDatabase"]); return; }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                app.Toast(w.Of("St_AddDbFailed", ex.Message));
                return;
            }
            Open(app, file);
        }
    }

    /// <summary>Sets, changes or takes off the password of the open database, and locks it.</summary>
    internal sealed class PasswordPage : Page
    {
        /// <param name="then">For whoever goes on with something else afterwards. Without it, everything in front of the note closes.</param>
        internal PasswordPage(AppView app, Action? then = null) : base(app)
        {
            bool has = NoteStore.HasPassword;
            var all = new StackPanel { Spacing = 12, Margin = new(0, 8, 0, 0) };
            if (has)
            {
                var now = K.Primary("lock", W["Lock_Now"], app.Lock, words: true);
                now.Margin = new(0, 0, 0, 14);
                all.Children.Add(now);
            }
            all.Children.Add(K.Text(W[has ? "Pw_ChangeHead" : "Pw_SetHead"], 18));
            all.Children.Add(K.Text(W[has ? "Pw_ChangeBody" : "Pw_SetBody"], 14.5, "MutedTextBrush"));
            var (field, box) = K.Password(W["A11y_Password"]);
            var (again, second) = K.Password(W["A11y_ConfirmPassword"]);
            var wrong = K.Text("", 13.5, "WarnBrush");
            wrong.IsVisible = false;
            var apply = K.Primary(has ? "tick" : "lock", W[has ? "Btn_Apply" : "Btn_Encrypt"], () => app.Watch(Apply()));
            async Task Apply()
            {
                string password = box.Text ?? "";
                if (password != (second.Text ?? "")) { wrong.Text = W["St_PwMismatch"]; wrong.IsVisible = true; return; }
                if (password.Length == 0 && !has) { Kit.Focus(box); return; }
                if (password.Length == 0 && !await Dialogs.Ask(app, W["Phone_RemovePassword"], W["Phone_RemovePasswordBody"], "unlock", W["Phone_Remove"])) return;
                if (!app.Note.SaveNow()) return;
                string file = NoteStore.ActiveDbFile;
                _ = app.Work(() =>
                {
                    string? was = NoteStore.CaptureBackupSource()?.Password;
                    NoteStore.SetPassword(password);
                    SyncBackup.NewPassword(SyncBackup.Of(file), was, password);
                }, () =>
                {
                    app.Host.Fingerprint?.Forget(file);   // it holds the old one
                    app.Host.HideFromSwitcher(NoteStore.HasPassword);
                    if (then == null) app.CloseAll(); else app.Close(this);
                    app.Side.Refresh();
                    app.StartSync();   // it ended with the old password
                    then?.Invoke();
                    app.Toast(W[password.Length == 0 ? "St_PwRemoved" : has ? "St_PwChanged" : "St_Encrypted"]);
                }, ex => { app.StartSync(); app.Toast(W.Of("St_PwFailed", ex.Message)); });
            }
            foreach (var one in new Control[] { field, again, wrong, K.Text(W["Phone_PasswordLost"], 13, "MutedTextBrush"), apply }) all.Children.Add(one);
            Child = Titled(W["TT_Lock"], NoteStore.IsReadOnly ? K.Text(W.Of("St_ReadOnly", NoteStore.ReadOnlyOwner ?? "?")) : all);
        }
    }

    internal sealed class SettingsPage : Page
    {
        private static readonly string[] Densities = ["Phone_DensityFull", "Phone_DensityCompact", "Phone_DensityMin"];

        internal SettingsPage(AppView app) : base(app) => Fill();

        internal override bool HoldsNote => false;

        private Border? _sync;

        private string HowSyncStands() => App.Sync.Host!.Say().Headline.Say(SyncBrief.Writer(W.Whole));

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            App.Sync.Changed += ShowSync;
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            App.Sync.Changed -= ShowSync;
            base.OnDetachedFromVisualTree(e);
        }

        // It can be another sentence a moment later. Only that one changes, so the page stays where somebody scrolled it to.
        private void ShowSync()
        {
            if (_sync?.Child is not Tap line || !SyncingPage.IsThere(App)) return;
            string now = HowSyncStands();
            line.GetLogicalDescendants().OfType<TextBlock>().First().Text = now;
            AutomationProperties.SetName(line, now);
        }

        private void Fill()
        {
            var s = App.Settings;
            var all = new StackPanel();
            void Switch(string title, string? hint, string setting, bool otherwise = false, Action? then = null) =>
                all.Children.Add(Line(title, hint, K.Switch(s.Is(setting, otherwise), title, on => { s.Set(setting, on); then?.Invoke(); })));

            all.Children.Add(Heading(W["Phone_Display"]));
            Switch(W["Phone_FullScreen"], W["Phone_FullScreenHint"], "FullScreen", then: App.ApplyFullScreen);
            Switch(W.Name("TT_LineNumbers"), null, "LineNumbers", then: App.Note.NumberLines);
            int density = Math.Clamp(s.Number("SidebarDensity", 0), 0, 2);
            Pick(all, W["Phone_Density"], W[Densities[density]], Densities.Select((key, i) => (W[key], i == density, (Action)(() => { s.Set("SidebarDensity", i); App.Side.Build(); }))));

            all.Children.Add(Heading(W["Settings_Lock"]));
            if (App.Host.Fingerprint is { IsReady: true } finger)
                all.Children.Add(Line(W["Phone_Fingerprint"], W[NoteStore.HasPassword ? "Phone_FingerprintHint" : "Phone_NeedsPassword"],
                    NoteStore.HasPassword ? K.Switch(finger.Holds(NoteStore.ActiveDbFile), W["Phone_Fingerprint"], on => App.Watch(Fingerprint(finger, on))) : null));
            Switch(W["Phone_LockScreen"], null, LockRules.OnScreenLock, true);
            int minutes = s.Number(LockRules.AfterMinutes, 5);
            string After(int m) => m < 0 ? W["About_IdleLockOff"] : m == 0 ? W["Phone_AtOnce"] : m == 1 ? W["Phone_OneMinute"] : W.Of("About_IdleLockMinutes", m);
            Pick(all, W["Phone_LockAfter"], After(minutes), LockRules.Choices.Select(m => (After(m), m == minutes, (Action)(() => s.Set(LockRules.AfterMinutes, m)))));

            all.Children.Add(Heading(W["Settings_Behavior"]));
            Switch(W["Settings_NewNoteInBody"], W["Phone_NewNoteInBodyHint"], "NewNoteInBody");
            Switch(W["About_ShowTips"], null, AppView.ShowTips, true);

            if (App.Host.Speech != null)
            {
                all.Children.Add(Heading(W["Dict_Title"]));
                all.Children.Add(Line(W["Whisper_Title"], W["Phone_SpeechHint"], K.Icon("right", 14, "MutedTextBrush"), () => App.Show(new SpeechPage(App))));
            }

            if (SyncingPage.IsThere(App))
            {
                all.Children.Add(Heading(W["Sync_Title"]));
                all.Children.Add(_sync = Line(HowSyncStands(), null, K.Icon("right", 14, "MutedTextBrush"), () => SyncingPage.Show(App, Fill)));
            }

            all.Children.Add(Heading(W["Bk_Title"]));
            all.Children.Add(Line(BackupsPage.Summary(App), null, K.Icon("right", 14, "MutedTextBrush"), () => App.Show(new BackupsPage(App), Fill)));

            all.Children.Add(Heading(W["Trash"]));
            int days = TrashRetention.Days;
            string Days(int d) => d == 0 ? W["Phone_KeepForever"] : W.Of("Phone_Days", d);
            Pick(all, W["Phone_KeepDeleted"], Days(days), new[] { 7, 30, 90, 365, 0 }.Append(days).Distinct().Select(d => (Days(d), d == days, (Action)(() => TrashRetention.TrySave(d.ToString(CultureInfo.InvariantCulture))))));
            Child = Titled(W["Settings_Title"], all);
        }

        private void Pick(StackPanel all, string title, string now, IEnumerable<(string Text, bool IsChosen, Action Action)> choices) =>
            all.Children.Add(Line(title, null, Choice(now), () => Dialogs.List(App, title, choices.Select(c => (c.Text, (string?)null, c.IsChosen, (Action)(() => { c.Action(); Fill(); }))))));

        private async Task Fingerprint(IFingerprint finger, bool on)
        {
            string file = NoteStore.ActiveDbFile;
            if (!on) { finger.Forget(file); return; }
            // The app does not keep the password anywhere it could read it from.
            var done = new TaskCompletionSource<string?>();
            var (field, box) = K.Password(W["A11y_Password"]);
            var wrong = K.Text("", 13.5, "WarnBrush");
            wrong.IsVisible = false;
            string? password = null;
            Dialog dialog = null!;
            async void Check()
            {
                string typed = box.Text ?? "";
                if (!await Task.Run(() => Databases.Opens(file, typed))) { wrong.Text = W["Pw_WrongPw"]; wrong.IsVisible = true; return; }
                password = typed;
                App.Close(dialog);
            }
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Check(); } };
            dialog = Dialogs.Custom(App, W["Phone_Fingerprint"], new StackPanel { Spacing = 10, Children = { field, wrong, K.Primary("tick", W["Phone_Continue"], Check) } }, W["Phone_FingerprintAsk"], () => done.TrySetResult(password));
            Kit.Focus(box);
            if (await done.Task is { } right)
            {
                try { await finger.Keep(file, right, W["Phone_Fingerprint"], W["Btn_Cancel"]); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); App.Toast(W["Phone_FingerprintFailed"]); }
            }
            Fill();
        }
    }

    internal sealed class AboutPage : Page
    {
        internal AboutPage(AppView app) : base(app)
        {
            var signature = app.Host.Signature;
            var sum = Code(W["About_Computing"]);
            var facts = new StackPanel { Spacing = 14, Children = { Fact(W["About_Version"], K.Text(app.Host.Version, 15, "PrimaryBrush")) } };
            facts.Children.Add(Fact(W["About_Publisher"], K.Text(signature?.Publisher ?? W["About_Unsigned"], 15)));
            if (signature is { } signed) facts.Children.Add(Fact(W["About_Thumbprint"], Code(signed.Thumbprint)));
            // The Windows app is an EXE and this one is an APK. The rest of the label is the same.
            if (app.Host.AppFile is { } file)
            {
                facts.Children.Add(Fact(W["About_Sha"].Replace("EXE", "APK", StringComparison.Ordinal), sum));
                _ = Sum(file, sum);
            }
            Child = Titled(W["About_Title"], new StackPanel
            {
                Spacing = 14, Margin = new(0, 10, 0, 0),
                Children =
                {
                    K.Brand(64, 26, 13),
                    Description(),
                    new StackPanel { Children = { Link("killernotes.net"), Link("github.com/SteveTheKiller/KillerNotes"), Link("killernotes.net/privacy", W["Phone_PrivacyPolicy"]) } },
                    new Border
                    {
                        Child = facts, Padding = new(14, 12), Background = K.P["TextFieldBrush"],
                        BorderBrush = K.P["InputBorderBrush"], BorderThickness = new(1), CornerRadius = K.P.Corner("PanelCornerRadius"),
                    },
                    Copyright(),
                },
            });
        }

        // The sentence of the Windows app, with the same link in it.
        private TextBlock Description()
        {
            const string tools = "Killer Tools";
            var link = K.Button(K.Text(tools, 14.5, "PrimaryBrush", TextWrapping.NoWrap), tools, () => Open("killertools.net"), 0);
            // A finger gets more than the line of text, and the lines stay as close as they are.
            (link.Padding, link.Margin) = (new(0, 10), new(0, -10));
            // Without this it would stand on the line like a picture.
            TextBlock.SetBaselineOffset(link, new FormattedText(tools, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Kit.Sans), 14.5, null).Baseline);
            var text = K.Text("", 14.5, "MutedTextBrush");
            text.Inlines = [new Run(W["About_DescA"]), new InlineUIContainer(link), new Run(W["About_DescB"])];
            AutomationProperties.SetName(text, W["About_DescA"] + tools + W["About_DescB"]);
            return text;
        }

        private StackPanel Fact(string name, Control value) => new() { Spacing = 2, Children = { K.Text(name, 12, "DimTextBrush"), value } };

        // Letters and digits that mean the same in every language, so they always read from left to right.
        private TextBlock Code(string text)
        {
            var code = K.Text(text, 12.5, "MutedTextBrush");
            code.FlowDirection = FlowDirection.LeftToRight;
            Put(code, text);
            return code;
        }

        // A SHA-256 is two lines of the same length, and one value to a screen reader.
        private static void Put(TextBlock code, string text)
        {
            code.Text = text.Length == 64 ? text[..32] + "\n" + text[32..] : text;
            AutomationProperties.SetName(code, text);
        }

        private Tap Link(string address, string? words = null)
        {
            var link = K.TextButton(words ?? address, () => Open(address));
            link.HorizontalAlignment = HorizontalAlignment.Left;
            link.Padding = default;
            link.MinHeight = 40;
            return link;
        }

        private async Task Sum(string file, TextBlock into)
        {
            try
            {
                Put(into, await Task.Run(() =>
                {
                    using var bytes = File.OpenRead(file);
                    return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
                }));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Host.Log(ex); Put(into, ex.Message); }
        }
    }
}
