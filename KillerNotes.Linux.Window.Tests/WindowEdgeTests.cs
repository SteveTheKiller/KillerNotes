using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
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

        /// <summary>The thin line is all around the window, and gone when the window fills the screen. Nothing inside moves for it.</summary>
        [Theory]
        [InlineData(WindowState.Maximized)]
        [InlineData(WindowState.FullScreen)]
        public Task TheLineAroundTheWindowGoesWhileItFillsTheScreen(WindowState filled) => RealWindow.Run(real =>
        {
            var window = real.Window;
            var frame = window.FindControl<Border>("RootBorder")!;
            Color Line() => ((ISolidColorBrush)frame.BorderBrush!).Color;
            Color wanted = ((ISolidColorBrush)Application.Current!.FindResource("AppBorderBrush")!).Color;
            try
            {
                Assert.Equal((wanted, new Thickness(1)), (Line(), frame.BorderThickness));
                window.WindowState = filled;
                real.Settle();
                Assert.Equal((0, new Thickness(1)), (Line().A, frame.BorderThickness));
            }
            finally
            {
                window.WindowState = WindowState.Normal;
                real.Settle();
            }
            Assert.Equal(wanted, Line());
        });

        /// <summary>The page's shadow ends inside the line, so the line has one color all around.</summary>
        [Fact]
        public Task TheLineAroundTheWindowHasOneColor() => RealWindow.Run(real =>
        {
            Color wanted = ((ISolidColorBrush)Application.Current!.FindResource("AppBorderBrush")!).Color;
            real.Window.MouseMove(new Point(600, 400));
            real.Settle();
            using var frame = real.Window.CaptureRenderedFrame()!;
            using var bits = frame.Lock();
            var others = new HashSet<string>();
            void Look(string side, int x, int y)
            {
                uint pixel = (uint)System.Runtime.InteropServices.Marshal.ReadInt32(bits.Address, y * bits.RowBytes + x * 4);
                var (first, green, third) = ((byte)pixel, (byte)(pixel >> 8), (byte)(pixel >> 16));
                var seen = bits.Format == Avalonia.Platform.PixelFormat.Bgra8888 ? Color.FromRgb(third, green, first) : Color.FromRgb(first, green, third);
                if (seen != wanted) others.Add($"{side} {seen}");
            }
            for (int y = 0; y < bits.Size.Height; y++) { Look("left", 0, y); Look("right", bits.Size.Width - 1, y); }
            for (int x = 0; x < bits.Size.Width; x++) { Look("top", x, 0); Look("bottom", x, bits.Size.Height - 1); }
            Assert.Empty(others);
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
