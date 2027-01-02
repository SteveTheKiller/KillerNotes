using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using KillerNotes.Controls;
using KillerNotes.Services;
using Xunit;
using PasswordBox = KillerFamily.Compat.PasswordBox;
using Wpf = KillerFamily.Compat.Wpf;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Selected words in a text or password box can be read in every theme and accent, as on Windows, where a theme
    /// says how strongly its selection is drawn.</summary>
    public sealed class SelectedWordsTests
    {
        [Fact]
        public Task SelectedWordsCanBeReadInEveryThemeAndAccent() => RealWindow.Run(real =>
        {
            var before = ThemeManager.Current;
            var seen = new List<string>(); var wrong = new List<string>();
            var window = new Avalonia.Controls.Window { Width = 320, Height = 60, ShowInTaskbar = false };
            window.Show();
            try
            {
                foreach (Theme theme in Enum.GetValues<Theme>())
                    foreach (Accent accent in ThemeManager.SupportsAccents(theme) ? Enum.GetValues<Accent>() : [Accent.Green])
                    {
                        ThemeManager.LoadDict(theme, accent);
                        var field = new KillerFamily.Compat.TextBox { Text = "homeassistant", Theme = (ControlTheme)Application.Current!.FindResource("EditFieldTextBox")! };
                        foreach (var (kind, box) in new (string, TextBox)[] { ("text", new KillerFamily.Compat.TextBox { Text = "homeassistant" }), ("field", field), ("password", new PasswordBox { Password = "homeassistant" }) })
                        {
                            string look = $"{theme} {accent} {kind}";
                            var (letter, fill) = Drawn(real, window, box);
                            double contrast = Contrast(letter, fill);
                            string line = string.Create(CultureInfo.InvariantCulture, $"{look}: {letter} on {fill} is {contrast:0.0} to 1");
                            seen.Add(line);
                            if (contrast < 4) wrong.Add(line);   // Decay's paler field gives 4.2, as on Windows
                        }
                    }
            }
            finally
            {
                window.Close();
                ThemeManager.Apply(before);
                real.Settle();
            }
            Assert.True(wrong.Count == 0, $"{wrong.Count} of {seen.Count} can't be read:\n" + string.Join("\n", wrong));
        });

        /// <summary>The color picker's numbers and a notepad's name being typed over ask for a selection of their own.</summary>
        [Fact]
        public Task BoxesWithTheirOwnSelectionGetIt() => RealWindow.Run(async real =>
        {
            var theme = ThemeManager.Current;
            ThemeManager.LoadDict(Theme.SE98, Accent.Yellow);   // where a selection isn't the accent's fill
            var picker = new ColorPickerDialog(null, Avalonia.Media.Colors.Red);
            picker.Show();
            try
            {
                real.Settle();
                var boxes = picker.GetVisualDescendants().OfType<TextBox>().ToList();
                Assert.NotEmpty(boxes);
                Assert.All(boxes, box => Assert.Same(Application.Current!.FindResource("TextSelectionBrush"), box.SelectionBrush));
            }
            finally { picker.Close(); ThemeManager.Apply(theme); real.Settle(); }

            var before = Directory.GetFiles(NoteStore.DbDir, "*.db");
            string? demo = NoteStore.DemoDbFile;
            NoteStore.DemoDbFile = null;   // with it, the list shows the demo's own notepad and no other
            var dialog = new DatabasesDialog();
            try
            {
                dialog.Show();
                for (int i = 0; i < 6; i++) { real.Settle(); await Task.Delay(30); }
                real.Click(dialog.FindControl<Button>("NewBtn")!);
                var box = Assert.IsType<TextBox>(exactMatch: false, @object: dialog.FocusManager?.GetFocusedElement());
                RealWindow.Shoot("rename-notepad", dialog);
                Assert.Equal(1, Wpf.GetSelectionOpacity(box));   // the row's own selection, at full strength
            }
            finally
            {
                dialog.Close();
                NoteStore.DemoDbFile = demo;
                real.Window.Activate();
                real.Settle();
                foreach (string made in Directory.GetFiles(NoteStore.DbDir, "*.db").Except(before)) File.Delete(made);
            }
        });

        /// <summary>A note stands on a pane. Linux draws its selection behind the words. Windows draws it over them, there and in the
        /// preview and an older version, in two brushes that the theme works out on both systems. A theme with a solid selection has the
        /// words drawn on top of it everywhere. In each of them the words can be read and the selection can be seen.</summary>
        [Fact]
        public Task SelectedWordsInANoteCanBeReadInEveryThemeAndAccent() => RealWindow.Run(real =>
        {
            var before = ThemeManager.Current;
            var wrong = new List<string>();
            try
            {
                real.WriteNote("Selected words in a row");
                foreach (Theme theme in Enum.GetValues<Theme>().Where(t => t != Theme.SE98))   // it has a solid block, SelectionColorTests
                    foreach (Accent accent in ThemeManager.SupportsAccents(theme) ? Enum.GetValues<Accent>() : [Accent.Green])
                    {
                        ThemeManager.Apply(theme);
                        if (ThemeManager.SupportsAccents(theme)) ThemeManager.ApplyAccent(theme, accent);
                        real.Settle();
                        Color words = ((ISolidColorBrush)real.Surface.Foreground!).Color, paper = Pane("PaneBrush");
                        Assert.False(theme is Theme.Mourning or Theme.Decay && real.Surface.SolidSelection == null, theme + " has a solid selection");
                        if (real.Surface.SolidSelection is var (band, ink))
                        {
                            Check("a note", ((ISolidColorBrush)ink).Color, paper, ((ISolidColorBrush)band).Color, 1, false);
                            Assert.True(Application.Current!.FindResource("ReadingSelectionOverlay") is true);
                            Check("the preview", Window("TextSelectionTextBrush"), Window("SidePaneBrush"), Window("TextSelectionBrush"), 1, false);
                            continue;
                        }
                        Check("a note on Linux", words, paper, ((ISolidColorBrush)real.Surface.Look.Selection).Color, 1, false);
                        Check("a note on Windows", words, paper, Pane("EditorSelectionBrush"), 0.35, true);
                        Check("an older version on Windows", words, paper, Pane("ReadingSelectionBrush"), 0.4, true);
                        Check("the preview on Windows", Window("TextBrush"), Window("SidePaneBrush"), Window("ReadingSelectionBrush"), 0.4, true);

                        void Check(string where, Color letter, Color ground, Color fill, double opacity, bool over)
                        {
                            double part = fill.A / 255.0 * opacity;
                            Color Under(Color c) => Color.FromRgb((byte)(fill.R * part + c.R * (1 - part)), (byte)(fill.G * part + c.G * (1 - part)), (byte)(fill.B * part + c.B * (1 - part)));
                            double contrast = Contrast(over ? Under(letter) : letter, Under(ground));
                            if (contrast < 4.5) wrong.Add(string.Create(CultureInfo.InvariantCulture, $"{theme} {accent}, {where}: {contrast:0.00} to 1 at {part:0.00}"));
                            double apart = Apart(Under(ground), ground);
                            if (apart < 14) wrong.Add(string.Create(CultureInfo.InvariantCulture, $"{theme} {accent}, {where}: the selection is {apart:0.0} from what it is on"));
                        }
                    }
            }
            finally { ThemeManager.Apply(before); real.Settle(); }
            Assert.True(wrong.Count == 0, $"{wrong.Count} can't be read:\n" + string.Join("\n", wrong));

            static Color Pane(string key) => ((ISolidColorBrush)KillerFamily.Theming.PaneColors.Find(key)!).Color;
            static Color Window(string key) => ((ISolidColorBrush)Application.Current!.FindResource(key)!).Color;
        });

        /// <summary>The selection is what the middle rows show most, and a letter is what stands out from it most.</summary>
        private static (Color Letter, Color Fill) Drawn(RealWindow real, Avalonia.Controls.Window window, TextBox box)
        {
            box.Margin = new Thickness(8);
            box.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
            window.Content = new Grid { Background = (IBrush)Application.Current!.FindResource("BackgroundBrush")!, Children = { box } };
            real.Settle();
            box.Focus();
            box.SelectAll();
            real.Settle();
            using var picture = window.CaptureRenderedFrame()!;
            using var pixels = picture.Lock();
            var seen = new Dictionary<Color, int>();
            int middle = (int)(box.Bounds.Y + box.Bounds.Height / 2);
            for (int y = middle - 4; y < middle + 4; y++)
                for (int x = 18; x < 60; x++)
                {
                    int at = Marshal.ReadInt32(pixels.Address, y * pixels.RowBytes + x * 4);
                    byte low = (byte)at, green = (byte)(at >> 8), high = (byte)(at >> 16);
                    var color = pixels.Format == Avalonia.Platform.PixelFormat.Rgba8888 ? Color.FromRgb(low, green, high) : Color.FromRgb(high, green, low);
                    seen[color] = seen.GetValueOrDefault(color) + 1;
                }
            Color fill = seen.MaxBy(c => c.Value).Key;
            return (seen.Keys.MaxBy(c => Contrast(c, fill)), fill);
        }

        private static double Contrast(Color one, Color other) => DatabaseRowPalette.Contrast(one, other);

        /// <summary>How far apart two colors look (CIELAB, straight line).</summary>
        private static double Apart(Color one, Color other)
        {
            var (l1, a1, b1) = Lab(one);
            var (l2, a2, b2) = Lab(other);
            return Math.Sqrt((l1 - l2) * (l1 - l2) + (a1 - a2) * (a1 - a2) + (b1 - b2) * (b1 - b2));

            static (double, double, double) Lab(Color color)
            {
                double r = Linear(color.R), g = Linear(color.G), b = Linear(color.B);
                double x = F((0.4124 * r + 0.3576 * g + 0.1805 * b) / 0.95047), y = F(0.2126 * r + 0.7152 * g + 0.0722 * b), z = F((0.0193 * r + 0.1192 * g + 0.9505 * b) / 1.08883);
                return (116 * y - 16, 500 * (x - y), 200 * (y - z));
            }
            static double F(double v) => v > 0.008856 ? Math.Pow(v, 1 / 3.0) : 7.787 * v + 16 / 116.0;
            static double Linear(byte v) { double s = v / 255.0; return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        }
    }
}
