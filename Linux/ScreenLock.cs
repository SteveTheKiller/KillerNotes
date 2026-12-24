using Microsoft.Win32.SafeHandles;
using Tmds.DBus.Protocol;

namespace KillerNotes;

/// <summary>Says when the desktop locks its screen and when the computer is about to sleep, for Lock now's
/// "lock with the computer". Desktops announce a lock in one of two ways, so both are heard: their screen
/// saver's ActiveChanged on the user's bus, and the login manager's Lock for this session. Sleep comes from the login
/// manager's PrepareForSleep, and a delay inhibitor holds the sleep back until the notepad has locked.</summary>
internal static class ScreenLock
{
    private const string Login = "org.freedesktop.login1";
    private static bool _watching;
    private static SafeFileHandle? _sleepHold;

    /// <summary>Runs on the window's thread. One lock can arrive more than once.</summary>
    internal static event Action? Locked;

    /// <summary>Runs on the window's thread, before the computer sleeps.</summary>
    internal static event Action? Sleeping;

    /// <summary>The computer is awake again. Not on the window's thread.</summary>
    internal static event Action? Woke;

    internal static void Watch()
    {
        if (_watching) return;
        _watching = true;
        _ = Savers();
        _ = Session();
    }

    private static void Tell() => Avalonia.Threading.Dispatcher.UIThread.Post(() => Locked?.Invoke());

    private static async Task Savers()
    {
        try
        {
            var bus = DBusConnection.Session;
            await bus.ConnectAsync();
            foreach (string saver in new[] { "org.freedesktop.ScreenSaver", "org.gnome.ScreenSaver", "org.cinnamon.ScreenSaver", "org.mate.ScreenSaver", "org.xfce.ScreenSaver" })
                await bus.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Interface = saver, Member = "ActiveChanged" },
                    static (m, _) => m.GetBodyReader().ReadBool(),
                    static (Notification<bool> told) => { if (told.HasValue && told.Value) Tell(); }, false);
        }
        catch { }   // no session bus: only the idle time locks
    }

    private static async Task Session()
    {
        DBusConnection bus;
        try
        {
            bus = DBusConnection.System;
            await bus.ConnectAsync();
        }
        catch { return; }   // no login manager

        try
        {
            if (Environment.GetEnvironmentVariable("XDG_SESSION_ID") is { Length: > 0 } id)
            {
                string path = await bus.CallMethodAsync(Find(bus, id), static (m, _) => m.GetBodyReader().ReadObjectPathAsString(), null);
                await bus.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Sender = Login, Path = path, Interface = Login + ".Session", Member = "Lock" },
                    static (_, _) => true, static (Notification<bool> told) => { if (told.HasValue) Tell(); }, false);
            }
        }
        catch { }   // a session the login manager does not know

        try
        {
            await bus.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Sender = Login, Path = "/org/freedesktop/login1", Interface = Login + ".Manager", Member = "PrepareForSleep" },
                static (m, _) => m.GetBodyReader().ReadBool(),
                (Notification<bool> told) =>
                {
                    if (!told.HasValue) return;
                    if (told.Value) { _ = Sleep(bus); return; }
                    _ = HoldSleep(bus);
                    Woke?.Invoke();
                }, false);
            await HoldSleep(bus);
        }
        catch { }   // a login manager without sleep

        static MessageBuffer Find(DBusConnection bus, string id)
        {
            using var w = bus.GetMessageWriter();
            w.WriteMethodCallHeader(Login, "/org/freedesktop/login1", Login + ".Manager", "GetSession", "s", MessageFlags.None);
            w.WriteString(id);
            return w.CreateMessage();
        }
    }

    /// <summary>Takes a delay inhibitor, which the login manager waits on (a few seconds at most) before it sleeps.</summary>
    private static async Task HoldSleep(DBusConnection bus)
    {
        if (_sleepHold != null) return;
        try
        {
            _sleepHold = await bus.CallMethodAsync(Inhibit(bus), static (m, _) => m.GetBodyReader().ReadHandle<SafeFileHandle>(), null);
        }
        catch { }   // the computer sleeps without waiting; the screen lock that comes with it still locks

        static MessageBuffer Inhibit(DBusConnection bus)
        {
            using var w = bus.GetMessageWriter();
            w.WriteMethodCallHeader(Login, "/org/freedesktop/login1", Login + ".Manager", "Inhibit", "ssss", MessageFlags.None);
            w.WriteString("sleep");
            w.WriteString("KillerNotes");
            w.WriteString("Locking the notepad");
            w.WriteString("delay");
            return w.CreateMessage();
        }
    }

    /// <summary>Locks on the window's thread, then lets the sleep go ahead.</summary>
    private static async Task Sleep(DBusConnection bus)
    {
        try { await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => Sleeping?.Invoke()); }
        catch { }
        _sleepHold?.Dispose();
        _sleepHold = null;
        await Task.CompletedTask;
    }
}
