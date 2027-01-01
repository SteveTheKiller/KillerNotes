using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Xunit;
using Keys = System.Windows.Input.Keyboard;

namespace KillerNotes.Linux.Tests
{
    /// <summary>The keyboard state the shared code reads as WPF's (which keys are down, whether one is repeating, which
    /// window has the keyboard) is kept once per key, however many elements its route passes.</summary>
    [Collection("Headless")]
    public sealed class KeyTrackingTests
    {
        private static Task Run(Action<Window, TextBox> test)
        {
            var session = HeadlessUnitTestSession.StartNew(typeof(TestApp));
            return session.Dispatch(() =>
            {
                KillerFamily.Compat.TreeExtensions.TrackInput();
                var box = new TextBox();
                var window = new Window { Width = 200, Height = 100, Content = new StackPanel { Children = { box } } };
                window.Show();
                box.Focus();
                try { test(window, box); }
                finally
                {
                    // A key that is down as its window goes reads as held for a second more, in the next test too.
                    foreach (var key in Keys.Down.ToList()) KillerFamily.Compat.HeldKeys.Released(key);
                    window.Close();
                }
            }, CancellationToken.None).ContinueWith(t => { session.Dispose(); t.GetAwaiter().GetResult(); });
        }

        [Fact]
        public Task AKeyIsDownOnceAlongItsWholeRoute() => Run((window, box) =>
        {
            bool repeating = true;
            box.AddHandler(InputElement.KeyDownEvent, (_, _) => repeating = Keys.Repeating, RoutingStrategies.Tunnel);
            window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
            Assert.False(repeating, "a single press read as a repeat");
            Assert.Same(window, Keys.Root);
        });

        [Fact]
        public Task AKeyRaisedWhileAnotherIsOnItsWayDoesNotMakeTheFirstARepeat() => Run((window, box) =>
        {
            // A handler on the way down raises a key of its own, as a command that sends a key does.
            var other = new Border();
            window.AddHandler(InputElement.KeyDownEvent, (_, e) =>
            {
                if (e.Key == Key.A) other.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.B });
            }, RoutingStrategies.Tunnel);
            bool repeating = true;
            box.AddHandler(InputElement.KeyDownEvent, (_, e) => { if (e.Key == Key.A) repeating = Keys.Repeating; }, RoutingStrategies.Tunnel);
            window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
            Assert.False(repeating, "the first key read as a repeat after the second went by");
        });

        [Fact]
        public Task ALetGoKeyIsNoLongerDown() => Run((window, _) =>
        {
            window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
            Assert.Contains(Key.A, Keys.Down);
            window.KeyRelease(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
            Assert.DoesNotContain(Key.A, Keys.Down);
        });
    }
}
