using KillerFamily.Sync;
using KillerNotes.Engine.Tests;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    // The phone wakes the app now and then for sync, while nobody looks at it. The notepad's file belongs to one at a time.
    public sealed partial class SyncPageTests
    {
        private static async Task Check(Phone phone)
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(BySelf));
            await Checks.Run(phone.Host, stop.Token);
            Assert.False(stop.IsCancellationRequested);
        }

        /// <summary>What somebody finds in the notepad while the app is closed.</summary>
        private static List<string> InTheFile(Action? change = null)
        {
            Assert.False(NoteStore.IsOpen);
            NoteStore.Open();
            try { change?.Invoke(); return [.. Everything()]; }
            finally { NoteStore.Close(); }
        }

        [Fact]
        public Task AClosedAppFetchesAndSends()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                await Synced(phone, second);
                phone.Gone();
                InTheFile(() => Add("From the phone", "three"));
                second.Add("From the PC", "two");
                await second.Host.Look(CancellationToken.None);
                Assert.DoesNotContain("From the phone: three", second.Notes);
                await Check(phone);
                Assert.Equal(["From the PC: two", "From the phone: three", "Rack: one"], InTheFile());
                await phone.Until(() => second.Notes.Contains("From the phone: three"), BySelf);

                // And the app opens with everything in it.
                phone.Back();
                await phone.Until(() => NoteStore.IsOpen);
                Assert.Equal(["From the PC: two", "From the phone: three", "Rack: one"], Everything());
            });
        }

        /// <summary>A phone that sleeps doesn't hear anything by itself.</summary>
        [Fact]
        public Task AnAppBehindOthersLooksToo()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                await Synced(phone, second);
                phone.App.Sync.Loop!.Pause = (_, stop) => Task.Delay(Timeout.Infinite, stop);
                phone.App.Left();
                await Check(phone);
                second.Add("From the PC", "two");
                await second.Host.Look(CancellationToken.None);
                await Check(phone);
                Assert.Contains("From the PC: two", Everything());
                Assert.True(NoteStore.IsOpen);
            });
        }

        /// <summary>Somebody opens the app in the middle of a check, which may hang because the way to the others does.</summary>
        [Fact]
        public Task AWindowDoesntWaitForACheck()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                bool hangs = false;
                using var isIn = new SemaphoreSlim(0);
                second.Around = Refusing.Around(() =>
                {
                    if (hangs) isIn.Release();
                    return hangs ? SyncProblem.Unreachable : null;
                });
                await Synced(phone, second);
                phone.Gone();
                hangs = true;
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                var check = Checks.Run(phone.Host, stop.Token);
                await isIn.WaitAsync(stop.Token);
                phone.Back();
                await phone.Until(() => NoteStore.IsOpen && phone.App.Sync.Loop != null, BySelf);
                Assert.True(check.IsCompleted);
                Assert.Equal(["Rack: one"], Everything());
                hangs = false;
                phone.Host.Problems.Clear();
            });
        }

        /// <summary>A window asks the notepad for its notes while it's made. A check may be in the middle of writing into it just then, and
        /// Android may not want the window anymore by the time the check has ended.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public Task AWindowIsMadeAfterTheCheckHasEnded(bool isOver)
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                bool hangs = false;
                using var isIn = new SemaphoreSlim(0);
                second.Around = Refusing.Around(() =>
                {
                    if (hangs) isIn.Release();
                    return hangs ? SyncProblem.Unreachable : null;
                });
                await Synced(phone, second);
                phone.Gone();
                hangs = true;
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                var check = Checks.Run(phone.Host, stop.Token);
                await isIn.WaitAsync(stop.Token);
                Assert.True(NoteStore.IsOpen);

                bool gone = false, wasOpen = true;
                var making = AppView.Make(() => { wasOpen = NoteStore.IsOpen; phone.Back(); return phone.App; }, () => gone);
                gone = isOver;
                var app = await making;
                Assert.True(check.IsCompleted);
                hangs = false;
                if (isOver)
                {
                    Assert.Null(app);
                    second.Add("From the PC", "two");
                    await second.Host.Look(CancellationToken.None);
                    await Check(phone);   // nobody holds the notepad anymore
                    Assert.Contains("From the PC: two", InTheFile());
                }
                else
                {
                    Assert.False(wasOpen);
                    await phone.Until(() => NoteStore.IsOpen && phone.App.Sync.Loop != null, BySelf);
                }
                phone.Host.Problems.Clear();
            });
        }

        [Fact]
        public Task APhoneThatIsTakenOutWhileItIsClosedDeletesItsCopyToo()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                await Synced(phone, second);
                phone.Gone();
                await Remove(second);
                await second.Host.Look(CancellationToken.None);
                await Check(phone);
                NothingIsLeft();
                Assert.False(phone.Host.IsChecked);
                phone.Back();
                await IsTold(phone);
                phone.Tap("OK");
                Assert.IsType<WelcomePage>(phone.App.Front);
            });
        }

        /// <summary>Only a notepad that syncs and that opens without somebody's password.</summary>
        [Fact]
        public Task ThePhoneChecksOnlyWhatItCan()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                Assert.False(phone.Host.IsChecked);
                await Synced(phone, second);
                Assert.True(phone.Host.IsChecked);
                NoteStore.SetPassword("kitchen sink");
                phone.App.StartSync();
                await phone.Until(() => !phone.Host.IsChecked, BySelf);
                phone.App.Lock();
                await phone.Until(() => phone.App.Front is UnlockPage);
                phone.Gone();
                await Check(phone);   // it can't, and doesn't try
                Assert.False(NoteStore.IsOpen);

                phone.Back();
                await phone.Until(() => phone.App.Front is UnlockPage);
                Assert.Null(await phone.App.Unlock("kitchen sink"));
                NoteStore.SetPassword(null);
                phone.App.StartSync();
                await phone.Until(() => phone.Host.IsChecked, BySelf);
                await phone.App.Sync.Loop!.TurnOff(CancellationToken.None);
                phone.App.StartSync();
                await phone.Until(() => !phone.Host.IsChecked, BySelf);
            });
        }
    }
}
