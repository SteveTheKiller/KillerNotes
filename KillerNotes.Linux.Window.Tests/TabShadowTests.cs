using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>One shadow runs around the note's page and its open tab. Each picture is compared with one without it.</summary>
    public sealed class TabShadowTests
    {
        [Theory]
        [InlineData(Theme.Light, 1700)]   // tabs in the title bar
        [InlineData(Theme.Light, 760)]    // tabs in a row of their own
        [InlineData(Theme.Dark, 1700)]
        public Task TheOpenTabAndItsPageCastOneEvenShadow(Theme theme, int wide) => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            var faults = new List<string>();
            try
            {
                while (Strip(real).Set!.Tabs.Count < 3) real.WriteNote("a note in a tab");
                ThemeManager.Apply(theme);
                real.Window.Width = wide;
                await Rest(real);
                for (int which = 0; which < Faces(real).Count; which++)   // in a narrow window not all fit
                {
                    var face = Faces(real)[which];
                    real.Click(face, new Point(20, 12));
                    await Rest(real);
                    real.Shoot($"shadow-{theme}-{wide}-{which}");
                    using var with = real.Picture();
                    real.Window.Resources["PaneShadowOpacity"] = 0.0;
                    await Rest(real);
                    using var without = real.Picture();
                    real.Window.Resources.Remove("PaneShadowOpacity");
                    await Rest(real);
                    // What the shadow left of the light that was there, so a dark bar and a gray one compare.
                    double Dark(double x, double y) => 1 - Bright(with, x, y) / Math.Max(1, Bright(without, x, y));

                    Rect tab = In(real, face), page = In(real, real.Named<Control>("NotePaneFace"));
                    double middle = tab.Center.Y, left = Dark(tab.Left - 3, middle), right = Dark(tab.Right + 2, middle), over = Dark(tab.Left + 5, middle);   // beside its title
                    bool atTheEdge = tab.Left - page.Left <= 12;
                    if (!atTheEdge && left < 0.05) faults.Add($"tab {which}: {left:0.00} left of it");
                    if (right < 0.05) faults.Add($"tab {which}: {right:0.00} right of it");
                    // The raised piece leans, so on one side it comes nearer to the point that is looked at.
                    if (!atTheEdge && Math.Abs(left - right) > 0.11) faults.Add($"tab {which}: {left:0.00} left of it and {right:0.00} right of it");
                    if (Math.Abs(over) > 0.02) faults.Add($"tab {which}: {over:0.00} on it");
                    var side = new List<double>();
                    for (double y = page.Top + 16; y < page.Bottom - 16; y += 4) side.Add(Dark(page.Right + 1, y));
                    if (side.Min() < 0.05 || side.Max() - side.Min() > 0.08) faults.Add($"tab {which}: beside the page from {side.Min():0.00} to {side.Max():0.00}");
                }
                Assert.True(faults.Count == 0, string.Join("\n", faults));
            }
            finally
            {
                real.Window.Resources.Remove("PaneShadowOpacity");
                real.Window.Width = 1200;
                ThemeManager.Apply(before);
                await Rest(real);
            }
        });

        /// <summary>The name keeps clear of the start of its stroke, and a tab made wide enough for its name counts that room.</summary>
        [Theory]
        [InlineData(Theme.Dark, 11)]
        [InlineData(Theme.SE98, 6)]
        public Task ANameStandsClearOfItsStrokesStartAndIsWhole(Theme theme, double gap) => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            bool whole = Strip(real).WholeNames;
            try
            {
                while (Strip(real).Set!.Tabs.Count < 3) real.WriteNote("a note in a tab");
                ThemeManager.Apply(theme);
                real.Window.Width = 1700;
                await Rest(real);
                Strip(real).WholeNames = false;
                double without = Strip(real).NameRoom();
                Strip(real).WholeNames = true;
                await Rest(real);
                real.Shoot($"tab-name-{theme}");
                Assert.Equal(0, without);
                foreach (var face in Faces(real))
                {
                    var clip = face.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "tabLblClip");
                    var name = face.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "tabLbl");
                    var row = face.GetVisualDescendants().OfType<DockPanel>().Single(d => d.Name == "tabContents");
                    Assert.Equal(gap, clip.TranslatePoint(new Point(), row)!.Value.X, 1.0);
                    if (Strip(real).NameRoom() < Strip(real).TabMax || name.DesiredSize.Width < 110)   // a longer one than a tab may be fades out
                        Assert.True(clip.Bounds.Width >= name.DesiredSize.Width - 0.5,$"{name.Text}: {name.DesiredSize.Width} in {clip.Bounds.Width}");
                }
            }
            finally
            {
                Strip(real).WholeNames = whole;
                real.Window.Width = 1200;
                ThemeManager.Apply(before);
                await Rest(real);
            }
        });

        private static NoteTabStrip Strip(RealWindow real) => real.Find<NoteTabStrip>().Single();

        private static List<NoteTabFace> Faces(RealWindow real) => [.. real.Find<NoteTabFace>().Where(f => f.IsEffectivelyVisible).OrderBy(f => In(real, f).X)];

        private static Rect In(RealWindow real, Control part) => new(part.TranslatePoint(new Point(), real.Window)!.Value, part.Bounds.Size);

        // The themes and the tabs cross over.
        private static async Task Rest(RealWindow real) { for (int i = 0; i < 12; i++) { real.Settle(); await Task.Delay(50); } }

        // The mean of 13 points on top of each other, so the film grain counts for little.
        private static double Bright(WriteableBitmap picture, double x, double y)
        {
            using var pixels = picture.Lock();
            double sum = 0;
            for (int down = -6; down < 7; down++)
                sum += System.Runtime.InteropServices.Marshal.ReadByte(pixels.Address, ((int)y + down) * pixels.RowBytes + (int)x * 4 + 1);
            return sum / 13;
        }
    }
}
