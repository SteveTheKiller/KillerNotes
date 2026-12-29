using System.Runtime.InteropServices;
using Avalonia.Input;
using Avalonia.Interactivity;
using Tmds.DBus.Protocol;
using KillerNotes.Services;

namespace KillerFamily.Security;

/// <summary>How long the computer has been idle, for an idle lock, as Windows counts it: input anywhere counts. The
/// desktop is asked every few seconds, by GNOME's idle monitor, the Wayland idle protocol (KDE and others) or X11's
/// screen saver extension. A desktop that answers none of them leaves the time since input in the app.
/// org.freedesktop.ScreenSaver isn't asked: KDE answers it in milliseconds where the interface says seconds, and not at
/// all on Wayland.</summary>
internal static class IdleClock
{
    private static readonly System.Diagnostics.Stopwatch Since = System.Diagnostics.Stopwatch.StartNew();
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Longest = TimeSpan.FromMinutes(5);

    // The desktop's last answer, and when it came. One object, swapped whole, so the UI thread never reads half of one.
    private sealed record Answer(TimeSpan Idle, System.Diagnostics.Stopwatch Age);
    private static volatile Answer? _desktop;
    private static bool _asking;

    // These clocks and the desktop's stand still while the computer sleeps, so that time is counted apart.
    private static readonly SleepClock Sleep = new(() => Clock(7), () => Clock(1));   // CLOCK_BOOTTIME, CLOCK_MONOTONIC

    /// <summary>The first reading after the computer wakes includes the time it slept, so a long sleep locks even when
    /// the key that woke it has already started the clocks again. Only the lock's own timer may read this.</summary>
    internal static TimeSpan Elapsed
    {
        get
        {
            var desktop = _desktop is { } d && d.Age.Elapsed < Every * 3 ? d.Idle + d.Age.Elapsed : (TimeSpan?)null;
            return Of(Since.Elapsed, desktop) + Sleep.Take();
        }
    }

    /// <summary>The idle time from the app's own clock and the desktop's, which is null when it can't say. Input in the app
    /// is input on the computer, so the shorter one is right.</summary>
    internal static TimeSpan Of(TimeSpan app, TimeSpan? desktop) => desktop is { } d && d < app ? d : app;

    /// <summary>Called once at startup. Handled input counts too. Without <paramref name="desktop"/> only input in the app
    /// counts.</summary>
    internal static void Watch(bool desktop = true)
    {
        InputElement.KeyDownEvent.AddClassHandler<Avalonia.Controls.TopLevel>((_, _) => Since.Restart(), RoutingStrategies.Tunnel, true);
        InputElement.PointerPressedEvent.AddClassHandler<Avalonia.Controls.TopLevel>((_, _) => Since.Restart(), RoutingStrategies.Tunnel, true);
        InputElement.PointerMovedEvent.AddClassHandler<Avalonia.Controls.TopLevel>((_, _) => Since.Restart(), RoutingStrategies.Tunnel, true);
        InputElement.PointerWheelChangedEvent.AddClassHandler<Avalonia.Controls.TopLevel>((_, _) => Since.Restart(), RoutingStrategies.Tunnel, true);
        if (_asking || !desktop) return;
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
        catch { bus = null; }   // no session bus: X11 alone, or the app's own clock
        string? wayland = WaylandIdle.Socket();
        bool x11 = string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"));
        // The bus is connected once; if it restarts, its sources go quiet and X11 or the app's own clock is used.
        var sources = new List<Func<Task<TimeSpan?>>>();
        if (bus != null)
        {
            sources.Add(() => Call(bus, "org.gnome.Mutter.IdleMonitor", "/org/gnome/Mutter/IdleMonitor/Core", "GetIdletime",
                static (m, _) => (TimeSpan?)TimeSpan.FromMilliseconds(m.GetBodyReader().ReadUInt64())));
        }
        if (wayland != null)
        {
            var idle = new WaylandIdle(Every);
            _ = idle.Listen(wayland);
            sources.Add(() => Task.FromResult(idle.Idle));
        }
        if (x11) sources.Add(() => Task.FromResult(X11Idle()));
        await Poll(sources, Heard, wait => Task.Delay(wait), CancellationToken.None);
    }

    /// <summary>What a round of asking heard. A round that heard nothing keeps the last answer, which Elapsed stops
    /// trusting once it is three rounds old, so one dropped call can't hand the lock the app's own clock while the
    /// person works in another program.</summary>
    internal static void Heard(TimeSpan? idle)
    {
        if (idle is { } found) _desktop = new Answer(found, System.Diagnostics.Stopwatch.StartNew());
    }

    /// <summary>
    /// Asks the sources in order every round, and the first that answers counts. None is ever given up on: at login the
    /// desktop's idle monitor can come up after the app. A round that hears nothing reports null and waits twice as
    /// long as the last, up to five minutes; an answer brings back the ten-second pace.
    /// </summary>
    internal static async Task Poll(IReadOnlyList<Func<Task<TimeSpan?>>> sources, Action<TimeSpan?> report, Func<TimeSpan, Task> wait, CancellationToken stop)
    {
        var pause = Every;
        bool silent = false;
        while (!stop.IsCancellationRequested)
        {
            TimeSpan? idle = null;
            foreach (var source in sources)
            {
                try { idle = await source(); } catch { }
                if (idle != null) break;
            }
            report(idle);
            pause = idle != null || !silent ? Every : TimeSpan.FromTicks(Math.Min(pause.Ticks * 2, Longest.Ticks));
            silent = idle == null;
            await wait(pause);
        }
    }

    private static Task<TimeSpan?> Call(DBusConnection bus, string service, string path, string member, MessageValueReader<TimeSpan?> read)
    {
        using var w = bus.GetMessageWriter();
        w.WriteMethodCallHeader(service, path, service, member, null, MessageFlags.None);
        return bus.CallMethodAsync(w.CreateMessage(), read, null);
    }

    /// <summary>The idle time in an XScreenSaverInfo record: window, state, kind and til_or_since come first. Window,
    /// til_or_since and idle are C longs, as wide as <paramref name="word"/>.</summary>
    internal static TimeSpan FromScreenSaverInfo(ReadOnlySpan<byte> record, int word)
    {
        int at = word * 2 + 8;
        return TimeSpan.FromMilliseconds(word == 8 ? BitConverter.ToUInt64(record[at..(at + 8)]) : BitConverter.ToUInt32(record[at..(at + 4)]));
    }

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
            return FromScreenSaverInfo(record, IntPtr.Size);
        }
        catch (DllNotFoundException) { return null; }   // no libXss
        catch (EntryPointNotFoundException) { return null; }
        finally
        {
            if (info != IntPtr.Zero) XFree(info);
            if (display != IntPtr.Zero) XCloseDisplay(display);
        }
    }

    private static TimeSpan Clock(int which) =>
        OperatingSystem.IsLinux() && clock_gettime(which, out var now) == 0 ? new TimeSpan(now.Seconds * TimeSpan.TicksPerSecond + now.Nanoseconds / 100) : TimeSpan.Zero;

    private struct Timespec { public nint Seconds, Nanoseconds; }
    [DllImport("libc.so.6")] private static extern int clock_gettime(int clock, out Timespec now);
    [DllImport("libX11.so.6")] private static extern IntPtr XOpenDisplay(IntPtr name);
    [DllImport("libX11.so.6")] private static extern int XCloseDisplay(IntPtr display);
    [DllImport("libX11.so.6")] private static extern IntPtr XDefaultRootWindow(IntPtr display);
    [DllImport("libX11.so.6")] private static extern int XFree(IntPtr data);
    [DllImport("libXss.so.1")] private static extern IntPtr XScreenSaverAllocInfo();
    [DllImport("libXss.so.1")] private static extern int XScreenSaverQueryInfo(IntPtr display, IntPtr drawable, IntPtr info);
}
