using Tmds.DBus.Protocol;

namespace KillerFamily.Shell;

/// <summary>
/// Closing the window can leave the app running when "Close to tray" is on. Desktops with a tray then show an icon
/// (the kit's KeptTrayIcon). Plain GNOME has no tray, so there the way back is opening the app again, which reaches
/// the running one. The Windows half is Shell/CloseToTray.cs; this one keeps its names, so the shared shell calls it
/// the same way.
/// </summary>
internal sealed partial class CloseToTray
{
    private const string Service = "org.freedesktop.Notifications", Root = "/org/freedesktop/Notifications";
    private Window _window = null!;
    private string _appName = "";
    private Func<string, string> _loc = null!;
    private Func<bool> _isEnabled = null!;
    private Func<bool>? _canExit, _keepIcon;
    private KeptTrayIcon _icon = null!;
    private bool _exiting;
    private WindowState _before;   // the window's state when it was last not minimized

    /// <summary>A row of the app's own in the tray menu. The desktop draws the menu, with the glyph as the row's picture and
    /// the keys as its shortcut.</summary>
    internal sealed record TrayItem(Func<string> Header, Action Run, string Glyph = "", Func<string?>? Keys = null);

    internal static CloseToTray Attach(Window window, string appName, Func<string, string> loc, Func<bool> isEnabled,
        Func<bool>? canExit = null, IReadOnlyList<TrayItem>? items = null, Func<bool>? keepIcon = null,
        Func<uint, bool>? notifyIcon = null, Func<string?>? openKeys = null, Func<Avalonia.Controls.Control>? brand = null)
    {
        var tray = new CloseToTray { _window = window, _appName = appName, _loc = loc, _isEnabled = isEnabled, _canExit = canExit, _keepIcon = keepIcon };
        void Remember() { if (window.WindowState != WindowState.Minimized) tray._before = window.WindowState; }
        Remember();
        window.PropertyChanged += (_, e) => { if (e.Property == Avalonia.Controls.Window.WindowStateProperty) Remember(); };
        tray._icon = new(appName, new Uri("avares://KillerNotes/Resources/kn-icon.png"), tray.ShowWindow, tray.Exit,
            [.. (items ?? []).Select(i => (i.Header, i.Run))], openKeys: openKeys, rowKeys: [.. (items ?? []).Select(i => i.Keys)],
            // The pictures of the Windows tray card's Open and Exit tiles.
            openGlyph: "\uE8A7", exitGlyph: "\uE7E8", rowGlyphs: [.. (items ?? []).Select(i => (Func<string?>)(() => i.Glyph))]);
        window.Opened += (_, _) => tray.RefreshIcon();
        window.Closed += (_, _) => tray._icon.Remove();
        return tray;
    }
    /// <summary>Whether the desktop shows tray icons: something owns the freedesktop tray's watcher on the session bus.
    /// Plain GNOME has none until the AppIndicator extension is on. Tests stand in for the bus.</summary>
    internal static Func<Task<bool>> HasTray = async () =>
    {
        try
        {
            var bus = DBusConnection.Session;
            await bus.ConnectAsync();
            return await bus.CallMethodAsync(Asking(bus), static (m, _) => m.GetBodyReader().ReadBool(), null);
        }
        catch { return true; }   // no bus to ask: say nothing rather than something wrong

        static MessageBuffer Asking(DBusConnection bus)
        {
            using var w = bus.GetMessageWriter();
            w.WriteMethodCallHeader("org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "NameHasOwner", "s", MessageFlags.None);
            w.WriteString("org.kde.StatusNotifierWatcher");
            return w.CreateMessage();
        }
    };

    internal static Avalonia.Controls.Control Brand(Avalonia.Controls.Control icon, string lead, string accent) => icon;

    /// <summary>Puts the window away instead of closing it when the setting is on. Call it first in OnClosing.
    /// Windows calls it HideInstead; the kit keeps that name as a stub for apps with no Linux tray.</summary>
    internal bool KeepRunning(System.ComponentModel.CancelEventArgs e)
    {
        if (_exiting || e.Cancel || !_isEnabled() || e is WindowClosingEventArgs { CloseReason: WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown }) return false;
        e.Cancel = true;
        if (AskingDialog() is { } dialog) { dialog.Activate(); return true; }
        _window.CloseWhatHangsOnIt();
        _window.Hide();
        ShowIcon();   // without a tray, opening the app again is the way back
        return true;
    }

    /// <summary>True while Exit closes the window. That close must not wait for a fade: the one after the fade is an
    /// ordinary one, which goes to the tray.</summary>
    internal bool Exiting => _exiting;

    internal void ShowWindow() => ShowWindow(KillerNotes.App.OnWayland);

    /// <summary>Wayland has no request for an app to bring back its own minimized window, and GNOME raises none that asks
    /// without the desktop's activation token. It never tells the app its window was minimized either: the window still
    /// reads Normal and is only no longer active. A window shown afresh comes up, so there one that isn't active is put
    /// away and shown again, as closing to the tray and opening it does. Its state is set first, while it is still shown,
    /// so a window that started minimized counts it as its first restore. An X11 desktop restores a minimized window itself
    /// when it is activated, with the size it had. Told "normal" first, it would drop the size and the maximizing.</summary>
    internal void ShowWindow(bool wayland)
    {
        bool away = !_window.IsVisible;
        bool minimized = !away && (_window.WindowState == WindowState.Minimized || (wayland && !_window.IsActive));
        if (away) _window.Show();
        if (_window.WindowState == WindowState.Minimized && (wayland || away)) _window.WindowState = _before;
        if (minimized && wayland && AskingDialog() == null)   // a waiting dialog would lose the window it belongs to
        {
            var state = _window.WindowState;   // a window shown afresh on Wayland comes up Normal
            _window.Hide();
            _window.Show();
            if (_window.WindowState != state) _window.WindowState = state;
        }
        (AskingDialog() ?? _window).Activate();
        if (_window.WindowState == WindowState.Minimized)   // a desktop can refuse, and then the app does it after all
            Avalonia.Threading.DispatcherTimer.RunOnce(() => { if (_window.IsVisible && _window.WindowState == WindowState.Minimized) _window.WindowState = _before; }, TimeSpan.FromSeconds(0.5));
        RefreshIcon();
    }

    /// <summary>Exit on the icon: the window comes back and closes the normal way, so it can still ask about unsaved or held edits.</summary>
    internal void Exit()
    {
        if (_canExit != null && !_canExit()) return;
        ShowWindow();
        if (AskingDialog() is { } dialog) { dialog.Activate(); return; }
        _exiting = true;
        _window.Close();
        _exiting = false;   // still here only when the close was called off
    }

    /// <summary>The icon comes when the window is first put away, or at once when "keep an icon" is on. It then stays until
    /// the window closes for good, because Ubuntu's tray keeps showing an icon that was taken back.</summary>
    internal void RefreshIcon()
    {
        if (_keepIcon?.Invoke() == true || !_window.IsVisible) ShowIcon();
    }

    private bool _hasIcon;
    private void ShowIcon() => _hasIcon = _icon.Show(string.Format(_loc("Str_Tray_Open"), _appName), _loc("Str_Tray_Exit"));

    /// <summary>The icon stays while the window is open, so its menu follows a language change there too.</summary>
    internal void Relabel() { if (_hasIcon) ShowIcon(); }

    /// <summary>A dialog waiting for an answer. A desktop can close the window behind it, which would put the dialog away unanswered.</summary>
    private Avalonia.Controls.Window? AskingDialog() => _window.OwnedWindows.LastOrDefault(w => w.IsVisible);

    // ---- Notifications ----

    private uint _shown;
    private bool _listening, _markup, _capable;
    private readonly SemaphoreSlim _sending = new(1, 1);

    /// <summary>Shows a desktop notification; clicking it brings the window back. A newer one takes the place of the last.</summary>
    internal bool Notify(string title, string text)
    {
        _ = Send(title, text);
        return true;
    }

    private async Task Send(string title, string text)
    {
        await _sending.WaitAsync();
        try
        {
            var bus = DBusConnection.Session;
            await bus.ConnectAsync();
            if (!_listening)
            {
                await bus.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Interface = Service, Path = Root, Member = "ActionInvoked" },
                    static (m, _) => m.GetBodyReader().ReadUInt32(),
                    (Notification<uint> told) => { if (told.HasValue && told.Value == _shown) Avalonia.Threading.Dispatcher.UIThread.Post(ShowWindow); }, false);
                _listening = true;
            }
            if (!_capable)
            {
                _markup = (await bus.CallMethodAsync(Capabilities(bus), static (m, _) => m.GetBodyReader().ReadArrayOfString(), null)).Contains("body-markup");
                _capable = true;
            }
            string body = _markup ? text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;") : text;
            _shown = await bus.CallMethodAsync(Message(bus, title, body), static (m, _) => m.GetBodyReader().ReadUInt32(), null);
        }
        catch { }   // no session bus or nothing showing notifications
        finally { _sending.Release(); }

        static MessageBuffer Capabilities(DBusConnection bus)
        {
            using var w = bus.GetMessageWriter();
            w.WriteMethodCallHeader(Service, Root, Service, "GetCapabilities", null, MessageFlags.None);
            return w.CreateMessage();
        }
    }

    private MessageBuffer Message(DBusConnection bus, string title, string body)
    {
        using var w = bus.GetMessageWriter();
        w.WriteMethodCallHeader(Service, Root, Service, "Notify", "susssasa{sv}i", MessageFlags.None);
        w.WriteString(_appName);
        w.WriteUInt32(_shown);
        w.WriteString("killernotes");
        w.WriteString(title);
        w.WriteString(body);
        w.WriteArray(new[] { "default", string.Format(_loc("Str_Tray_Open"), _appName) });
        w.WriteDictionary(new Dictionary<string, VariantValue> { ["desktop-entry"] = KillerNotes.PortalHotkeys.AppId });
        w.WriteInt32(-1);
        return w.CreateMessage();
    }
}
