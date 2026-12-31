using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerFamily.Accessibility;
using KillerFamily.Sync;
using KillerNotes.Controls;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using KillerNotes.Features.Security;
using KillerNotes.Models;
using KillerNotes.Services;
using KillerNotes.Shell;
using Microsoft.Data.Sqlite;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Somebody opens the sync window from the title bar and clicks through it, and a second device meets the notepad in a
    /// real folder. The window is the shared one, so what matters here is what this app does with it.</summary>
    public sealed partial class SyncWindowTests
    {
        private const BindingFlags Own = BindingFlags.Instance | BindingFlags.NonPublic;
        private const int BySelf = 30;   // seconds. The window asks every 3 whether somebody has used the code.
        private const string Password = "sync window test";

        [GeneratedRegex("^([0-9A-Z]{4}-){6}[0-9A-Z]{4}$")]
        private static partial Regex AnyCode();

        /// <summary>The app can sync for the length of a test, and nothing does yet.</summary>
        private static Task Run(Func<RealWindow, SecondDevice, SecurityController, Task> test) => RealWindow.Run(async real =>
        {
            var host = (ISecurityHost)real.Window;
            var security = (SecurityController)typeof(MainWindow).GetField("_security", Own)!.GetValue(real.Window)!;
            using var second = new SecondDevice();
            EngineHost.SyncMeans = second.Here;
            real.WriteNote("start");
            real.Press(Key.S, RawInputModifiers.Control);
            try
            {
                host.ShowLockState(NoteStore.HasPassword);
                var sync = (NoteSync)typeof(MainWindow).GetField("_sync", Own)!.GetValue(real.Window)!;
                await real.Until(() => sync.Host is { IsOff: true }, "a look at a notepad that doesn't sync");
                SecondDevice.Fast(sync.Host!);
                await test(real, second, security);
            }
            finally
            {
                EngineHost.SyncMeans = null;
                if (security.IsLocked) security.Unlock(Password);
                if (NoteStore.HasPassword) NoteStore.SetPassword(null);
                NoteStore.RemoveSyncIds();
                SyncBackup.Delete(NoteStore.ActiveDbFile);
                host.ShowLockState(false);
                real.Press(Key.S, RawInputModifiers.Control);   // so that the next test can leave the note
            }
        });

        private static Button Sign(RealWindow real) => real.Named<Button>("SyncButton");
        private static Task InTheWindow(RealWindow real, Func<SyncDialog, Task> what) => real.InDialog(() => real.Click(Sign(real)), what);

        private static IEnumerable<T> In<T>(Visual box) where T : Control => box.GetVisualDescendants().OfType<T>().Where(c => c.IsEffectivelyVisible);
        private static IEnumerable<string> Reads(TopLevel box) => In<TextBlock>(box).Select(t => t.Text ?? "");
        /// <summary>Waits for something in the window, and says what was there instead.</summary>
        private static async Task In(RealWindow real, TopLevel box, Func<bool> so, string what)
        {
            try { await real.Until(so, what, BySelf); }
            catch (TimeoutException ex) { throw new TimeoutException($"{ex.Message}\nThe window says: " + string.Join(" | ", Reads(box)), ex); }
        }
        private static Task Sees(RealWindow real, TopLevel box, string text) =>
            In(real, box, () => Reads(box).Any(t => t.Contains(text, StringComparison.Ordinal)) && Reads(box).All(t => t != "One moment."), $"\"{text}\"");
        private static async Task Push(RealWindow real, TopLevel box, string name)
        {
            Button? button = null;
            await In(real, box, () => (button = In<Button>(box).FirstOrDefault(b => b.IsEffectivelyEnabled && AutomationProperties.GetName(b) == name)) != null, $"the button \"{name}\"");
            real.Click(button!);
        }
        private static async Task Shoot(string name, TopLevel box)
        {
            if (Environment.GetEnvironmentVariable("KN_WINDOW_SHOTS") is not { Length: > 0 }) return;
            var theme = ThemeManager.Current;
            try
            {
                foreach (var look in new[] { Theme.Black, Theme.Light, Theme.SE98, Theme.TrashPolka })
                {
                    ThemeManager.Apply(look);
                    await Task.Delay(700);
                    RealWindow.Shoot($"{name}-{look}", box);
                }
            }
            finally { ThemeManager.Apply(theme); }
        }

        private static long Count(string path, string? password)
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false, Password = password ?? "" }.ConnectionString);
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "SELECT count(*) FROM notes";
            return (long)command.ExecuteScalar()!;
        }

        private static SyncDesk Desk(TopLevel box) => (SyncDesk)typeof(SyncDialog).GetField("_desk", Own)!.GetValue(box)!;

        // A question that nobody really asked leaves by itself, so it's put back.
        private static void Draw(RealWindow real, TopLevel box, SyncPage page)
        {
            for (int again = 0; again < 5; again++)
            {
                if (Desk(box).Page != page) Desk(box).Open(page);
                typeof(SyncDialog).GetField("_shown", Own)!.SetValue(box, null);
                typeof(SyncDialog).GetMethod("Show", Own | BindingFlags.DeclaredOnly)!.Invoke(box, null);
                real.Settle();
                if (Desk(box).Page == page) return;
            }
            Assert.Fail($"{page} doesn't stay");
        }

        private static void InBothDirections(RealWindow real, TopLevel box, SyncPage page, Action<bool> look)
        {
            var spoke = LocaleManager.Current;
            Draw(real, box, page);
            look(false);
            try
            {
                LocaleManager.Apply(Locale.Ar);
                Draw(real, box, page);
                look(true);
            }
            finally
            {
                LocaleManager.Apply(spoke);
                Draw(real, box, page);
            }
        }

        // Back's arrow stands before its word and Next's after it, each on the side it points to.
        private static void TheArrowsPointTheWayTheyGo(RealWindow real, TopLevel box) => InBothDirections(real, box, SyncPage.Enter, isRight =>
        {
            foreach (string key in new[] { "Back", "Next" })
            {
                var button = In<Button>(box).Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == SyncDialog.Text(key));
                var arrow = In<Glyph>(button).Single();
                var word = In<TextBlock>(button).Single(t => t is not Glyph);
                bool left = (key == "Back") != isRight;
                Assert.Equal(left ? "\uE72B" : "\uE72A", arrow.Text);
                Assert.Equal(left, arrow.TranslatePoint(new(arrow.Bounds.Width / 2, 0), box)!.Value.X < word.TranslatePoint(new(word.Bounds.Width / 2, 0), box)!.Value.X);
            }
        });

        /// <summary>Every page has the same width, and in no language does a row of its buttons go on below.</summary>
        private static void TheButtonsStandInOneRow(RealWindow real, TopLevel box, SyncPage page)
        {
            var spoke = LocaleManager.Current;
            try
            {
                foreach (Locale language in Enum.GetValues<Locale>())
                {
                    LocaleManager.Apply(language);
                    Draw(real, box, page);
                    Assert.Equal(392, ((Control)((ContentControl)box.Content!).Content!).Bounds.Width);
                    foreach (var row in In<WrapPanel>(box))
                    {
                        var buttons = row.Children.Where(b => b.IsVisible).ToArray();
                        Assert.True(buttons.Select(b => b.Bounds.Bottom).Distinct().Count() < 2, $"{language}: " + string.Join(", ", buttons.Select(b => Avalonia.Automation.AutomationProperties.GetName(b) + " " + b.Bounds)));
                    }
                }
            }
            finally
            {
                LocaleManager.Apply(spoke);
                Draw(real, box, page);
            }
        }

        [Fact]
        public Task ItHasAKey() => Run(async (real, _, _) =>
        {
            bool opened = false;
            Assert.EndsWith("Alt+Shift+Y", Assert.IsType<string>(ToolTip.GetTip(Sign(real))));
            await real.InDialog<SyncDialog>(() => real.Press(Key.Y, RawInputModifiers.Alt | RawInputModifiers.Shift), _ => { opened = true; return Task.CompletedTask; });
            Assert.True(opened);
        });

        [Fact]
        public Task ItLetsAnotherDeviceInAndTheOpenNoteGoesOnMeanwhile() => Run(async (real, second, security) =>
        {
            Assert.Empty(SyncBackup.Of(NoteStore.ActiveDbFile));
            real.Type(" and more");   // not saved yet
            await InTheWindow(real, async box =>
            {
                await Sees(real, box, "The same on all your devices");
                Assert.Equal(Environment.MachineName, Assert.Single(In<TextBox>(box)).Text);
                await Shoot("window-off", box);
                await Push(real, box, "Turn on");
                await real.Until(() => Reads(box).Any(t => AnyCode().IsMatch(t)), "the code", BySelf);
                await Shoot("window-invite", box);
                await second.Desk.Enter(Reads(box).First(t => AnyCode().IsMatch(t)));
                Assert.Equal(Path.GetFileNameWithoutExtension(NoteStore.ActiveDbFile), second.Desk.Card?.Name);
                Assert.InRange(second.Desk.Card?.Items ?? 0, 1, NoteStore.List<NoteRecord>().Count);
                await second.Desk.Join();
                await Sees(real, box, "Add " + SecondDevice.Name + "?");
                await Push(real, box, "Add");
                await Sees(real, box, "Save your recovery code");
                await Shoot("window-code", box);
                Assert.Equal(["\uE749Print", "\uE74ESave", "\uE8C8Copy"], In<Button>(box).Where(b => b.IsEffectivelyVisible && In<Glyph>(b).Any() && b.Content is StackPanel)
                    .Select(b => string.Concat(In<TextBlock>(b).Select(t => t.Text))));
                TheButtonsStandInOneRow(real, box, SyncPage.Code);
                Assert.Equal(2, SyncBackup.Of(NoteStore.ActiveDbFile).Count);   // before it was turned on, and before the other one came in
                Assert.All(SyncBackup.Of(NoteStore.ActiveDbFile), path => Assert.True(Count(path, null) > 0));
                Assert.Null(BackupService.LastBackup(NoteStore.ActiveDbFile));   // the scheduled ones go on as before

                // Nobody works on the note while this window is open, so it doesn't wait for it to close.
                await real.Until(() => second.Notes.Contains("Untitled: start and more"), "the typed text over there", BySelf);
                second.Write(OtherDevice.NameOf(real.NoteId), "Untitled", "changed over there");
                await real.Until(() => NoteText.Of(real.Editor.Engine.Note).Trim() == "changed over there", "the open note", BySelf);

                await Push(real, box, "I've saved it");
                await Sees(real, box, "Up to date.");
                await Sees(real, box, "This device");
                await Shoot("window-status", box);
                TheButtonsStandInOneRow(real, box, SyncPage.Status);

                // The answer that deletes is at one side and the two that don't are at the other, in both directions.
                InBothDirections(real, box, SyncPage.Vanished, isRight =>
                {
                    double At(string key) { var b = In<Button>(box).Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == SyncDialog.Text(key)); return b.TranslatePoint(new(b.Bounds.Width / 2, 0), box)!.Value.X; }
                    double middle = box.ClientSize.Width / 2;
                    Assert.True(isRight ? At("DeleteToo") > middle && At("Back") > At("BringBack") : At("DeleteToo") < middle && At("Back") < At("BringBack"));
                    Assert.True(Math.Abs(At("DeleteToo") - At("Back")) > 80, $"{At("DeleteToo")} and {At("Back")}");
                });
                TheButtonsStandInOneRow(real, box, SyncPage.Vanished);
                var theme = ThemeManager.Current;
                try
                {
                    ThemeManager.Apply(Theme.SE98);   // a gray button there, with red words
                    InBothDirections(real, box, SyncPage.Vanished, _ =>
                    {
                        var delete = In<Button>(box).Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == SyncDialog.Text("DeleteToo"));
                        Assert.Equal(Avalonia.Media.Color.Parse("#a81c1c"), Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(delete.Foreground).Color);
                    });
                }
                finally { ThemeManager.Apply(theme); }
            });
            await InTheWindow(real, async box =>
            {
                await Sees(real, box, "Devices");
                await real.InDialog<BackupDialog>(() => _ = Push(real, box, "Backups"), async backups =>
                {
                    Assert.False(box.IsVisible);
                    Assert.Equal(SyncBackup.Of(NoteStore.ActiveDbFile).Select(Path.GetFileName), In<ListBoxItem>(backups).Select(row => In<TextBlock>(row).First().Text));
                    Assert.All(In<ListBoxItem>(backups), row => Assert.EndsWith("Sync", In<TextBlock>(row).Last().Text));
                    await Shoot("window-backups", backups);
                });
            });
        });

        [Fact]
        public Task ANotepadGetsItsPasswordBeforeItJoins() => Run(async (real, second, security) =>
        {
            second.Add("From the phone", "two");
            await second.Desk.TurnOn();
            await real.Until(() => second.Desk.Invitation != null, "the other one's code", BySelf);
            // From an earlier time, and nobody has picked a folder for backups.
            string file = NoteStore.ActiveDbFile;
            Assert.Null(BackupService.Folder);
            SyncBackup.Make(NoteStore.CaptureBackupSource()!.Value, file, new DateTime(2026, 12, 1));
            string old = Assert.Single(SyncBackup.Of(file));

            await InTheWindow(real, async box =>
            {
                await Push(real, box, "Enter a code");
                await Sees(real, box, "Code");
                var field = In<TextBox>(box).First();
                field.Text = second.Desk.Invitation!.Code.ToString();
                real.Settle();
                // The box shows the whole code, in letters of one width.
                var scrolls = In<ScrollViewer>(field).First();
                Assert.True(scrolls.Extent.Width <= scrolls.Viewport.Width, $"{scrolls.Extent.Width} in {scrolls.Viewport.Width}");
                double Wide(string text) => new Avalonia.Media.TextFormatting.TextLayout(text, new(field.FontFamily), field.FontSize, null).WidthIncludingTrailingWhitespace;
                Assert.Equal(Wide("WWWW"), Wide("1111"), 0.01);
                TheArrowsPointTheWayTheyGo(real, box);
                In<TextBox>(box).First().Text = second.Desk.Invitation!.Code.ToString();
                real.Settle();
                await Push(real, box, "Next");
                await Sees(real, box, "Join " + SecondDevice.Name + "?");
                await Sees(real, box, "no password");
                Assert.Equal(Avalonia.Media.Color.Parse("#e0a83f"), Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(In<TextBlock>(box).Single(t => t.Text == "\uE7BA").Foreground).Color);
                await Shoot("window-card", box);
                await real.InDialog<PasswordDialog>(() => _ = Push(real, box, "Encrypt"), async ask =>
                {
                    var (first, again) = (ask.FindControl<TextBox>("PwBox")!, ask.FindControl<TextBox>("PwConfirmBox")!);
                    (first.Text, again.Text) = (Password, Password);
                    real.Click(ask.FindControl<Button>("OkButton")!);
                    await real.Until(() => !ask.IsVisible, "the password to be taken");
                });
                await real.Until(() => NoteStore.HasPassword && !Reads(box).Any(t => t.Contains("no password", StringComparison.Ordinal)), "the notepad to have its password", BySelf);
                await real.Until(() => Opens(old, Password) && !Opens(old, null), "the old backup to have it too", BySelf);

                await Push(real, box, "Join");
                await real.Until(() => { _ = second.Desk.Tick(); return second.Desk.Page == SyncPage.Guest; }, "the question over there", BySelf);
                await second.Desk.LetIn();
                await Sees(real, box, "Join them?");
                await Shoot("window-join", box);
                Assert.Equal([old], SyncBackup.Of(file));
                await Push(real, box, "Join them");
                await real.Until(() => NoteStore.List<NoteRecord>().Any(n => n.Title == "From the phone") && second.Notes.Contains("Untitled: start"), "both to have everything", BySelf);
                Assert.Equal(2, SyncBackup.Of(file).Count);
                Assert.All(SyncBackup.Of(file), path => Assert.True(Count(path, Password) > 0));
            });

            static bool Opens(string path, string? password)
            {
                try { return Count(path, password) > 0; }
                catch (SqliteException) { return false; }
            }
        });

        /// <summary>Nobody is at the keyboard, and what the window shows would let anybody in.</summary>
        [Fact]
        public Task AnAutomaticLockClosesItAndItsCodeIsWorthNothing() => Run(async (real, second, security) =>
        {
            NoteStore.SetPassword(Password);
            ((ISecurityHost)real.Window).ShowLockState(true);
            string code = "";
            await InTheWindow(real, async box =>
            {
                await Push(real, box, "Turn on");
                await real.Until(() => Reads(box).Any(t => AnyCode().IsMatch(t)), "the code", BySelf);
                code = Reads(box).First(t => AnyCode().IsMatch(t));
                // What arrives is only counted once a pass has ended.
                var sync = (NoteSync)typeof(MainWindow).GetField("_sync", Own)!.GetValue(real.Window)!;
                await real.Until(() => sync.Loop?.Status?.State == SyncState.UpToDate, "the first pass", BySelf);
                typeof(MainWindow).GetMethod("LockNow", Own)!.Invoke(real.Window, [true]);
                await real.Until(() => !box.IsVisible, "the window to close");
            });
            await real.Until(() => security.IsLocked, "the lock", BySelf);
            await second.Desk.Enter(code);
            Assert.NotEqual(SyncPage.Card, second.Desk.Page);

            // The sign is what somebody clicks who has the password, and asks for it.
            await real.Until(() => Sign(real).IsVisible, "the sign, which counts now", BySelf);
            await real.InDialog<PasswordDialog>(() => real.Click(Sign(real)), async ask =>
            {
                ask.FindControl<TextBox>("PwBox")!.Text = Password;
                real.Click(ask.FindControl<Button>("OkButton")!);
                await real.Until(() => !ask.IsVisible, "the password to be taken");
            });
            Assert.False(security.IsLocked);
        });

        [Fact]
        public Task SyncsBackupsGoWithANotepadThatIsRenamedOrDeleted() => Run(async (real, _, _) =>
        {
            string file = NoteStore.ActiveDbFile;
            string spare = Path.Combine(NoteStore.DbDir, "Spare.db");
            NoteStore.BackupFrom(NoteStore.CaptureBackupSource()!.Value, spare);
            SyncBackup.Make(new NoteStore.BackupSource(spare, null), "Spare.db", new DateTime(2026, 12, 1));
            var dialog = new DatabasesDialog();
            try
            {
                dialog.Show();
                for (int i = 0; i < 6; i++) { real.Settle(); await Task.Delay(30); }
                Assert.True((bool)typeof(DatabasesDialog).GetMethod("TryRename", Own)!.Invoke(dialog, ["Spare.db", "Work"])!);
                Assert.Empty(SyncBackup.Of("Spare.db"));
                Assert.Equal(["Work-2026-12-01-0000.kndb"], SyncBackup.Of("Work.db").Select(Path.GetFileName));

                var list = dialog.FindControl<ListBox>("DbList")!;
                var row = new ListBoxItem { Tag = "Work.db" };   // a demo lists only its own notepad
                list.Items.Add(row);
                list.SelectedItem = row;
                await real.InDialog<ConfirmDialog>(() => typeof(DatabasesDialog).GetMethod("Delete_Click", Own)!.Invoke(dialog, [dialog, null]), async ask =>
                {
                    real.Click(ask.FindControl<Button>("OkButton")!);
                    await real.Until(() => !ask.IsVisible, "the answer");
                });
                Assert.False(File.Exists(Path.Combine(NoteStore.DbDir, "Work.db")));
                Assert.Empty(SyncBackup.Of("Work.db"));
            }
            finally { dialog.Close(); real.Window.Activate(); real.Settle(); foreach (string name in new[] { "Spare.db", "Work.db" }) File.Delete(Path.Combine(NoteStore.DbDir, name)); }
            Assert.Equal(file, NoteStore.ActiveDbFile);
        });

        /// <summary>The other 29 languages are held against the English one in the phone's StringsTests.</summary>
        [Fact]
        public void EveryTextOfTheWindowIsThere()
        {
            string? folder = AppContext.BaseDirectory;
            while (folder != null && !File.Exists(Path.Combine(folder, "Strings", "en-US.xaml"))) folder = Path.GetDirectoryName(folder);
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            var texts = XDocument.Load(Path.Combine(folder ?? throw new DirectoryNotFoundException("The Strings folder isn't above the tests."), "Strings", "en-US.xaml"))
                .Descendants().Where(e => e.Attribute(x + "Key") != null).ToDictionary(e => (string?)e.Attribute(x + "Key") ?? "", e => e.Value);
            foreach (var (key, with) in SyncDialog.Keys.Concat(SyncSheet.Keys.Select(k => KeyValuePair.Create(k, 0))))
                Assert.Equal((key, string.Join(",", Enumerable.Range(0, with))), (key, string.Join(",", Regex.Matches(texts.GetValueOrDefault(key, "{missing}"), @"\{(\w+)\}").Select(m => m.Groups[1].Value).Distinct().Order(StringComparer.Ordinal))));
        }
    }
}
