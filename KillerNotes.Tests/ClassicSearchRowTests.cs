using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    // 98SE keeps the note search at the top of the sidebar, beside the icon rail. Its last button once ran under the
    // rail's collapse arrow, on either side. Opens a window, so it runs with the window tests, never on a desktop in use.
    [Collection("Application resources")]
    public sealed class ClassicSearchRowTests
    {
        private static void Call(MainWindow window, string name, params object[] args) =>
            typeof(MainWindow).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                .First(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(window, args);

        private static void Settle(Window window)
        {
            for (int i = 0; i < 4; i++)
            {
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                window.UpdateLayout();
            }
        }

        private static Rect Bounds(FrameworkElement element, Visual root) =>
            element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));

        [Fact]
        public void TheSearchRowKeepsClearOfTheRailOnEitherSide() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            Theme previous = ThemeManager.Current;
            var wrong = new List<string>();
            try
            {
                window.Width = 1100; window.Height = 700;
                MarkdownAuthoringTests.Ready(window);
                ThemeManager.Apply(Theme.SE98);
                Settle(window);
                var root = (FrameworkElement)window.Content;
                var toggle = (FrameworkElement)window.FindName("SidebarToggleBtn");
                foreach (bool right in new[] { false, true })
                {
                    Call(window, "SelectSidebarSide", right);
                    Settle(window);
                    Rect arrow = Bounds(toggle, root), slot = Bounds((FrameworkElement)window.FindName("ClassicSearchBand"), root);
                    foreach (string name in new[] { "TitleNoteSearch", "SearchFilterBtn", "SidebarReplaceBtn" })
                    {
                        Rect part = Bounds((FrameworkElement)window.FindName(name), root);
                        string at = $"{name} with the sidebar on the {(right ? "right" : "left")}: {part.Left:0.#}-{part.Right:0.#}";
                        if (part.Right > arrow.Left && part.Left < arrow.Right) wrong.Add($"{at} meets the arrow {arrow.Left:0.#}-{arrow.Right:0.#}");
                        if (part.Left < slot.Left - 0.5 || part.Right > slot.Right + 0.5) wrong.Add($"{at} leaves its row {slot.Left:0.#}-{slot.Right:0.#}");
                    }
                }
                Call(window, "SelectSidebarSide", false);
                ThemeManager.Apply(Theme.Dark);
                Settle(window);
                double caption = ((FrameworkElement)window.FindName("TitleNoteSearch")).ActualWidth;
                if (caption != 308) wrong.Add($"back in the caption the search is {caption:0.#} wide");
            }
            finally { ThemeManager.Apply(previous); }
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        });
    }
}
