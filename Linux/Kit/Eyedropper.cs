using System.Runtime.InteropServices;
using Tmds.DBus.Protocol;
using Avalonia.Layout;

namespace KillerFamily.Compat
{
    /// <summary>Asks the desktop for the color under the next click. Only the desktop may read the screen on Wayland,
    /// so this goes through its portal. An X11 desktop without one is read directly, as X11 lets any app do.</summary>
    internal static class ScreenColor
    {
        private const string Portal = "org.freedesktop.portal.Desktop", Root = "/org/freedesktop/portal/desktop", Screenshot = "org.freedesktop.portal.Screenshot";
        private static Task<bool>? _offered;

        private static Task<bool>? _portal;

        /// <summary>Whether there is a color picker: the desktop's, or an X11 screen to read. Asked once.</summary>
        internal static Task<bool> Offered => _offered ??= Ask();

        private static async Task<bool> Ask() => await HasPortal() || X11.Usable;

        private static Task<bool> HasPortal() => _portal ??= AskPortal();

        private static async Task<bool> AskPortal()
        {
            try
            {
                var bus = DBusConnection.Session;
                await bus.ConnectAsync();
                return await bus.CallMethodAsync(Version(bus), static (m, _) => m.GetBodyReader().ReadVariantValue().GetUInt32(), null) >= 2;
            }
            catch { return false; }   // no session bus, no portal, or a portal without screenshots

            static MessageBuffer Version(DBusConnection bus)
            {
                using var w = bus.GetMessageWriter();
                w.WriteMethodCallHeader(Portal, Root, "org.freedesktop.DBus.Properties", "Get", "ss", MessageFlags.None);
                w.WriteString(Screenshot);
                w.WriteString("version");
                return w.CreateMessage();
            }
        }

        /// <summary>The color the user clicked, or null when they left without one.</summary>
        internal static async Task<Color?> Pick()
        {
            if (!await HasPortal()) return X11.Usable ? await X11.Pick() : null;   // also for Alt+E, which skips Offered
            try
            {
                // Its own connection: the shared one does not tell its name, which is part of the answer's address.
                using var bus = new DBusConnection(DBusAddress.Session!);
                await bus.ConnectAsync();
                string token = "killer" + Guid.NewGuid().ToString("N");
                string request = $"{Root}/request/{bus.UniqueName![1..].Replace('.', '_')}/{token}";
                var answer = new TaskCompletionSource<Color?>(TaskCreationOptions.RunContinuationsAsynchronously);
                // Listening starts before the call, so a quick answer is not missed.
                using var watch = await bus.WatchSignalAsync<Color?>(Portal, request, "org.freedesktop.portal.Request", "Response", static (m, _) => Read(m),
                    (Exception? lost, Color? color) => answer.TrySetResult(lost == null ? color : null), null, false, ObserverFlags.EmitOnConnectionDispose);
                await bus.CallMethodAsync(Call(bus, token));
                return await answer.Task;
            }
            catch { return null; }

            static MessageBuffer Call(DBusConnection bus, string token)
            {
                using var w = bus.GetMessageWriter();
                w.WriteMethodCallHeader(Portal, Root, Screenshot, "PickColor", "sa{sv}", MessageFlags.None);
                w.WriteString("");
                w.WriteDictionary(new Dictionary<string, VariantValue> { ["handle_token"] = token });
                return w.CreateMessage();
            }
            static Color? Read(Message m)
            {
                var body = m.GetBodyReader();
                if (body.ReadUInt32() != 0 || !body.ReadDictionaryOfStringToVariantValue().TryGetValue("color", out var rgb)) return null;
                byte At(int i) => (byte)Math.Round(Math.Clamp(rgb.GetItem(i).GetDouble(), 0, 1) * 255);
                return Color.FromRgb(At(0), At(1), At(2));
            }
        }

        /// <summary>A screen pixel as a color: each channel is the pixel's bits under its mask, spread to a full byte.
        /// An indexed screen has no masks, and gives no color rather than black.</summary>
        internal static Color? FromPixel(ulong pixel, ulong red, ulong green, ulong blue)
        {
            if (red == 0 || green == 0 || blue == 0) return null;
            return Color.FromRgb(Channel(red), Channel(green), Channel(blue));

            byte Channel(ulong mask)
            {
                int shift = System.Numerics.BitOperations.TrailingZeroCount(mask);
                return (byte)Math.Round((double)((pixel & mask) >> shift) * 255 / (mask >> shift));
            }
        }

        /// <summary>The eyedropper on an X11 desktop with no portal. The next click anywhere is caught under a crosshair,
        /// the way X11's own color pickers do it, and the pixel under it is read off the screen. Escape or another button
        /// leaves. No window opens.</summary>
        private static class X11
        {
            private const string Lib = "libX11.so.6";
            private const int KeyPress = 2, ButtonPress = 4, GrabModeAsync = 1, ZPixmap = 2;
            [DllImport(Lib)] private static extern IntPtr XOpenDisplay(IntPtr name);
            [DllImport(Lib)] private static extern int XCloseDisplay(IntPtr display);
            [DllImport(Lib)] private static extern IntPtr XDefaultRootWindow(IntPtr display);
            [DllImport(Lib)] private static extern IntPtr XCreateFontCursor(IntPtr display, uint shape);
            [DllImport(Lib)] private static extern int XFreeCursor(IntPtr display, IntPtr cursor);
            [DllImport(Lib)] private static extern int XGrabPointer(IntPtr display, IntPtr window, bool ownerEvents, uint mask, int pointerMode, int keyboardMode, IntPtr confineTo, IntPtr cursor, IntPtr time);
            [DllImport(Lib)] private static extern int XUngrabPointer(IntPtr display, IntPtr time);
            [DllImport(Lib)] private static extern int XGrabKeyboard(IntPtr display, IntPtr window, bool ownerEvents, int pointerMode, int keyboardMode, IntPtr time);
            [DllImport(Lib)] private static extern int XUngrabKeyboard(IntPtr display, IntPtr time);
            [DllImport(Lib)] private static extern int XNextEvent(IntPtr display, IntPtr evt);
            [DllImport(Lib)] private static extern int XPending(IntPtr display);
            [DllImport(Lib)] private static extern byte XKeysymToKeycode(IntPtr display, IntPtr keysym);
            [DllImport(Lib)] private static extern IntPtr XGetImage(IntPtr display, IntPtr drawable, int x, int y, uint width, uint height, UIntPtr planes, int format);
            [DllImport(Lib)] private static extern UIntPtr XGetPixel(IntPtr image, int x, int y);
            [DllImport(Lib)] private static extern int XDestroyImage(IntPtr image);

            /// <summary>An X11 session (not X11 apps under Wayland, which can't see the other windows) with a display to open.</summary>
            internal static bool Usable
            {
                get
                {
                    if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))) return false;
                    try
                    {
                        IntPtr display = XOpenDisplay(IntPtr.Zero);
                        if (display == IntPtr.Zero) return false;
                        XCloseDisplay(display);
                        return true;
                    }
                    catch { return false; }   // no libX11
                }
            }

            internal static Task<Color?> Pick() => Task.Run(() =>
            {
                try { return Catch(); }
                catch { return null; }   // no libX11, or the display went away
            });

            private static Color? Catch()
            {
                IntPtr display = XOpenDisplay(IntPtr.Zero);
                if (display == IntPtr.Zero) return null;
                IntPtr cursor = IntPtr.Zero, evt = Marshal.AllocHGlobal(192);   // an XEvent is 24 longs
                try
                {
                    IntPtr root = XDefaultRootWindow(display);
                    cursor = XCreateFontCursor(display, 34);   // the crosshair
                    if (XGrabPointer(display, root, false, 1 << 2, GrabModeAsync, GrabModeAsync, IntPtr.Zero, cursor, IntPtr.Zero) != 0) return null;   // someone else holds the pointer
                    // Without the keyboard, Escape could not leave and keys would reach the app behind.
                    if (XGrabKeyboard(display, root, false, GrabModeAsync, GrabModeAsync, IntPtr.Zero) != 0) return null;
                    byte escape = XKeysymToKeycode(display, 0xff1b);
                    // The whole desktop waits on this click, so a pick nobody finishes lets the mouse go after two minutes.
                    var until = DateTime.UtcNow.AddMinutes(2);
                    while (true)
                    {
                        if (XPending(display) == 0)
                        {
                            if (DateTime.UtcNow > until) return null;
                            Thread.Sleep(20);
                            continue;
                        }
                        XNextEvent(display, evt);
                        int type = Marshal.ReadInt32(evt);
                        // Key and button events share a layout: the root position at 72 and 76, the key or button at 84.
                        if (type == KeyPress && Marshal.ReadInt32(evt, 84) == escape) return null;
                        if (type != ButtonPress) continue;
                        if (Marshal.ReadInt32(evt, 84) != 1) return null;
                        IntPtr image = XGetImage(display, root, Marshal.ReadInt32(evt, 72), Marshal.ReadInt32(evt, 76), 1, 1, new UIntPtr(ulong.MaxValue), ZPixmap);
                        if (image == IntPtr.Zero) return null;
                        try
                        {
                            // The image's red, green and blue masks sit at 56, 64 and 72.
                            return FromPixel((ulong)XGetPixel(image, 0, 0), (ulong)Marshal.ReadInt64(image, 56), (ulong)Marshal.ReadInt64(image, 64), (ulong)Marshal.ReadInt64(image, 72));
                        }
                        finally { XDestroyImage(image); }
                    }
                }
                finally
                {
                    XUngrabKeyboard(display, IntPtr.Zero);
                    XUngrabPointer(display, IntPtr.Zero);
                    if (cursor != IntPtr.Zero) XFreeCursor(display, cursor);
                    XCloseDisplay(display);
                    Marshal.FreeHGlobal(evt);
                }
            }
        }
    }

    /// <summary>The color picker's wide eyedropper button: its face takes the hover fill, its icon keeps the accent.</summary>
    internal static class EyedropperLook
    {
        internal static ControlTemplate Template(IBrush hover) => new(typeof(Button)) { Make = owner =>
        {
            var shown = new ContentPresenter { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            shown.Bind(ContentPresenter.ContentProperty, owner.GetObservable(ContentControl.ContentProperty));
            var face = new Border { CornerRadius = new(4), Child = shown };
            face.Bind(Border.BorderBrushProperty, owner.GetObservable(TemplatedControl.BorderBrushProperty));
            face.Bind(Border.BorderThicknessProperty, owner.GetObservable(TemplatedControl.BorderThicknessProperty));
            void Paint() => face.Background = owner.IsPointerOver ? hover : owner.Background;
            owner.PointerEntered += (_, _) => Paint(); owner.PointerExited += (_, _) => Paint();
            Paint();
            return face;
        } };
    }
}
