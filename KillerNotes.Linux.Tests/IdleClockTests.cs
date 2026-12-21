using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using KillerNotes.Features.Security;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    public sealed class TestApp : Application
    {
        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<TestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }

    /// <summary>The idle lock counts from the last key, click, wheel turn or pointer move, in a window that exists only in memory.
    /// It counts the whole computer, as on Windows: input in another app keeps the notepad open, and a desktop that can't
    /// say how long it has been idle leaves only the time since input in KillerNotes.</summary>
    [Collection("Headless")]
    public sealed class IdleClockTests
    {
        [Fact]
        public async Task EveryKindOfInputStartsTheClockAgain()
        {
            using var session = HeadlessUnitTestSession.StartNew(typeof(TestApp));
            await session.Dispatch(() =>
            {
                IdleClock.Watch();
                _ = IdleClock.Elapsed;   // the first look at it starts it
                var window = new Window { Width = 200, Height = 100, Content = new Border { Background = Avalonia.Media.Brushes.Black } };
                window.KeyDown += (_, e) => e.Handled = true;   // handled input counts too
                window.Show();
                var at = new Point(50, 50);
                (string Name, Action Do)[] inputs =
                [
                    ("key", () => window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a")),
                    ("move", () => window.MouseMove(at)),
                    ("click", () => window.MouseDown(at, MouseButton.Left)),
                    ("wheel", () => window.MouseWheel(at, new Vector(0, 1))),
                ];
                foreach (var (name, input) in inputs)
                {
                    Thread.Sleep(50);
                    var before = IdleClock.Elapsed;
                    Assert.True(before >= TimeSpan.FromMilliseconds(40), "The clock stood still.");
                    input();
                    Assert.True(IdleClock.Elapsed < before, name + " did not start the clock again.");
                }
                window.Close();
            }, CancellationToken.None);
        }

        [Fact]
        public void WorkInAnotherAppKeepsTheNotepadOpen() =>
            Assert.Equal(TimeSpan.FromSeconds(3), IdleClock.Of(TimeSpan.FromMinutes(20), TimeSpan.FromSeconds(3)));

        [Fact]
        public void WithoutTheDesktopOnlyKillerNotesCounts() =>
            Assert.Equal(TimeSpan.FromMinutes(20), IdleClock.Of(TimeSpan.FromMinutes(20), null));

        [Fact]
        public void InputInKillerNotesSinceTheDesktopWasAskedCounts() =>
            Assert.Equal(TimeSpan.FromSeconds(10), IdleClock.Of(TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(6)));

        [Fact]
        public void AnX11ScreenSaverRecordGivesItsIdleTime()
        {
            // XScreenSaverInfo on 64-bit: window, state, kind, til_or_since, then idle in milliseconds at byte 24.
            var record = new byte[48];
            BitConverter.GetBytes(90_000UL).CopyTo(record, 24);
            Assert.Equal(TimeSpan.FromSeconds(90), IdleClock.FromScreenSaverInfo(record));
        }
    }
}
