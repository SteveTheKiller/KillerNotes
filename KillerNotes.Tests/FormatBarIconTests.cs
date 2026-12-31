using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerNotes.Models;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    // The format bar's icons read as one row in every theme. In 98SE, which has no Killer icons, each letter icon (B, I, U, S, A, H) draws an 11 px cap
    // from row 6 of its 24 px button, and each shape icon ({ }, checkbox, table, image) an 11 to 13 px box on the
    // same center line, with no glyph's edge rows cut off. Measured from the rendered ink, because the icons come from two fonts and a drawing.
    [Collection("Application resources")]
    public sealed class FormatBarIconTests
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static void Call(MainWindow w, string name, params object[] args) => typeof(MainWindow).GetMethod(name, Any)!.Invoke(w, args);
        private static void Pump(Window w) => w.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

        private static readonly string[] Letters = { "FmtBoldBtn", "FmtItalicBtn", "FmtStrikeBtn", "FmtHeadingBtn" };
        private static readonly string[] Shapes = { "FmtMonoBtn", "FmtCheckBtn", "TableBtn", "FmtImageBtn" };

        [Fact]
        public void EveryFormatBarIconSharesOneHeightAndCenterLineInEveryTheme() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            Theme previous = ThemeManager.Current;
            var faults = new List<string>();
            try
            {
                window.Width = 1400; window.Height = 640;
                MarkdownAuthoringTests.Ready(window);
                long a = NoteStore.Create("Icons");
                Call(window, "RefreshList", false);
                host.OpenNote(a);
                Pump(window);
                var root = (FrameworkElement)window.Content;
                // Display mode hints the glyphs onto whole rows and shears the bold B's and the brackets' edges off.
                Assert.Equal(TextFormattingMode.Ideal, TextOptions.GetTextFormattingMode((DependencyObject)window.FindName("FmtButtons")));
                foreach (Theme theme in Enum.GetValues(typeof(Theme)))
                {
                    ThemeManager.Apply(theme);
                    // The bar slides into place on a short animation; let it land.
                    var until = DateTime.UtcNow.AddMilliseconds(400);
                    while (DateTime.UtcNow < until) { Pump(window); window.UpdateLayout(); }
                    // The ink box of a button's icon, rows counted from the button's top: the button is drawn with
                    // its icon and without it, and the icon is what changed, so no theme's face, grain or artwork counts.
                    int stride = (int)root.ActualWidth * 4;
                    byte[] Shot()
                    {
                        var bmp = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                        bmp.Render(root);
                        var px = new byte[stride * bmp.PixelHeight];
                        bmp.CopyPixels(px, stride, 0);
                        return px;
                    }
                    var contents = Letters.Concat(Shapes).Select(n => (UIElement)((Button)window.FindName(n)).Template.FindName("content", (Button)window.FindName(n))).ToList();
                    byte[] with = Shot();
                    contents.ForEach(c => c.Opacity = 0);
                    byte[] without;
                    try { without = Shot(); } finally { contents.ForEach(c => c.Opacity = 1); }

                    (int Top, int Height)? Ink(string name)
                    {
                        var b = (Button)window.FindName(name);
                        Rect r = b.TransformToAncestor(root).TransformBounds(new Rect(b.RenderSize));
                        int x0 = (int)Math.Round(r.Left), y0 = (int)Math.Round(r.Top), x1 = (int)Math.Round(r.Right) - 1, y1 = (int)Math.Round(r.Bottom) - 1;
                        var rows = Enumerable.Range(y0, y1 - y0 + 1).Where(y => Enumerable.Range(x0, x1 - x0 + 1).Any(x =>
                        {
                            int i = y * stride + x * 4;
                            return Math.Abs(with[i] - without[i]) + Math.Abs(with[i + 1] - without[i + 1]) + Math.Abs(with[i + 2] - without[i + 2]) > 90;
                        })).ToList();
                        return rows.Count == 0 ? null : (rows.Min() - y0, rows.Max() - rows.Min() + 1);
                    }

                    // Settled at a whole pixel, so the rows are the bar's own and not a sliding bar's blend.
                    var bar = (FrameworkElement)window.FindName("FmtButtons");
                    double barTop = bar.TransformToAncestor(root).Transform(new Point(0, 0)).Y;
                    if (Math.Abs(barTop - Math.Round(barTop)) > 0.01) { faults.Add($"{theme}: the bar sits at a fractional row {barTop:0.###}"); continue; }

                    // The Killer icons, 20 px boxes that all leave a little of it empty, stand on the button's middle.
                    if (theme != Theme.SE98)
                    {
                        foreach (string name in Letters.Concat(Shapes))
                        {
                            var ink = Ink(name);
                            double middle = ((Button)window.FindName(name)).ActualHeight / 2;
                            if (ink is not { } box || box.Height is < 10 or > 20 || Math.Abs(box.Top + box.Height / 2.0 - middle) > 1.5)
                                faults.Add($"{theme} {name}: icon {ink?.Height} px from row {ink?.Top}, want 10 to 20 px centered on {middle}");
                        }
                        continue;
                    }

                    // An 11 px cap from row 6. The bar draws Ideal text, so the MDL2 letters keep a soft row above and
                    // below the cap (rows 5 and 17); Display mode had sheared those off.
                    foreach (string name in Letters)
                    {
                        var ink = Ink(name);
                        bool whole = ink is { Top: 6, Height: 11 } or { Top: 5, Height: 12 or 13 };
                        if (!whole) faults.Add($"{theme} {name}: cap {ink?.Height} px from row {ink?.Top}, want 11 px from row 6, or with its soft rows from row 5");
                    }
                    foreach (string name in Shapes)
                    {
                        var ink = Ink(name);
                        if (ink is not { } box || box.Height is < 11 or > 13 || Math.Abs(box.Top + (box.Height - 1) / 2.0 - 11.25) > 0.75)
                            faults.Add($"{theme} {name}: box {ink?.Height} px from row {ink?.Top}, want 11 to 13 px centered on row 11");
                    }
                }
            }
            finally { ThemeManager.Apply(previous); }
            Assert.True(faults.Count == 0, string.Join("\n", faults));
        });
    }
}
