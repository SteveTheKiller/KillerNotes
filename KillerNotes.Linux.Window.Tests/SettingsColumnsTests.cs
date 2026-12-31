using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using KillerNotes.Controls;
using KillerNotes.Controls.Dictation;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>App Settings' two columns: about as long as each other, with clear room between them.</summary>
    public sealed class SettingsColumnsTests
    {
        private const double Row = 26;   // an option

        private static Rect In(Visual what, Visual where) => what.Bounds.WithX(0).WithY(0).TransformToAABB(what.TransformToVisual(where)!.Value);

        private static double End(StackPanel column) => column.Children.Max(group => group.Bounds.Bottom);

        private static async Task Open(RealWindow real, Locale language, int models, Func<AppSettingsDialog, StackPanel, StackPanel, Task> look)
        {
            string folder = Path.Combine(Path.GetTempPath(), "kn-columns-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            foreach (var (file, mb) in new[] { ("ggml-base.en.bin", 141), ("ggml-small.bin", 465) }.Take(models))
                using (var f = File.Create(Path.Combine(folder, file))) f.SetLength(mb * 1048576L);
            var before = LocaleManager.Current;
            void Speak(Locale to)
            {
                LocaleManager.Apply(to);
                typeof(MainWindow).GetMethod("LanguageChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, null);
                real.Settle();
            }
            try
            {
                Speak(language);
                await real.InDialog<AppSettingsDialog>(() => real.Press(Key.OemComma, RawInputModifiers.Control), async box =>
                {
                    box.VoiceModels.Children.Clear();
                    box.VoiceModels.Children.Add(new VoiceModelList(folder, _ => false, _ => true));
                    await Task.Delay(300);
                    box.NoTrayNote.IsVisible = false;   // a desktop with tray icons
                    await Task.Delay(100);
                    real.Settle();
                    await look(box, (StackPanel)box.FindName("LeftColumn")!, (StackPanel)box.FindName("RightColumn")!);
                });
            }
            finally { Speak(before); Directory.Delete(folder, true); }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public Task TheColumnsEndWithinARowOfEachOther(int models) => RealWindow.Run(real => Open(real, Locale.EnUS, models, (box, left, right) =>
        {
            RealWindow.Shoot($"settings-EnUS-{models}", box);
            Assert.InRange(End(right) - End(left), -Row, Row);
            return Task.CompletedTask;
        }));

        [Fact]
        public Task NothingReachesIntoTheRoomBetweenThemInAnyLanguage() => RealWindow.Run(async real =>
        {
            var said = new List<string>();
            var wrong = new List<string>();
            foreach (var language in Enum.GetValues<Locale>())
                await Open(real, language, 2, (box, left, right) =>
                {
                    said.Add($"{language}\tL {End(left):0}\tR {End(right):0}\twithout models {End(right) - box.VoiceModels.Bounds.Height + 19:0}");
                    if (language is Locale.De or Locale.Ar or Locale.RuRU) RealWindow.Shoot($"settings-{language}-2", box);
                    Rect a = In(left, box), b = In(right, box);
                    bool mirrored = language is Locale.Ar or Locale.HeIL or Locale.FaIR or Locale.UrPK;
                    double room = mirrored ? a.Left - b.Right : b.Left - a.Right;
                    if (Math.Abs(room - 32) > 1) wrong.Add($"{language}: {room} between the columns");
                    foreach (var column in new[] { left, right })
                        foreach (var part in column.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c is TextBlock or ComboBox or TextBox or Button))
                        {
                            Rect at = In(part, column);
                            if (at.Left < -5 || at.Right > column.Bounds.Width + 1) wrong.Add($"{language}: {part.Name ?? (part as TextBlock)?.Text} is at {at.Left:0} to {at.Right:0} of {column.Bounds.Width:0}");
                            if (part is TextBlock text && text.FindAncestorOfType<ComboBox>() == null && text.TextLayout.TextLines.Count > 2 && text.FontSize > 11) wrong.Add($"{language}: \"{text.Text}\" has {text.TextLayout.TextLines.Count} lines");
                        }
                    return Task.CompletedTask;
                });
            if (Environment.GetEnvironmentVariable("KN_WINDOW_SHOTS") is { Length: > 0 } folder) File.WriteAllLines(Path.Combine(folder, "settings-columns.txt"), said);
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        });

        /// <summary>Behavior to the end of the left column, then Startup to the end of the right one, and Close.</summary>
        [Theory]
        [InlineData("EnUS", "Dark")]
        [InlineData("EnUS", "SE98")]
        [InlineData("Ar", "Dark")]
        public Task TabGoesDownTheFirstColumnAndThenTheSecond(string speaks, string looks) => RealWindow.Run(async real =>
        {
            var (language, theme, before) = (Enum.Parse<Locale>(speaks), Enum.Parse<Theme>(looks), ThemeManager.Current);
            ThemeManager.Apply(theme);
            try
            {
                await Open(real, language, 1, async (box, left, right) =>
                {
                    Assert.Equal(language == Locale.Ar, In(left, box).Left > In(right, box).Left);
                    RealWindow.Shoot($"settings-{language}-{theme}", box);
                    var stops = new List<string>();
                    for (int i = 0; i < 20; i++)
                    {
                        if (box.FocusManager!.GetFocusedElement() is not Control on || on == box.CloseBtn) break;
                        double top = In(on, box).Top;
                        stops.Add((left.IsVisualAncestorOf(on) ? "1" : right.IsVisualAncestorOf(on) ? "2" : "?") + $" {top:0000}");
                        box.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                        await Task.Delay(20);
                    }
                    Assert.Equal(17, stops.Count);
                    Assert.Equal(stops.OrderBy(s => s, StringComparer.Ordinal), stops);
                });
            }
            finally { ThemeManager.Apply(before); }
        });
    }
}
