using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using KillerFamily.Compat;
using KillerNotes.Controls;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The backup on the schedule and with Shift+F6. A demo takes none, so the tests ask the window for it directly.</summary>
    public sealed class BackupWindowTests
    {
        private static readonly byte[] Photo = new byte[1 << 20];

        private static void Ask(MainWindow window, bool scheduled = false) =>
            typeof(MainWindow).GetMethod("RunBackup", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [scheduled]);

        private static async Task WithAFolder(Func<string, Task> test)
        {
            string folder = Path.Combine(Path.GetTempPath(), "kn-backups-" + Guid.NewGuid().ToString("N"));
            var before = BackupService.Settings;
            var settings = new Dictionary<string, string>();
            BackupService.Settings = new(name => settings.TryGetValue(name, out var v) ? v : null, (name, value) => settings[name] = value, name => settings.Remove(name));
            settings[BackupService.FolderSetting] = folder;
            var added = new List<long>();
            try
            {
                new Random(1).NextBytes(Photo);
                for (int i = 0; i < 50; i++) added.Add(NoteStore.Create("Photo " + i, Photo, ""));   // about 50 MB
                await test(folder);
            }
            finally
            {
                BackupService.Stop();
                NoteStore.Open();
                foreach (long id in added) NoteStore.DeleteForever(id);
                BackupService.Settings = before;
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
                else File.Delete(folder);
            }
        }

        [Fact]
        public Task TheWindowStaysUsable() => RealWindow.Run(real => WithAFolder(async folder =>
        {
            var clock = Stopwatch.StartNew();
            Ask(real.Window);
            Assert.True(clock.ElapsedMilliseconds < 1000, $"The window stood still for {clock.ElapsedMilliseconds} ms.");
            Assert.True(BackupService.IsRunning);
            Ask(real.Window);   // pressed again

            await real.Until(() => !BackupService.IsRunning, "the backup", 60);
            string made = Path.GetFileName(Assert.Single(Directory.GetFiles(folder)));
            await real.Until(() => real.Status.Contains(made), "the word about it");
        }));

        [Fact]
        public Task AFailureIsTold() => RealWindow.Run(real => WithAFolder(async folder =>
        {
            File.WriteAllText(folder, "a file where the folder should be");
            Ask(real.Window);
            await real.Until(() => real.Status.StartsWith("Backup failed"), "the word about it");
        }));

        [Fact]
        public Task ClosingInTheMiddleLeavesNoHalfFile() => RealWindow.Run(real => WithAFolder(async folder =>
        {
            var window = new MainWindow();
            bool closed = false;
            window.Closed += (_, _) => closed = true;
            window.Show();
            for (int i = 0; i < 20; i++) { real.Settle(); await Task.Delay(20); }
            Anim.Enabled = false;
            try
            {
                Ask(window);
                await real.Until(() => Directory.Exists(folder) && Directory.GetFiles(folder).Any(), "the copy");
                Assert.True(BackupService.IsRunning);
                window.Close();
                Assert.True(closed);
                Assert.False(BackupService.IsRunning);
                Assert.Empty(Directory.GetFiles(folder));
            }
            finally { Anim.Enabled = true; NoteStore.Open(); real.Window.Activate(); }
        }));
    }
}
