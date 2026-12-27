using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The main window is sized from its edges, as on Windows. A headless window has no window manager, so the tests
    /// read the pointer's shape over an edge and who gets the press there.</summary>
    public sealed class WindowEdgeTests
    {
        private const string Across = nameof(StandardCursorType.SizeWestEast), Down = nameof(StandardCursorType.SizeNorthSouth),
            Falling = nameof(StandardCursorType.BottomRightCorner), Rising = nameof(StandardCursorType.BottomLeftCorner);

        private static string? Over(RealWindow real, double x, double y)
        {
            real.Window.MouseMove(new Point(x, y));
            real.Settle();
            return real.Window.Cursor?.ToString();
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fa-IR")]
        public Task ThePointerSaysWhichWayAnEdgeSizesTheWindow(string language) => RealWindow.Run(async real =>
        {
            var before = LocaleManager.Current;
            try
            {
                Speak(real, language == "fa-IR" ? Locale.FaIR : Locale.EnUS);
                await Task.Delay(300);
                real.Settle();
                double wide = real.Window.Bounds.Width, high = real.Window.Bounds.Height;
                Assert.Equal(Across, Over(real, 3, high / 2));
                Assert.Null(Over(real, wide / 2, high / 2));
                Assert.Equal(Across, Over(real, wide - 4, high / 2));
                Assert.Equal(Down, Over(real, wide / 2, high - 4));
                Assert.Equal(Rising, Over(real, 3, high - 4));
                Assert.Equal(Falling, Over(real, wide - 4, high - 4));
                Assert.Null(Over(real, wide / 2, high / 2));
            }
            finally { Speak(real, before); }
        });

        [Fact]
        public Task APressOnAnEdgeSizesTheWindowAndNothingElse() => RealWindow.Run(async real =>
        {
            int reached = 0;
            void Count(object? _, PointerPressedEventArgs e) => reached++;
            var content = (Control)real.Window.Content!;
            content.AddHandler(InputElement.PointerPressedEvent, Count, RoutingStrategies.Tunnel);
            try
            {
                await Task.Yield();
                double high = real.Window.Bounds.Height;
                Press(real, 3, high / 2);
                Assert.Equal(0, reached);
                Press(real, 20, high / 2);
                Assert.Equal(1, reached);
            }
            finally { content.RemoveHandler(InputElement.PointerPressedEvent, (EventHandler<PointerPressedEventArgs>)Count); }
        });

        /// <summary>Size in the window's menu takes hold at the next press. When that one is on an edge, it is used up too.</summary>
        [Fact]
        public Task SizeFromTheMenuIsOverAfterAPressOnAnEdge() => RealWindow.Run(async real =>
        {
            const int size = 0xF000;
            await Task.Yield();
            Call(real, "Arm", size);
            Press(real, 3, real.Window.Bounds.Height / 2);
            Assert.Equal(0, typeof(MainWindow).GetField("_armedCommand", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(real.Window));
        });

        private static void Press(RealWindow real, double x, double y)
        {
            var at = new Point(x, y);
            real.Window.MouseMove(at);
            real.Window.MouseDown(at, MouseButton.Left);
            real.Window.MouseUp(at, MouseButton.Left);
            real.Settle();
        }

        private static void Speak(RealWindow real, Locale spoken)
        {
            LocaleManager.Apply(spoken);
            Call(real, "LanguageChanged");
            real.Settle();
        }

        private static void Call(RealWindow real, string method, params object[] with) =>
            (typeof(MainWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new MissingMethodException(method)).Invoke(real.Window, with);
    }
}
