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
