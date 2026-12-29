using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    // Opens a real card in a real popup window and reads where Windows put it, so the placement is
    // measured the way a user sees it rather than recomputed from the same arithmetic it tests. Shows
    // windows: run it on a lab VM, not on a desktop somebody works at.
    [Collection("Application resources")]
    public sealed class MenuPlacementWindowTests
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

        [Theory]
        [InlineData(false, 1)]
        [InlineData(true, 1)]
        [InlineData(false, 1.5)]
        [InlineData(true, 1.5)]
        public void ARightClickCardOpensAtTheCursor(bool rightToLeft, double drawn) => CardColorBehaviorTests.WithShell((_, _) =>
        {
            // The language sets the direction, as in the app: once LayoutDirection.Install has run (App.OnStartup, or
            // an earlier test in the same process), every menu takes the language's direction as it opens, whatever
            // was set on the menu itself.
            var previous = KillerNotes.Services.LocaleManager.Current;
            KillerNotes.Services.LayoutDirection.Install();
            KillerNotes.Services.LocaleManager.Apply(rightToLeft ? KillerNotes.Services.Locale.Ar : KillerNotes.Services.Locale.EnUS);
            var direction = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            var host = new Window { Content = new Border(), Width = 900, Height = 500, Left = 40, Top = 40,
                ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None, FlowDirection = direction };
            host.Show();
            var menu = new ContextMenu();
            foreach (string header in new[] { "Copy", "Paste", "Select all" }) menu.Items.Add(new MenuItem { Header = header });
            try
            {
                // AbsolutePoint, so the app's MousePoint handler leaves it alone and the real cursor
                // (wherever the lab VM has it) plays no part.
                menu.PlacementTarget = (FrameworkElement)host.Content;
                menu.Placement = PlacementMode.AbsolutePoint;
                menu.IsOpen = true;
                // At a larger app size the whole menu is drawn larger, and the room for its shadow with it.
                if (drawn != 1) menu.LayoutTransform = new System.Windows.Media.ScaleTransform(drawn, drawn);
                Pump();
                var cursor = new Point(600, 300);
                MainWindow.PlaceAtScreenPoint(menu, cursor);
                Pump();

                var source = (HwndSource)PresentationSource.FromVisual(menu)!;
                double scale = source.CompositionTarget!.TransformToDevice.M11;
                Assert.True(GetWindowRect(source.Handle, out var rect));
                var halo = (Thickness)Application.Current.FindResource("MenuHaloMargin");
                double cardLeft = rect.Left + halo.Left * drawn * scale, cardRight = rect.Right - halo.Right * drawn * scale;
                double cardTop = rect.Top + halo.Top * drawn * scale;

                // The family gap: left to right the card's top-left sits 5 right of and below the
                // cursor; right to left its top-right sits 5 left of it and below.
                double gap = MainWindow.MenuGap * scale;
                double corner = rightToLeft ? cardRight + gap : cardLeft - gap;
                Assert.True(Math.Abs(corner - cursor.X) <= 2,
                    $"card {cardLeft}..{cardRight} (popup {rect.Left}..{rect.Right}), cursor {cursor.X}");
                Assert.True(Math.Abs(cardTop - gap - cursor.Y) <= 2, $"card top {cardTop}, cursor {cursor.Y}");
            }
            finally
            {
                menu.IsOpen = false;
                host.Close();
                KillerNotes.Services.LocaleManager.Apply(previous);
            }
        });

        private static void Pump()
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
    }
}
