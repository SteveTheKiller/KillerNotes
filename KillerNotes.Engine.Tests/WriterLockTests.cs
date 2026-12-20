using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>The lock file that keeps two machines from writing one database on a network
    /// share. Windows and other systems share files by different rules, so it is checked on each.</summary>
    public sealed class WriterLockTests : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), "kn-lock-" + Guid.NewGuid().ToString("N") + ".lock");

        public void Dispose() => File.Delete(_path);

        [Fact]
        public void ASecondWriterIsTurnedAwayUntilTheFirstLetsGo()
        {
            using (var first = NoteStore.TryAcquireLock(_path))
            {
                Assert.NotNull(first);
                using var second = NoteStore.TryAcquireLock(_path);
                Assert.Null(second);
            }
            using var next = NoteStore.TryAcquireLock(_path);
            Assert.NotNull(next);
        }

#if NET   // the .NET Framework build runs on Windows only, and these are about the lock elsewhere
        /// <summary>Another computer can take the lock in the moment it is let go. Its lock has to hold from then on.
        /// Here that is another process, which has the file open and waits for it.</summary>
        [Fact]
        public async Task AWriterWhoTakesTheLockAsItIsLetGoKeepsTheOthersOut()
        {
            if (!OperatingSystem.IsLinux()) return;   // flock is how the lock works there
            var first = NoteStore.TryAcquireLock(_path)!;
            var start = new System.Diagnostics.ProcessStartInfo("flock") { RedirectStandardInput = true, RedirectStandardOutput = true };
            foreach (string part in new[] { _path, "-c", "echo mine; read done" }) start.ArgumentList.Add(part);
            using var other = System.Diagnostics.Process.Start(start)!;
            try
            {
                for (int i = 0; i < 100 && !IsOpenIn(other); i++) await Task.Delay(50);
                Assert.True(IsOpenIn(other));
                NoteStore.ReleaseLock(first);
                Assert.Equal("mine", await other.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)));
                using var third = NoteStore.TryAcquireLock(_path);
                Assert.Null(third);
            }
            finally
            {
                other.StandardInput.WriteLine();
                other.WaitForExit(5000);
            }
        }

        /// <summary>The lock stays in the folder there, so whoever gets into the folder has to be able to take it,
        /// whatever group they are in and whatever rights the notepad had.</summary>
        [Fact]
        public void ALockThatStaysCanBeTakenByEveryoneInTheFolder()
        {
            if (OperatingSystem.IsWindows()) return;
            string notepad = Notepad;
            File.WriteAllText(notepad, "");
            try
            {
                File.SetUnixFileMode(notepad, UnixFileMode.UserRead);
                NoteStore.ReleaseLock(NoteStore.TryAcquireLock(_path)!);
                Assert.True(File.GetUnixFileMode(_path).HasFlag(UnixFileMode.UserWrite | UnixFileMode.GroupWrite | UnixFileMode.OtherWrite));
            }
            finally { File.Delete(notepad); }
        }

        private bool IsOpenIn(System.Diagnostics.Process process) =>
            Directory.GetFiles($"/proc/{process.Id}/fd").Any(f => File.ResolveLinkTarget(f, false)?.FullName == _path);
#endif

        private string Notepad => _path.Substring(0, _path.Length - ".lock".Length);

        [Fact]
        public void TheLockOfANotepadThatIsGoneGoesToo()
        {
            string notepad = Notepad;
            using (NoteStore.TryAcquireLock(_path))
            {
                NoteStore.DropLock(notepad);
                Assert.True(File.Exists(_path));   // somebody is using it
            }
            NoteStore.DropLock(notepad);
            Assert.False(File.Exists(_path));
            NoteStore.DropLock(notepad);
            Assert.False(File.Exists(_path));
        }

        /// <summary>Only Windows gives a share its own root. Checks the network mounts this machine
        /// has, so it proves nothing where there are none.</summary>
        [Fact]
        public void AFolderOnANetworkMountIsANetworkPath()
        {
            foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Network))
                Assert.True(NoteStore.IsNetworkPath(drive.RootDirectory.FullName), drive.Name);
            Assert.False(NoteStore.IsNetworkPath(Path.GetTempPath()));
        }
    }
}
