using System.Text;
using Tmds.DBus.Protocol;

namespace KillerFamily.Shell;

/// <summary>
/// Shows a folder, or a file selected in its folder, in the desktop's own file manager, as Explorer does on Windows. It is asked
/// over the session bus, through the org.freedesktop.FileManager1 calls that Files, Dolphin, Nemo, Thunar and Caja answer.
/// Nothing here holds the window up: a file manager can take seconds to start.
/// </summary>
internal static class FolderView
{
    /// <summary>Asks the file manager. A test stands in for it, as nothing outside the app may open from one.</summary>
    internal static Func<string, string, Task<bool>> Ask = AskOnTheBus;
    /// <summary>Opens a folder with the desktop's own program for folders. A test stands in for it too.</summary>
    internal static Action<string> Open = folder =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose();

    /// <summary>Opens a folder, or the folder a file is in with the file selected. With no file manager on the bus, the
    /// desktop's own program for folders opens it without the selection. False when nothing here opens folders, and
    /// <paramref name="failed"/> then gets the reason, on a thread of its own.</summary>
    internal static Task<bool> Show(string path, Action<string>? failed = null) => Task.Run(async () =>
    {
        try
        {
            var (method, folder) = Request(path);
            if (await Ask(method, path).ConfigureAwait(false)) return true;
            Open(folder);
            return true;
        }
        catch (Exception ex) { failed?.Invoke(ex.Message); return false; }
    });

    /// <summary>The file manager's Properties of a file or folder. False with no file manager on the bus.</summary>
    internal static Task<bool> Properties(string path) => Task.Run(() => Ask("ShowItemProperties", path));

    /// <summary>What to ask the file manager for, and the folder to open when it isn't there.</summary>
    internal static (string Method, string Folder) Request(string path) =>
        Directory.Exists(path) ? ("ShowFolders", path) : ("ShowItems", Path.GetDirectoryName(Path.GetFullPath(path)) ?? "/");

    /// <summary>A path as the file manager takes it. Every byte outside the plain letters, digits and -._~/ is written as its code,
    /// so no name can be read as anything else.</summary>
    internal static string Uri(string path)
    {
        var uri = new StringBuilder("file://");
        foreach (byte b in Encoding.UTF8.GetBytes(Path.GetFullPath(path)))
            if (char.IsAsciiLetterOrDigit((char)b) || "-._~/".Contains((char)b)) uri.Append((char)b); else uri.Append($"%{b:X2}");
        return uri.ToString();
    }

    private static async Task<bool> AskOnTheBus(string method, string path)
    {
        try
        {
            await Send(method, Uri(path)).WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
            return true;
        }
        // One that has not answered yet is still starting and has the request. One that is not there answers with an error at once.
        catch (TimeoutException) { return true; }
        catch { return false; }
    }

    private static async Task Send(string method, string uri)
    {
        var bus = DBusConnection.Session;
        await bus.ConnectAsync().ConfigureAwait(false);
        await bus.CallMethodAsync(Message(bus, method, uri)).ConfigureAwait(false);
    }

    private static MessageBuffer Message(DBusConnection bus, string method, string uri)
    {
        using var w = bus.GetMessageWriter();
        w.WriteMethodCallHeader("org.freedesktop.FileManager1", "/org/freedesktop/FileManager1", "org.freedesktop.FileManager1", method, "ass", MessageFlags.None);
        w.WriteArray(new[] { uri });
        w.WriteString("");
        return w.CreateMessage();
    }
}
