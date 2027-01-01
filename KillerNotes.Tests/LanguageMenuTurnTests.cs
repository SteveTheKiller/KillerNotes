using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>Picking a language that reads the other way keeps the language menu open, turned beside the rail on
    /// its new side, and it still closes the way any menu does. Real clicks, so it needs a real desktop, signed in at
    /// the screen; a hidden desktop gives a menu no mouse.</summary>
    [Collection("Application resources")]
    public sealed class LanguageMenuTurnTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PickingArabicTurnsTheMenuBesideTheRailAndItStillCloses(bool sidebarRight) => CardColorBehaviorTests.WithShell((window, _) =>
        {
            // The sidebar's side, applied the way the app applies it. Placement keeps its side in a static, so the left
            // case applies it too rather than inherit the right case's.
            var mainWindow = typeof(KillerNotes.Shell.MainWindow);
            const System.Reflection.BindingFlags Own = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            if (sidebarRight) mainWindow.GetMethod("SelectSidebarSide", Own)!.Invoke(window, new object[] { true });
            else mainWindow.GetMethod("ApplySidebarSide", Own)!.Invoke(window, null);
            var previous = LocaleManager.Current;
            LayoutDirection.Install();   // App.OnStartup does this; windows and menus take the language's direction
            ShowForClicks(window);
            var menu = (ContextMenu)window.FindName("LangMenu");
            try
            {
                // Opened and picked with real clicks, as a person does it: the menu's own mouse handling runs.
                Click(window, (FrameworkElement)window.FindName("LangButton"));
                Wait(window, 1500);   // the first open in a process loads the menu's resources and runs its fade
                Assert.True(menu.IsOpen);
                Click(window, Row(menu, Locale.Ar));
                Wait(window, 500);
                Assert.Equal(Locale.Ar, LocaleManager.Current);
                Assert.Equal(FlowDirection.RightToLeft, window.FlowDirection);
                Assert.True(menu.IsOpen, "The menu stays open after a pick.");

                // Inside the window, in the pane's corner beside the rail, wherever the turn put the rail. Measured on
                // the card, without the shadow margin around it (the template's FlyoutCard border).
                var pane = (FrameworkElement)window.FindName("ContentPane");
                var cardStyle = (Style)window.FindResource("FlyoutCard");
                Rect paneScreen = ScreenRect(pane);
                Rect menuScreen = ScreenRect(Descendants(menu).OfType<Border>().First(b => ReferenceEquals(b.Style, cardStyle)));
                Rect railScreen = ScreenRect((FrameworkElement)window.FindName("LangButton"));
                Rect windowScreen = ScreenRect((FrameworkElement)window.Content);
                Assert.True(menuScreen.Left >= windowScreen.Left - 1 && menuScreen.Right <= windowScreen.Right + 1,
                    $"Menu {menuScreen} is outside the window {windowScreen}.");
                bool railOnRight = railScreen.Left > paneScreen.Left + paneScreen.Width / 2;
                double gap = railOnRight ? railScreen.Left - menuScreen.Right : menuScreen.Left - railScreen.Right;
                Assert.True(gap >= -1 && gap < 40, $"Menu {menuScreen} is not beside the rail {railScreen}.");

                // A real click away closes it, as it closes any menu: in the pane, at the side away from the rail. With three columns
                // the menu reaches over most of the pane, so the place has to be clear of it.
                double across = railOnRight ? paneScreen.Left + 60 : paneScreen.Right - 60;
                Rect covered = Rect.Inflate(menuScreen, 30, 30);
                Point away = new[] { paneScreen.Top + paneScreen.Height / 2, paneScreen.Top + 60, paneScreen.Bottom - 60 }.Select(y => new Point(across, y))
                    .FirstOrDefault(p => !covered.Contains(p));
                Assert.True(away != default, $"The menu {menuScreen} leaves nothing of the page {paneScreen} to click on.");
                Assert.True(SetCursorPos((int)away.X, (int)away.Y));
                mouse_event(0x0002, 0, 0, 0, IntPtr.Zero);   // left button down
                mouse_event(0x0004, 0, 0, 0, IntPtr.Zero);   // left button up
                Pump(window);
                Assert.False(menu.IsOpen, $"A click away, at {away}, closes the turned menu {menuScreen} over the page {paneScreen}.");
                Wait(window, 600);   // the close fade
                Assert.Null(PresentationSource.FromVisual(menu));
            }
            finally
            {
                menu.IsOpen = false;
                LocaleManager.Apply(previous);
            }
        });

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetCursorPos(int x, int y);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, IntPtr extra);

        private static RadioButton Row(ContextMenu menu, Locale locale)
            => ((Panel)((MenuItem)menu.Items[0]).Header).Children.OfType<RadioButton>().Single(r => (Locale)r.Tag == locale);

        private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
                yield return child;
                foreach (var d in Descendants(child)) yield return d;
            }
        }

        private static Rect ScreenRect(FrameworkElement element)
        {
            Point a = element.PointToScreen(new Point(0, 0));
            Point b = element.PointToScreen(new Point(element.ActualWidth, element.ActualHeight));
            return new Rect(a, b);
        }

        /// <summary>Whole on the first screen, also on a small one, or a click on the rail lands beside the screen or on the
        /// taskbar. On top, so the real clicks land on this window and not on another app's (the lab desktop runs other
        /// apps; Windows does not let a test process take the foreground by itself).</summary>
        internal static void ShowForClicks(Window window)
        {
            var screen = SystemParameters.WorkArea;
            window.Width = Math.Min(1000, screen.Width); window.Height = Math.Min(760, screen.Height - 40);
            window.Left = Math.Min(900, screen.Right - window.Width); window.Top = screen.Top + 40;
            window.Topmost = true;
            window.Show();
            window.Activate();
            Pump(window);
        }

        internal static void Click(Window window, FrameworkElement element)
        {
            Point at = element.PointToScreen(new Point(element.ActualWidth / 2, element.ActualHeight / 2));
            Assert.True(SetCursorPos((int)at.X, (int)at.Y));
            Wait(window, 200);
            mouse_event(0x0002, 0, 0, 0, IntPtr.Zero);
            Wait(window, 50);
            mouse_event(0x0004, 0, 0, 0, IntPtr.Zero);
        }

        internal static void Wait(Window window, int ms)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        private static void Pump(Window window)
        {
            for (int i = 0; i < 3; i++) window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        }
    }
}
