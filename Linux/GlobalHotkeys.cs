using System.Runtime.InteropServices;
using Tmds.DBus.Protocol;

namespace KillerNotes;

/// <summary>One global shortcut: its id, what the desktop's own dialog calls it, and its keys in RegisterHotKey's terms
/// (Services/QuickCapture.cs parses them). The id names its key too: GNOME keeps the first key an id was given and
/// ignores a later choice, so another key has to be another id, which it asks about once.</summary>
internal sealed record GlobalHotkey(string Id, string Description, uint Modifiers, uint Key);

/// <summary>
/// The global shortcuts on X11: each key is grabbed on the root window, so the server hands it to KillerNotes whichever
/// window has the focus, as RegisterHotKey does on Windows. One thread owns the connection, the grabs and their events.
/// A key another program grabbed already is reported back as taken. The same way KillerShot does it.
/// </summary>
internal sealed unsafe class X11Hotkeys : IDisposable
{
    private const string Lib = "libX11.so.6";
    private const int KeyPress = 2, KeyRelease = 3, GrabModeAsync = 1, BadAccess = 10;
    private const uint ShiftMask = 1, LockMask = 2, ControlMask = 4, Mod1Mask = 8, Mod2Mask = 16, Mod4Mask = 64;

    [DllImport(Lib)] private static extern IntPtr XOpenDisplay(IntPtr name);
    [DllImport(Lib)] private static extern int XCloseDisplay(IntPtr d);
    [DllImport(Lib)] private static extern nuint XDefaultRootWindow(IntPtr d);
    [DllImport(Lib)] private static extern byte XKeysymToKeycode(IntPtr d, nuint keysym);
    [DllImport(Lib)] private static extern int XGrabKey(IntPtr d, int keycode, uint modifiers, nuint window, int ownerEvents, int pointerMode, int keyboardMode);
    [DllImport(Lib)] private static extern int XUngrabKey(IntPtr d, int keycode, uint modifiers, nuint window);
    [DllImport(Lib)] private static extern int XSync(IntPtr d, int discard);
    [DllImport(Lib)] private static extern int XPending(IntPtr d);
    [DllImport(Lib)] private static extern int XNextEvent(IntPtr d, byte* xevent);
    [DllImport(Lib)] private static extern int XConnectionNumber(IntPtr d);
    [DllImport(Lib)] private static extern IntPtr XSetErrorHandler(IntPtr handler);
    [DllImport("libc", SetLastError = true)] private static extern int poll(PollFd* fds, nuint count, int timeout);

    [StructLayout(LayoutKind.Sequential)]
    private struct PollFd { public int Fd; public short Events, Revents; }

    private static readonly Lock HandlerGate = new();
    private static volatile int _lastError;

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static int RecordError(IntPtr display, IntPtr error)
    {
        _lastError = *((byte*)error + 32);   // XErrorEvent.error_code
        return 0;
    }

    private readonly Thread _thread;
    private volatile bool _stop;
    private readonly TaskCompletionSource<IReadOnlyList<string>> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The ids the server refused.</summary>
    internal IReadOnlyList<string> Taken { get; }

    /// <summary>Grabs every key and returns once the server has answered. <paramref name="pressed"/> runs on the grab's thread.</summary>
    internal X11Hotkeys(IReadOnlyList<GlobalHotkey> keys, Action<string> pressed)
    {
        _thread = new Thread(() => Run(keys, pressed)) { IsBackground = true, Name = "X11 shortcuts" };
        _thread.Start();
        Taken = _answer.Task.Wait(TimeSpan.FromSeconds(5)) ? _answer.Task.Result : [.. keys.Select(k => k.Id)];
    }

    private void Run(IReadOnlyList<GlobalHotkey> keys, Action<string> pressed)
    {
        IntPtr d = XOpenDisplay(IntPtr.Zero);
        if (d == IntPtr.Zero) { _answer.TrySetResult([.. keys.Select(k => k.Id)]); return; }
        nuint root = XDefaultRootWindow(d);
        var grabbed = new Dictionary<(int Code, uint Mods), string>();
        var taken = new List<string>();
        // Num Lock and Caps Lock are modifiers to X, so each key is grabbed with them on and off.
        uint[] locks = [0, LockMask, Mod2Mask, LockMask | Mod2Mask];
        lock (HandlerGate)
        {
            IntPtr previous = XSetErrorHandler((IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int>)&RecordError);
            foreach (var key in keys)
            {
                int code = key.Key is >= 'A' and <= 'Z' ? XKeysymToKeycode(d, key.Key + ('a' - 'A')) : 0;
                uint mods = Modifiers(key.Modifiers);
                if (code == 0) { taken.Add(key.Id); continue; }
                _lastError = 0;
                foreach (uint extra in locks) XGrabKey(d, code, mods | extra, root, 0, GrabModeAsync, GrabModeAsync);
                XSync(d, 0);
                if (_lastError == BadAccess)
                {
                    foreach (uint extra in locks) XUngrabKey(d, code, mods | extra, root);
                    taken.Add(key.Id);
                }
                else grabbed[(code, mods)] = key.Id;
            }
            XSync(d, 0);
            XSetErrorHandler(previous);
        }
        _answer.TrySetResult(taken);

        var fd = new PollFd { Fd = XConnectionNumber(d), Events = 1 };
        var xevent = stackalloc byte[192];
        var held = new HashSet<int>();
        while (!_stop)
        {
            while (!_stop && XPending(d) > 0)
            {
                XNextEvent(d, xevent);
                int type = *(int*)xevent;
                int code = (int)*(uint*)(xevent + 84);
                uint state = *(uint*)(xevent + 80) & (ShiftMask | ControlMask | Mod1Mask | Mod4Mask);
                if (type == KeyRelease) held.Remove(code);
                // A held key repeats as more presses; only the first one counts, as MOD_NOREPEAT does.
                else if (type == KeyPress && held.Add(code) && grabbed.TryGetValue((code, state), out string? id)) pressed(id);
            }
            poll(&fd, 1, 200);
        }
        foreach (var (code, mods) in grabbed.Keys)
            foreach (uint extra in locks) XUngrabKey(d, code, mods | extra, root);
        XSync(d, 0);
        XCloseDisplay(d);
    }

    private static uint Modifiers(uint windows) =>
        ((windows & 0x0001) != 0 ? Mod1Mask : 0) | ((windows & 0x0002) != 0 ? ControlMask : 0)
        | ((windows & 0x0004) != 0 ? ShiftMask : 0) | ((windows & 0x0008) != 0 ? Mod4Mask : 0);

    public void Dispose()
    {
        _stop = true;
        _thread.Join(TimeSpan.FromSeconds(1));
    }
}

/// <summary>
/// The global shortcuts on Wayland, where only the desktop may listen to keys, through its GlobalShortcuts portal.
/// KillerNotes proposes its keys, the desktop asks once and may give others, and each press comes back as a signal.
/// The session lasts as long as this object's own bus connection. The same way KillerShot does it.
/// </summary>
internal sealed class PortalHotkeys : IDisposable
{
    internal enum Answer { Bound, Declined, Unavailable }

    /// <summary>Also the desktop file's name, which is how the portal knows an app.</summary>
    internal const string AppId = "net.thekiller.KillerNotes";
    private const string Portal = "org.freedesktop.portal.Desktop", Root = "/org/freedesktop/portal/desktop";
    private const string Interface = "org.freedesktop.portal.GlobalShortcuts";
    private readonly DBusConnection _bus;
    private IDisposable? _watch;

    /// <summary>The keys the desktop gave each id, as KillerNotes writes them. Empty when it gave none.</summary>
    internal IReadOnlyDictionary<string, string> Keys { get; private set; } = new Dictionary<string, string>();

    private PortalHotkeys(DBusConnection bus) => _bus = bus;

    /// <summary><paramref name="pressed"/> runs on the bus's thread. <paramref name="command"/> starts this copy, for
    /// the desktop file an app run from a folder has to write itself.</summary>
    internal static async Task<(Answer, PortalHotkeys?)> Bind(IReadOnlyList<GlobalHotkey> keys, string command, Action<string> pressed)
    {
        DBusConnection? bus = null;
        try
        {
            bus = new DBusConnection(DBusAddress.Session ?? throw new InvalidOperationException("No session bus."));
            await bus.ConnectAsync().ConfigureAwait(false);
            EnsureDesktopFile(command);
            try { await bus.CallMethodAsync(Register(bus)).WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false); }   // a portal that hangs is no portal
            catch (DBusErrorReplyException) { }   // a portal from before the host registry (1.19), or one that knows the app already

            string token = Token();
            var (code, results) = await Request(bus, token, CreateSession(bus, token), TimeSpan.FromSeconds(30)).ConfigureAwait(false);
            string session = code == 0 && results.TryGetValue("session_handle", out var handle) ? Text(handle) : "";
            if (session.Length == 0) return (Answer.Unavailable, null);

            var bound = new PortalHotkeys(bus);
            // Listening starts before the keys are bound, and to the portal alone: any program on the bus can send a signal.
            bound._watch = await bus.AddMatchAsync(
                new MatchRule { Type = MessageType.Signal, Sender = Portal, Path = Root, Interface = Interface, Member = "Activated" },
                static (m, _) => { var r = m.GetBodyReader(); return (r.ReadObjectPathAsString(), r.ReadString()); },
                (Exception? lost, (string Session, string Id) press, object? _, object? _) => { if (lost == null && press.Session == session) pressed(press.Id); },
                null, null, false, ObserverFlags.None).ConfigureAwait(false);

            token = Token();
            // The desktop's dialog waits on the person, so it gets time.
            (code, results) = await Request(bus, token, BindShortcuts(bus, session, token, keys), TimeSpan.FromMinutes(5)).ConfigureAwait(false);
            if (code != 0) return (Answer.Declined, null);   // Cancel is 1 in the portal's own words and 2 from GNOME
            bound.Keys = ReadKeys(results);
            bus = null;   // the session owns it now
            return (Answer.Bound, bound);
        }
        catch (Exception error) when (error is InvalidOperationException or TimeoutException or DBusErrorReplyException or DBusConnectionException or IOException)
        {
            Console.Error.WriteLine("KillerNotes: no global shortcuts from the desktop: " + error.Message);
            return (Answer.Unavailable, null);
        }
        finally { bus?.Dispose(); }
    }

    private static string Token() => "killernotes" + Guid.NewGuid().ToString("N");

    /// <summary>The portal answers through a signal on an object named from the caller and its token, so the signal is
    /// watched before the call goes out. Any code but 0 is a no.</summary>
    private static async Task<(uint Code, Dictionary<string, VariantValue> Results)> Request(DBusConnection bus, string token, MessageBuffer call, TimeSpan wait)
    {
        string sender = (bus.UniqueName ?? throw new InvalidOperationException("The session bus gave no name.")).TrimStart(':').Replace('.', '_');
        var done = new TaskCompletionSource<(uint, Dictionary<string, VariantValue>)>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watch = await bus.AddMatchAsync(
            new MatchRule { Type = MessageType.Signal, Sender = Portal, Path = $"{Root}/request/{sender}/{token}", Interface = "org.freedesktop.portal.Request", Member = "Response" },
            static (m, _) => { var r = m.GetBodyReader(); return (r.ReadUInt32(), r.ReadDictionaryOfStringToVariantValue()); },
            (Exception? lost, (uint, Dictionary<string, VariantValue>) answer, object? _, object? _) => { if (lost != null) done.TrySetException(lost); else done.TrySetResult(answer); },
            null, null, false, ObserverFlags.None).ConfigureAwait(false);
        await bus.CallMethodAsync(call).WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false);
        return await done.Task.WaitAsync(wait).ConfigureAwait(false);
    }

    private static Dictionary<string, string> ReadKeys(Dictionary<string, VariantValue> results)
    {
        var keys = new Dictionary<string, string>();
        if (!results.TryGetValue("shortcuts", out var list) || list.Type != VariantValueType.Array) return keys;
        for (int i = 0; i < list.Count; i++)
        {
            var item = list.GetItem(i);
            if (item.Type != VariantValueType.Struct || item.Count < 2) continue;
            var about = item.GetItem(1);
            string shown = "";
            for (int p = 0; p < about.Count; p++)
            {
                var entry = about.GetDictionaryEntry(p);
                if (entry.Key.GetString() == "trigger_description") shown = Readable(Text(entry.Value));
            }
            keys[Text(item.GetItem(0))] = shown;
        }
        return keys;
    }

    /// <summary>GNOME says "Press &lt;Alt&gt;&lt;Super&gt;n" where KillerNotes says Super+Alt+N. Anything else stays as the desktop wrote it.</summary>
    internal static string Readable(string description)
    {
        string text = description.Trim();
        var match = System.Text.RegularExpressions.Regex.Match(text, @"^(?:\S+\s+)?((?:<\w+>)+)([^<>\s]+)$");
        if (!match.Success) return text;
        string mods = match.Groups[1].Value.ToLowerInvariant(), key = match.Groups[2].Value;
        var parts = new List<string>();
        if (mods.Contains("<super>") || mods.Contains("<meta>")) parts.Add("Super");
        if (mods.Contains("<control>") || mods.Contains("<ctrl>") || mods.Contains("<primary>")) parts.Add("Ctrl");
        if (mods.Contains("<alt>")) parts.Add("Alt");
        if (mods.Contains("<shift>")) parts.Add("Shift");
        parts.Add(key.Length == 1 ? key.ToUpperInvariant() : key);
        return string.Join("+", parts);
    }

    /// <summary>Keys in the freedesktop shortcut syntax, such as LOGO+ALT+n.</summary>
    private static string Trigger(GlobalHotkey key) =>
        ((key.Modifiers & 0x0008) != 0 ? "LOGO+" : "") + ((key.Modifiers & 0x0002) != 0 ? "CTRL+" : "") + ((key.Modifiers & 0x0001) != 0 ? "ALT+" : "")
        + ((key.Modifiers & 0x0004) != 0 ? "SHIFT+" : "") + char.ToLowerInvariant((char)key.Key);

    private static string Text(VariantValue value) => value.Type switch
    {
        VariantValueType.String => value.GetString(),
        VariantValueType.ObjectPath => value.GetObjectPathAsString(),
        _ => "",
    };

    private static MessageBuffer Register(DBusConnection bus)
    {
        using var w = bus.GetMessageWriter();
        w.WriteMethodCallHeader(Portal, Root, "org.freedesktop.host.portal.Registry", "Register", "sa{sv}", MessageFlags.None);
        w.WriteString(AppId);
        w.WriteDictionary(new Dictionary<string, VariantValue>());
        return w.CreateMessage();
    }

    private static MessageBuffer CreateSession(DBusConnection bus, string token)
    {
        using var w = bus.GetMessageWriter();
        w.WriteMethodCallHeader(Portal, Root, Interface, "CreateSession", "a{sv}", MessageFlags.None);
        w.WriteDictionary(new Dictionary<string, VariantValue> { ["handle_token"] = token, ["session_handle_token"] = Token() });
        return w.CreateMessage();
    }

    private static MessageBuffer BindShortcuts(DBusConnection bus, string session, string token, IReadOnlyList<GlobalHotkey> keys)
    {
        var w = bus.GetMessageWriter();
        try
        {
            w.WriteMethodCallHeader(Portal, Root, Interface, "BindShortcuts", "oa(sa{sv})sa{sv}", MessageFlags.None);
            w.WriteObjectPath(session);
            var list = w.WriteArrayStart(DBusType.Struct);
            foreach (var key in keys)
            {
                w.WriteStructureStart();
                w.WriteString(key.Id);
                w.WriteDictionary(new Dictionary<string, VariantValue> { ["description"] = key.Description, ["preferred_trigger"] = Trigger(key) });
            }
            w.WriteArrayEnd(list);
            w.WriteString("");   // the quick note has no window yet to ask over
            w.WriteDictionary(new Dictionary<string, VariantValue> { ["handle_token"] = token });
            return w.CreateMessage();
        }
        finally { w.Dispose(); }
    }

    /// <summary>The portal takes an app id only when a desktop file of that name is installed. A package brings one; a copy
    /// run from a folder writes its own, pointing at itself.</summary>
    private static void EnsureDesktopFile(string command)
    {
        string home = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } h ? h
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        EnsureDesktopFile(command, home, (Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } d ? d : "/usr/local/share:/usr/share")
            .Split(':', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>The account's own file wins over a package's, so one a folder copy wrote earlier is taken away once the
    /// package is there. It would hide the package's menu entry. One without NoDisplay was put there on purpose.</summary>
    internal static void EnsureDesktopFile(string command, string home, IEnumerable<string> system)
    {
        string name = AppId + ".desktop", own = Path.Combine(home, "applications", name);
        try
        {
            if (system.Any(folder => File.Exists(Path.Combine(folder, "applications", name))))
            {
                if (File.Exists(own) && File.ReadLines(own).Contains("NoDisplay=true")) File.Delete(own);
                return;
            }
            if (File.Exists(own)) return;
            Directory.CreateDirectory(Path.Combine(home, "applications"));
            File.WriteAllText(own,
                $"[Desktop Entry]\nType=Application\nName=KillerNotes\nExec=\"{command}\"\nIcon=killernotes\nCategories=Office;\nStartupWMClass=KillerNotes\nNoDisplay=true\n");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    public void Dispose()
    {
        _watch?.Dispose();
        _watch = null;
        _bus.Dispose();   // the portal ends the session with its connection
    }
}
