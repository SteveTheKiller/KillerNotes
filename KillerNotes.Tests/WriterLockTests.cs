using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// The network writer reservation (NoteStore.TryAcquireLock). A lock file that cannot be
    /// created for any reason means "no reservation", so the database opens read-only instead of
    /// the open failing outright.
    /// </summary>
    public sealed class WriterLockTests
    {
        [Theory]
        [InlineData("C:\\killernotes-lock-test\\bad|name.lock")]
        [InlineData("C:\\killernotes-lock-test:stream:extra.lock")]
        public void A_lock_path_the_file_system_rejects_gives_no_reservation(string path)
        {
            Assert.Null(NoteStore.TryAcquireLock(path));
        }

        [Fact]
        public void The_lock_file_goes_away_when_it_is_let_go_and_nobody_can_take_it_before()
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "kn-lock-" + System.Guid.NewGuid().ToString("N") + ".lock");
            var first = NoteStore.TryAcquireLock(path)!;
            Assert.Null(NoteStore.TryAcquireLock(path));
            NoteStore.ReleaseLock(first);
            Assert.False(System.IO.File.Exists(path));
            var next = NoteStore.TryAcquireLock(path)!;
            NoteStore.ReleaseLock(next);
        }
    }
}
