using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerNotes.Controls.Sketch;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The sketch pad's buttons under the mouse.</summary>
    public sealed class SketchPadMouseTests
    {
        [Fact]
        public Task EveryButtonIsUnderTheMouse() => RealWindow.Run(async real =>
        {
            typeof(MainWindow).GetMethod("ShowSketchPad", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, null);
            await Task.Delay(800);
            real.Settle();
            var pad = RealWindow.Windows.OfType<SketchPadWindow>().Single();
            try
            {
                string covered = "";
                foreach (var button in pad.GetVisualDescendants().OfType<Avalonia.Controls.Button>().Where(b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled))
                {
                    var at = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), pad)!.Value;
                    var hit = pad.InputHitTest(at) as Visual;
                    if (hit != button && (hit == null || !button.IsVisualAncestorOf(hit)))
                        covered += $"{AutomationProperties.GetName(button)} at {at}: {hit?.GetType().Name} in {hit?.GetVisualParent()?.GetType().Name} {hit?.Bounds}\n";
                }
                Assert.True(covered == "", covered);

                var tool = pad.GetVisualDescendants().OfType<Avalonia.Controls.Button>().First(b => AutomationProperties.GetName(b)?.StartsWith("Rectangle") == true);
                var place = tool.TranslatePoint(new Point(10, 10), pad)!.Value;
                pad.MouseMove(place);
                pad.MouseDown(place, MouseButton.Left);
                pad.MouseUp(place, MouseButton.Left);
                real.Settle();
                Assert.Equal("Rect", typeof(SketchPadWindow).GetField("_tool", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(pad)!.ToString());
            }
            finally
            {
                // It fades out first, and the next test needs the keyboard in the main window.
                pad.Close();
                await real.Until(() => !RealWindow.Windows.Contains(pad), "the sketch pad to close");
            }
            real.WriteNote("a note after it");
        });
    }
}
