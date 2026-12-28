using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Xunit;

namespace KillerNotes.Tests
{
    // Windows takes the key-down of Ctrl+Shift+0 for its input language switch, so only the key-up arrives.
    [Collection("Application resources")]
    public sealed class SizeResetKeyTests
    {
        [DllImport("user32.dll")] private static extern bool GetKeyboardState(byte[] state);
        [DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] state);

        [Fact]
        public void CtrlShiftZeroResetsTheAppSizeFromItsKeyUp() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            FieldInfo scale = window.GetType().GetField("_appScale", BindingFlags.Instance | BindingFlags.NonPublic)!;
            double Size() => (double)scale.GetValue(window)!;

            window.ApplyAppScale(1.2);
            Raise(window, Keyboard.PreviewKeyUpEvent, shift: false);
            Assert.Equal(1.2, Size());
            Raise(window, Keyboard.PreviewKeyUpEvent, shift: true);
            Assert.Equal(1, Size());

            // Where Windows does send the key-down, its key-up does nothing more.
            Raise(window, Keyboard.PreviewKeyDownEvent, shift: true);
            window.ApplyAppScale(1.2);
            Raise(window, Keyboard.PreviewKeyUpEvent, shift: true);
            Assert.Equal(1.2, Size());
        });

        // The property says ClearType again either way. What is drawn is in the visual.
        [Fact]
        public void TheTitleBarsLettersAreTheWindowsOwnAgainAtFullSize() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            var host = (System.Windows.Media.Visual)window.FindName("TitleBarHost");
            object Drawn() => typeof(System.Windows.Media.Visual).GetProperty("VisualTextRenderingMode", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(host)!;
            window.ApplyAppScale(1.2);
            Assert.Equal(System.Windows.Media.TextRenderingMode.Grayscale, Drawn());
            window.ApplyAppScale(1);
            Assert.Equal(System.Windows.Media.TextRenderingMode.Auto, Drawn());
        });

        // Ctrl or Shift can come up a moment before 0 does.
        [Theory]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(false, false)]
        public void CtrlShiftZeroWorksOnceInEitherReleaseOrder(bool ctrlStillHeld, bool shiftStillHeld) => CardColorBehaviorTests.WithShell((window, _) =>
        {
            FieldInfo scale = window.GetType().GetField("_appScale", BindingFlags.Instance | BindingFlags.NonPublic)!;
            double Size() => (double)scale.GetValue(window)!;

            window.ApplyAppScale(1.2);
            Raise(window, Keyboard.PreviewKeyDownEvent, shift: true, key: Key.LeftShift);
            Raise(window, Keyboard.PreviewKeyUpEvent, shiftStillHeld, ctrlStillHeld);
            Assert.Equal(1, Size());

            // The next key-up of a 0 is another key press.
            window.ApplyAppScale(1.2);
            Raise(window, Keyboard.PreviewKeyUpEvent, shiftStillHeld, ctrlStillHeld);
            Assert.Equal(1.2, Size());

            // Keys held while another window comes up are let go there.
            Raise(window, Keyboard.PreviewKeyDownEvent, shift: true, key: Key.LeftShift);
            typeof(Window).GetMethod("OnDeactivated", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, new object[] { System.EventArgs.Empty });
            Raise(window, Keyboard.PreviewKeyUpEvent, shiftStillHeld, ctrlStillHeld);
            Assert.Equal(1.2, Size());
        });

        private static void Raise(Window window, RoutedEvent routed, bool shift, bool ctrl = true, Key key = Key.D0)
        {
            var original = new byte[256];
            GetKeyboardState(original);
            var held = new byte[256];
            if (ctrl) held[0x11] = held[0xA2] = 0x80;   // Ctrl and left Ctrl: WPF reads the sided key
            if (shift) held[0x10] = held[0xA0] = 0x80;
            try
            {
                SetKeyboardState(held);
                var source = HwndSource.FromHwnd(new WindowInteropHelper(window).EnsureHandle());
                window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = routed });
            }
            finally { SetKeyboardState(original); }
        }
    }
}
