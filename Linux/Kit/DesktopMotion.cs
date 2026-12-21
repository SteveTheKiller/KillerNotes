using Avalonia.Threading;
using Tmds.DBus.Protocol;

namespace KillerFamily.Accessibility;

/// <summary>
/// Whether the desktop has animations turned off, as GNOME (enable-animations) and KDE (AnimationDurationFactor 0) tell
/// apps through the desktop portal's settings. It stands in for Windows' animation effects switch, so motion that starts on
/// its own keeps still while this is on. It reads as off until the portal answers, and stays off where there is no portal.
/// </summary>
public static class DesktopMotion
{
    private const string Portal = "org.freedesktop.portal.Desktop", PortalPath = "/org/freedesktop/portal/desktop";
    private const string Settings = "org.freedesktop.portal.Settings";
    private const string Gnome = "org.gnome.desktop.interface", GnomeKey = "enable-animations";
    private const string Kde = "org.kde.kdeglobals.KDE", KdeKey = "AnimationDurationFactor";
    private static bool _watching;

    /// <summary>True while the desktop asks for less motion.</summary>
    public static bool Reduced { get; private set; }

    /// <summary>Asks the portal once and hears of every change after. Calling it again does nothing.</summary>
    public static void Watch()
    {
        if (_watching) return;
        _watching = true;
        _ = Task.Run(Listen);
    }

    private static async Task Listen()
    {
        try
        {
            if (DBusAddress.Session is not { } address) return;
            var bus = new DBusConnection(address);   // for as long as the app runs
            await bus.ConnectAsync();
            foreach (var group in new[] { Gnome, Kde })
                await bus.AddMatchAsync(
                    new MatchRule { Type = MessageType.Signal, Interface = Settings, Member = "SettingChanged", Path = PortalPath, Arg0 = group },
                    static (Message message, object? _) =>
                    {
                        var reader = message.GetBodyReader();
                        string group = reader.ReadString(), key = reader.ReadString();
                        return Says(group, key, reader.ReadVariantValue());
                    },
                    static (Notification<bool?> change) => { if (change.HasValue && change.Value is bool reduced) Dispatcher.UIThread.Post(() => Set(reduced)); },
                    emitOnCapturedContext: false);
            foreach (var (group, key) in new[] { (Gnome, GnomeKey), (Kde, KdeKey) })
            {
                bool? reduced = null;
                try { reduced = await bus.CallMethodAsync(Read(bus, "ReadOne", group, key), (Message message, object? _) => Says(group, key, message.GetBodyReader().ReadVariantValue())); }
                catch (DBusErrorReplyException)
                {
                    // Portals older than version 2 have only Read; a desktop without the key answers with an error too.
                    try { reduced = await bus.CallMethodAsync(Read(bus, "Read", group, key), (Message message, object? _) => Says(group, key, message.GetBodyReader().ReadVariantValue())); }
                    catch (DBusErrorReplyException) { }
                }
                if (reduced is bool found) { Dispatcher.UIThread.Post(() => Set(found)); break; }
            }
        }
        catch (Exception e) when (e is DBusExceptionBase or IOException or System.Net.Sockets.SocketException or InvalidOperationException)
        {
            System.Diagnostics.Trace.WriteLine(e.Message);
        }

        static MessageBuffer Read(DBusConnection bus, string method, string group, string key)
        {
            using var writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(Portal, PortalPath, Settings, method, "ss");
            writer.WriteString(group);
            writer.WriteString(key);
            return writer.CreateMessage();
        }
    }

    // GNOME says whether animations are on; KDE scales their length, and 0 is none.
    private static bool? Says(string group, string key, VariantValue value)
    {
        while (value.Type == VariantValueType.Variant) value = value.GetVariantValue();
        if (group == Gnome && key == GnomeKey && value.Type == VariantValueType.Bool) return !value.GetBool();
        if (group == Kde && key == KdeKey && value.Type == VariantValueType.Double) return value.GetDouble() == 0;
        return null;
    }

    private static void Set(bool reduced) => Reduced = reduced;
}
