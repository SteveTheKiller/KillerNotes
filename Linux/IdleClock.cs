using System.Runtime.InteropServices;
using Avalonia.Input;
using Avalonia.Interactivity;
using Tmds.DBus.Protocol;

namespace KillerNotes.Features.Security;

/// <summary>How long the computer has been idle, for the idle lock (AutoLock.cs), as Windows counts it: input anywhere
/// counts. The desktop is asked every few seconds, by GNOME's idle monitor, the freedesktop screen saver (KDE and others)
/// or X11's screen saver extension. A desktop that answers none of them leaves the time since input in KillerNotes.</summary>
internal static class IdleClock
{
    private static readonly System.Diagnostics.Stopwatch Since = System.Diagnostics.Stopwatch.StartNew();
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(10);

    // The desktop's last answer, and when it came.
    private static (TimeSpan Idle, System.Diagnostics.Stopwatch Age)? _desktop;
    private static bool _asking;

    internal static TimeSpan Elapsed
    {
        get
        {
            var desktop = _desktop is { } d && d.Age.Elapsed < Every * 3 ? d.Idle + d.Age.Elapsed : (TimeSpan?)null;
            return Of(Since.Elapsed, desktop);
        }
    }

    /// <summary>The idle time from KillerNotes' own clock and the desktop's, which is null when it can't say. Input in
    /// KillerNotes is input on the computer, so the shorter one is right.</summary>
    internal static TimeSpan Of(TimeSpan app, TimeSpan? desktop) => desktop is { } d && d < app ? d : app;

    /// <summary>Called once at startup. Handled input counts too.</summary>
    internal static void Watch()
    {
        InputElement.KeyDownEvent.AddClassHandler<Avalonia.Controls.TopLevel>((_, _) => Since.Restart(), RoutingStrategies.Tunnel, true);
        InputElement.PointerPressedEvent.AddClassHandler<Avalonia.Controls.TopLevel>((_, _) => Since.Restart(), RoutingStrategies.Tunnel, true);
        InputElement.PointerMovedEvent.AddClassHandler<Avalonia.Controls.TopLevel>((_, _) => Since.Restart(), RoutingStrategies.Tunnel, true);
        InputElement.PointerWheelChangedEvent.AddClassHandler<Avalonia.Controls.TopLevel>((_, _) => Since.Restart(), RoutingStrategies.Tunnel, true);
        if (_asking) return;
        _asking = true;
        _ = Task.Run(Ask);
    }

    private static async Task Ask()
    {
        DBusConnection? bus = null;
        try
        {
            bus = DBusConnection.Session;
            await bus.ConnectAsync();
        }
        catch { bus = null; }   // no session bus: X11 alone, or KillerNotes' own clock
        bool x11 = string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"));
        // The first source that answers is kept; one that fails once is not asked again.
        var sources = new List<Func<Task<TimeSpan?>>>();
        if (bus != null)
        {
            sources.Add(() => Call(bus, "org.gnome.Mutter.IdleMonitor", "/org/gnome/Mutter/IdleMonitor/Core", "GetIdletime",
                static (m, _) => (TimeSpan?)TimeSpan.FromMilliseconds(m.GetBodyReader().ReadUInt64())));
            sources.Add(() => Call(bus, "org.freedesktop.ScreenSaver", "/org/freedesktop/ScreenSaver", "GetSessionIdleTime",
                static (m, _) => (TimeSpan?)TimeSpan.FromSeconds(m.GetBodyReader().ReadUInt32())));
        }
        if (x11) sources.Add(() => Task.FromResult(X11Idle()));
        while (sources.Count > 0)
        {
            TimeSpan? idle = null;
            try { idle = await sources[0](); } catch { }
            if (idle is { } found) _desktop = (found, System.Diagnostics.Stopwatch.StartNew());
            else { sources.RemoveAt(0); continue; }
            await Task.Delay(Every);
        }
        _desktop = null;
    }

    private static Task<TimeSpan?> Call(DBusConnection bus, string service, string path, string member, MessageValueReader<TimeSpan?> read)
    {
        using var w = bus.GetMessageWriter();
        w.WriteMethodCallHeader(service, path, service, member, null, MessageFlags.None);
        return bus.CallMethodAsync(w.CreateMessage(), read, null);
    }

    /// <summary>The idle time in an XScreenSaverInfo record: window, state, kind and til_or_since come first.</summary>
    internal static TimeSpan FromScreenSaverInfo(ReadOnlySpan<byte> record) => TimeSpan.FromMilliseconds(BitConverter.ToUInt64(record[24..32]));

    private static TimeSpan? X11Idle()
    {
        IntPtr display = IntPtr.Zero, info = IntPtr.Zero;
        try
        {
            display = XOpenDisplay(IntPtr.Zero);
            if (display == IntPtr.Zero) return null;
            info = XScreenSaverAllocInfo();
            if (info == IntPtr.Zero || XScreenSaverQueryInfo(display, XDefaultRootWindow(display), info) == 0) return null;
            var record = new byte[32];
            Marshal.Copy(info, record, 0, record.Length);
            return FromScreenSaverInfo(record);
        }
        catch (DllNotFoundException) { return null; }   // no libXss
        catch (EntryPointNotFoundException) { return null; }
        finally
        {
            if (info != IntPtr.Zero) XFree(info);
            if (display != IntPtr.Zero) XCloseDisplay(display);
        }
    }

    [DllImport("libX11.so.6")] private static extern IntPtr XOpenDisplay(IntPtr name);
    [DllImport("libX11.so.6")] private static extern int XCloseDisplay(IntPtr display);
    [DllImport("libX11.so.6")] private static extern IntPtr XDefaultRootWindow(IntPtr display);
    [DllImport("libX11.so.6")] private static extern int XFree(IntPtr data);
    [DllImport("libXss.so.1")] private static extern IntPtr XScreenSaverAllocInfo();
    [DllImport("libXss.so.1")] private static extern int XScreenSaverQueryInfo(IntPtr display, IntPtr drawable, IntPtr info);
}
