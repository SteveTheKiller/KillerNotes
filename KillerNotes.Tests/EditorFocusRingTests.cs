using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    // The note has no frame around it, whatever key put the keyboard there. Only high contrast draws its ring, so the
    // ring's place is checked too, in the real window. Opens a window, so it runs with the
    // window tests on a lab VM, never on a desktop somebody works at.
    [Collection("Application resources")]
    public sealed class EditorFocusRingTests
    {
        private static void Settle(Window window)
        {
            for (int i = 0; i < 4; i++)
            {
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                window.UpdateLayout();
            }
        }

        private static Rect Bounds(FrameworkElement e, Visual root) => e.TransformToAncestor(root).TransformBounds(new Rect(e.RenderSize));

        private static System.Collections.Generic.IEnumerable<FrameworkElement> Rings(DependencyObject node)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            {
                var child = VisualTreeHelper.GetChild(node, i);
                if (child is FrameworkElement f && f.GetType().FullName == "KillerFamily.Accessibility.FocusRing" && f.IsVisible) yield return f;
                foreach (var found in Rings(child)) yield return found;
            }
        }

        [Theory]
        [InlineData(Theme.Dark, true)]
        [InlineData(Theme.SE98, true)]
        [InlineData(Theme.Dark, false)]
        [InlineData(Theme.SE98, false)]
        public void TheNoteHasNoFrameAndHighContrastsRingLiesBelowTheFormatBar(Theme theme, bool docked) => CardColorBehaviorTests.WithShell((window, host) =>
        {
            Theme previous = ThemeManager.Current;
            // WPF draws focus rings only after keyboard use, which a test window never sees.
            var always = typeof(KeyboardNavigation).GetProperty("AlwaysShowFocusVisual", BindingFlags.Static | BindingFlags.NonPublic)!;
            bool wasDocked = MainWindow.FormatBarDocked;
            try
            {
                always.SetValue(null, true);
                ThemeManager.Apply(theme);
                window.Width = 1200; window.Height = 700;
                MarkdownAuthoringTests.Ready(window);
                long id = NoteStore.Create("Network map");
                typeof(MainWindow).GetMethod("RefreshList", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                    null, new[] { typeof(bool) }, null)!.Invoke(window, new object[] { false });
                host.OpenNote(id);
                if (MainWindow.FormatBarDocked != docked) window.ToggleFormatBarPlacement();
                Settle(window);
                var editor = (RichTextBox)window.FindName("Editor");
                var bar = (FrameworkElement)window.FindName("FormatBar");
                Keyboard.Focus(editor);
                // The bar slides into place; measure it where it stops.
                var frame = new DispatcherFrame();
                var timer = new DispatcherTimer { Interval = System.TimeSpan.FromSeconds(0.8) };
                timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
                timer.Start();
                Dispatcher.PushFrame(frame);
                Settle(window);

                var root = (FrameworkElement)window.Content;
                // The note's own ring: the widest one showing, the editor being the widest thing that can have the keyboard.
                var ring = Rings(window).OrderByDescending(f => f.ActualWidth).FirstOrDefault();
                Assert.NotNull(ring);
                Rect r = Bounds(ring!, root), b = Bounds(bar, root), e = Bounds(editor, root);
                Assert.True(r.Width > e.Width / 2, $"The widest ring is {r.Width:0.#} wide, not the note's.");
                Assert.True(VisualTreeHelper.GetDrawing(ring!) is null or { Children.Count: 0 }, "The note has a frame around it outside high contrast.");
                // Clear of the bar and of 98SE's sunken frame, whose two lines sit on the note's top edge right under it.
                if (docked) Assert.True(r.Top >= b.Bottom + 1.5, $"The ring's top is at {r.Top:0.#}, on or under the bar that ends at {b.Bottom:0.#}.");
                Assert.True(r.Left >= e.Left - 0.5 && r.Right <= e.Right + 0.5, $"The ring runs {r.Left:0.#}-{r.Right:0.#} past the note's {e.Left:0.#}-{e.Right:0.#}.");

                // Typing hides it: the caret shows where you are.
                editor.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, editor, "x"))
                    { RoutedEvent = TextCompositionManager.PreviewTextInputEvent });
                Settle(window);
                Assert.True(!Rings(window).Any(f => f.ActualWidth > e.Width / 2), "The ring stays while you type in the note.");
            }
            finally
            {
                always.SetValue(null, false);
                if (MainWindow.FormatBarDocked != wasDocked) window.ToggleFormatBarPlacement();
                ThemeManager.Apply(previous);
            }
        });
    }
}
