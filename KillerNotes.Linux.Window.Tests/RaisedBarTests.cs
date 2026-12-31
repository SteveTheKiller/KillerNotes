using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The format bar and the find bar are raised pieces, as the panes and buttons are: light at the left, dark at the right and
    /// the bottom. The format bar hangs from the note's own light line and has none of its own at the top. 98SE keeps its frames.</summary>
    public sealed class RaisedBarTests
    {
        private static void Call(RealWindow real, string name, params object?[] with) =>
            real.Window.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
                .Single(m => m.Name == name && m.GetParameters().Length == with.Length).Invoke(real.Window, with);

        private static async Task Rest(RealWindow real)
        {
            for (int i = 0; i < 15; i++) { real.Settle(); await Task.Delay(40); }
        }

        /// <summary>How light each pixel of a line is, 0 to 255, from inside the bar's own bounds.</summary>
        private static unsafe double[] Along(RealWindow real, Control bar, Func<double, double, IEnumerable<Point>> line)
        {
            var at = bar.TranslatePoint(default, real.Window)!.Value;
            using var picture = real.Window.CaptureRenderedFrame()!;
            using var pixels = picture.Lock();
            var found = new List<double>();
            foreach (Point p in line(bar.Bounds.Width, bar.Bounds.Height))
            {
                byte* c = (byte*)pixels.Address + (int)Math.Round(at.Y + p.Y) * pixels.RowBytes + (int)Math.Round(at.X + p.X) * 4;
                found.Add((c[0] + c[1] + c[2]) / 3.0);
            }
            return found.ToArray();
        }

        private static double[] Left(RealWindow real, Control bar) => Along(real, bar, (_, h) => Enumerable.Range(0, (int)h - 1).Select(y => new Point(0, y)));
        private static double[] Right(RealWindow real, Control bar) => Along(real, bar, (w, h) => Enumerable.Range(0, (int)h).Select(y => new Point(w - 1, y)));
        private static double[] Foot(RealWindow real, Control bar) => Along(real, bar, (w, h) => Enumerable.Range(1, (int)w - 1).Select(x => new Point(x, h - 1)));
        private static double[] Head(RealWindow real, Control bar) => Along(real, bar, (w, _) => Enumerable.Range(0, (int)w - 1).Select(x => new Point(x, 0)));

        // The bar's own face, without its buttons: the column beside its left edge.
        private static double Face(RealWindow real, Control bar) => Along(real, bar, (_, h) => Enumerable.Range(2, (int)h - 4).Select(y => new Point(2, y))).Average();

        private static async Task In(RealWindow real, Theme theme, Action test)
        {
            var before = ThemeManager.Current;
            string? docked = App.GetSetting("FormatBarDocked");
            try
            {
                App.SetSetting("FormatBarDocked", "0");
                ThemeManager.Apply(theme);
                Call(real, "ApplyFormatBarPlacement", true);
                Call(real, "OpenFindBar");
                real.Window.MouseMove(new Point(real.Window.Bounds.Width / 2, real.Window.Bounds.Height - 60));   // a tip of the title bar's would lie over the bar
                await Rest(real);
                test();
            }
            finally
            {
                Call(real, "CloseFindBar");
                App.SetSetting("FormatBarDocked", docked ?? "0");
                ThemeManager.Apply(before);
                Call(real, "ApplyFormatBarPlacement", true);
                await Rest(real);
            }
        }

        [Theory]
        [InlineData(Theme.Dark)]
        [InlineData(Theme.Light)]
        [InlineData(Theme.TrashPolka)]
        public Task TheBarsAreLightAtTheLeftAndDarkAtTheRightAndTheFoot(Theme theme) => RealWindow.Run(real => In(real, theme, () =>
        {
            foreach (string name in new[] { "FormatBar", "FindBar" })
            {
                var bar = real.Named<Border>(name);
                double face = Face(real, bar);
                // As strong as a button's, 38 percent of white on a dark one. A pane's is only 25.
                double left = Left(real, bar).Average();
                Assert.True(left > face + (255 - face) * .32, $"{name}: {left} beside {face} at the left");
                // The find bar's first pixel there is the end of its own light top. The format bar has no top line.
                Assert.All(Right(real, bar).Skip(name == "FindBar" ? 1 : 0), lit => Assert.True(lit < face - 3, $"{name}: {lit} beside {face} at the right"));
                Assert.All(Foot(real, bar), lit => Assert.True(lit < face - 3, $"{name}: {lit} beside {face} at the foot"));
            }
            var find = real.Named<Border>("FindBar");
            Assert.All(Head(real, find), lit => Assert.True(lit > Face(real, find) + 8, $"{lit} at the top"));
        }));

        [Fact]
        public Task NinetyEightKeepsItsLines() => RealWindow.Run(real => In(real, Theme.SE98, () =>
        {
            foreach (var (name, key) in new[] { ("FormatBar", "BarEdgeBrush"), ("FindBar", "PaneBorderBrush") })
                Assert.Same(real.Window.FindResource(key), real.Named<Border>(name).BorderBrush);
        }));
    }
}
