// ═══════════════════════════════════════════════════════════
//  CONTEXT MENU PLACEMENT UNDER THE APP SCALE
// ═══════════════════════════════════════════════════════════
//
// A ContextMenu defaults to PlacementMode.MousePoint, and WPF resolves that by taking the mouse
// position relative to the PLACEMENT TARGET and pushing it out through that element's ancestor
// transforms. ScaleHost (AppScale.cs) carries a ScaleTransform as its LayoutTransform, and every
// context menu in the app hangs off something inside it - the notes list, the editor, the tag
// rows. So the offset is multiplied by the app scale, and the menu opens further from the cursor
// the further the cursor is from ScaleHost's origin. At 1.2 and a click in the middle of the
// editor that is comfortably an inch (reported 2026-08-23).
//
// The scale is not the bug and must not be "fixed" by scaling the menu back: the menu renders in
// its own popup HWND at the right size already. Only the placement ARITHMETIC is wrong.
//
// So place it in screen space instead, where no transform applies. AbsolutePoint offsets are
// device-independent units on the screen, which is what the mouse position converts to cleanly.
//
// Doing it on Opened rather than ContextMenuOpening is deliberate: the menu has to exist and have
// its own PresentationSource before it can be re-placed, and setting Placement/offsets on an open
// Popup repositions it. Doing it in ContextMenuOpening means guessing at which ContextMenu the
// event belongs to, which is exactly the fiddly part.

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace KillerNotes.Shell
{
    public partial class MainWindow
    {
        /// <summary>Registered once, for every ContextMenu in the app rather than menu by menu -
        /// there are a dozen of them and a new one must not have to remember this.</summary>
        private static void HookContextMenuPlacement()
        {
            EventManager.RegisterClassHandler(
                typeof(ContextMenu), ContextMenu.OpenedEvent,
                new RoutedEventHandler(ContextMenuOpenedPlacement));
        }

        private static void ContextMenuOpenedPlacement(object sender, RoutedEventArgs e)
        {
            if (sender is not ContextMenu menu) return;
            DescribeMenuShortcuts(menu);
            // Only the ones left on the default. A menu that asks for a specific placement - the
            // font size and color popups open Bottom against their button, per the family rule
            // that a flyout anchors to the control that opened it - is deliberate and is left
            // alone.
            if (menu.Placement != PlacementMode.MousePoint) return;
            PlaceAtScreenPoint(menu, GetCursorScreenPoint());
        }

        /// <summary>Puts an open menu's card corner on a point given in raw screen pixels.</summary>
        internal static void PlaceAtScreenPoint(ContextMenu menu, Point screen)
        {
            try
            {
                // Screen position of the cursor, in device-independent units. Mouse.GetPosition
                // needs a visual, and the menu's own popup root is the one visual guaranteed to
                // exist here; its PresentationSource carries the DPI transform to undo.
                var src = PresentationSource.FromVisual(menu);
                if (src?.CompositionTarget is not CompositionTarget ct) return;

                var device = ct.TransformToDevice;
                if (device.M11 == 0 || device.M22 == 0) return;

                // The halo has to come off. AbsolutePoint positions the POPUP's top-left, and the
                // visible card is inset from that by MenuRoot's shadow margin, so placing the
                // popup at the cursor puts the card down and to the right of it by the whole
                // halo. The style's own negative offsets do the same subtraction for menus this
                // handler leaves alone - one number in Controls.xaml, read by both.
                var halo = Application.Current?.TryFindResource("MenuHaloMargin") as Thickness?
                           ?? new Thickness(0);
                // The room for the shadow grows with a menu that is drawn at the app's size.
                double drawn = KillerFamily.Windowing.DialogScale.MenuScale(menu);
                halo = new Thickness(halo.Left * drawn, halo.Top * drawn, halo.Right * drawn, halo.Bottom * drawn);

                // A menu usually takes its direction from the element it opened on, and
                // LayoutDirection leaves an inherited value that already matches the language
                // alone. Dropping the target drops that inheritance, so a right-to-left menu fell
                // back to left to right and opened on the wrong side of the cursor. Keep it as a
                // value of the menu's own.
                var direction = menu.FlowDirection;
                menu.Placement = PlacementMode.AbsolutePoint;
                menu.PlacementTarget = null;
                if (menu.FlowDirection != direction) menu.FlowDirection = direction;
                menu.HorizontalOffset = MenuLeft(screen.X / device.M11, halo,
                    direction == FlowDirection.RightToLeft);
                menu.VerticalOffset = screen.Y / device.M22 - halo.Top + MenuGap;
                menu.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,
                    new Action(() => SnapToCursor(menu, screen, halo)));
            }
            catch (InvalidOperationException)
            {
                // The menu closed underneath us, or has no source yet. A menu in its old place is
                // a great deal better than a menu that threw on the dispatcher.
            }
        }

        /// <summary>The popup's AbsolutePoint offset in screen units. Left to right the card's top-left
        /// meets the cursor; right to left its top-right does, so the menu opens toward the reading
        /// start the way a Windows menu does in those languages. A right-to-left popup is already
        /// mirrored by WPF, which puts its RIGHT edge at the offset, so only the halo comes off there;
        /// subtracting the width as well threw the card a whole card-width left of the cursor
        /// (MenuPlacementWindowTests measures the real popup).</summary>
        internal static double MenuLeft(double cursorX, Thickness halo, bool rightToLeft)
            => rightToLeft ? cursorX + halo.Right - MenuGap : cursorX - halo.Left + MenuGap;

        /// <summary>The family gap between the pointer and the card's near corner, in screen units. The
        /// ContextMenu style's offsets give the same 5 to menus this handler leaves alone.</summary>
        internal const double MenuGap = 5;

        /// <summary>Second look once WPF has laid the popup out, in screen pixels. Whichever side of the
        /// click the card ended up on, its near edges move to the family gap from it. WPF flips a card
        /// that does not fit at a screen edge, and the halo then sat between card and click: 39px off
        /// (measured on 2026-12-09). The move is never more than the halo and the gap, so a card
        /// WPF had to push onto the screen stays there.
        private static void SnapToCursor(ContextMenu menu, Point screen, Thickness halo)
        {
            try
            {
                if (!menu.IsOpen || menu.Placement != PlacementMode.AbsolutePoint) return;
                if (menu.Template?.FindName("MenuRoot", menu) is not FrameworkElement card || card.ActualWidth <= 0) return;
                if (PresentationSource.FromVisual(card)?.CompositionTarget is not CompositionTarget ct) return;
                double sx = ct.TransformToDevice.M11, sy = ct.TransformToDevice.M22;
                if (sx == 0 || sy == 0) return;
                Point a = card.PointToScreen(new Point(0, 0));
                Point b = card.PointToScreen(new Point(card.ActualWidth, card.ActualHeight));
                double left = Math.Min(a.X, b.X), right = Math.Max(a.X, b.X);
                double top = Math.Min(a.Y, b.Y), bottom = Math.Max(a.Y, b.Y);
                double dx = (left + right) / 2 < screen.X
                    ? screen.X - MenuGap * sx - right
                    : screen.X + MenuGap * sx - left;
                double dy = (top + bottom) / 2 < screen.Y
                    ? screen.Y - MenuGap * sy - bottom
                    : screen.Y + MenuGap * sy - top;
                if (Math.Abs(dx) >= 1 && Math.Abs(dx) <= (halo.Left + halo.Right + MenuGap) * sx)
                    menu.HorizontalOffset += dx / sx;
                if (Math.Abs(dy) >= 1 && Math.Abs(dy) <= (halo.Top + halo.Bottom + MenuGap) * sy)
                    menu.VerticalOffset += dy / sy;
            }
            catch (InvalidOperationException)
            {
                // Closed before the second look; nothing to move.
            }
        }

        /// <summary>The cursor in raw screen pixels. Win32 rather than Mouse.GetPosition against a
        /// visual, because every visual in this window sits under the very transform being worked
        /// around - asking one of them for the mouse position reintroduces the error.</summary>
        private static Point GetCursorScreenPoint()
        {
            return NativeMethods.GetCursorPos(out var p)
                ? new Point(p.X, p.Y)
                : new Point(0, 0);
        }

        private static class NativeMethods
        {
            [System.Runtime.InteropServices.StructLayout(
                System.Runtime.InteropServices.LayoutKind.Sequential)]
            internal struct POINT { public int X; public int Y; }

            [System.Runtime.InteropServices.DllImport("user32.dll")]
            [return: System.Runtime.InteropServices.MarshalAs(
                System.Runtime.InteropServices.UnmanagedType.Bool)]
            internal static extern bool GetCursorPos(out POINT lpPoint);
        }
    }
}
