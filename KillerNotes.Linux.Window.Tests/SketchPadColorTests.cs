using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.VisualTree;
using KillerNotes.Controls.Sketch;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The icons on the sketch pad's gray buttons have the color of the button's words, and the chosen tool is marked in
    /// every theme.</summary>
    public sealed class SketchPadColorTests
    {
        [Fact]
        public Task IconsTakeTheirButtonsColorAndTheChosenToolIsMarked() => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            typeof(MainWindow).GetMethod("ShowSketchPad", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, null);
            await Task.Delay(800);
            real.Settle();
            var pad = RealWindow.Windows.OfType<SketchPadWindow>().Single();
            try
            {
                Call(pad, "ToggleFill");
                Call(pad, "SetTool", Enum.Parse(typeof(SketchPadWindow).GetNestedType("Tool", BindingFlags.NonPublic)!, "Bucket"));
                string wrong = "";
                foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.SE98, Theme.TrashPolka })
                {
                    ThemeManager.Apply(theme);
                    await Task.Delay(200);
                    real.Settle();
                    foreach (var button in pad.GetVisualDescendants().OfType<Avalonia.Controls.Button>().Where(b => b.IsEffectivelyVisible && b.Content is Control))
                    {
                        string name = $"{theme}, {Avalonia.Automation.AutomationProperties.GetName(button)}: ";
                        var words = Of(button.Foreground);
                        foreach (var part in ((Control)button.Content!).GetSelfAndVisualDescendants())
                            foreach (var brush in part switch
                                     {
                                         TextBlock text => new[] { text.Foreground },
                                         Shape shape => [shape.Fill, shape.Stroke],
                                         Border border => [border.Background, border.BorderBrush],
                                         _ => [],
                                     })
                                if (Of(brush) is { A: > 0 } color && color != words) wrong += $"{name}{part.GetType().Name} is {color}, the words {words}\n";
                    }
                    var bucket = pad.GetVisualDescendants().OfType<Avalonia.Controls.Button>().First(b => Avalonia.Automation.AutomationProperties.GetName(b)?.StartsWith("Paint bucket") == true);
                    if (bucket.GetVisualDescendants().OfType<Border>().Any(b => b.Name == "ink" && b.IsVisible)) wrong += $"{theme}: artwork lies over the chosen tool\n";
                    if (Of(bucket.Foreground) != Of(Avalonia.Application.Current!.FindResource("SelectionFg") as IBrush)) wrong += $"{theme}: the chosen tool has the color of the others\n";
                }
                Assert.True(wrong == "", wrong);
            }
            finally
            {
                ThemeManager.Apply(before);
                pad.Close();
                await real.Until(() => !RealWindow.Windows.Contains(pad), "the sketch pad to close");
            }
        });

        private static Color? Of(IBrush? brush) => (brush as ISolidColorBrush)?.Color;

        private static void Call(SketchPadWindow pad, string method, params object[] with) =>
            typeof(SketchPadWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(pad, with);
    }
}
