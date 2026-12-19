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

    /// <summary>The idle lock counts from the last key, click, wheel turn or pointer move, in a window that exists only in memory.</summary>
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
    }
}
