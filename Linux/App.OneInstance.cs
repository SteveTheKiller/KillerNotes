using System.IO.Pipes;
using KillerNotes.Services;

namespace KillerNotes;

/// <summary>
/// One KillerNotes per account. The running one holds a locked file beside the settings, which the system lets go of
/// even after a crash, and listens on a socket only the same account can open. A second launch sends what it was
/// started with there and ends.
/// </summary>
public partial class App
{
    /// <summary>What the launcher entry's Exit starts the app with. It ends the running one, which a desktop without a tray has no icon for.</summary>
    internal const string Exit = "--exit";

    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), AppName);
    /// <summary>Names this account's sockets after its settings folder, so a second profile is a second KillerNotes.</summary>
    internal static string FolderId => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Folder)))[..16];
    private static string LaunchPipe => "KillerNotes-" + FolderId;

    private static FileStream? _running;

    /// <summary>False when another copy is running. The folder holds settings and, unless moved, the notes, so nobody
    /// but its owner may look inside: a new file gets the account's umask, which lets others read it on most systems.</summary>
    internal static bool Claim() => (_running = Claim(Folder)) != null;

    /// <summary>The lock on this settings folder, held until it is disposed. Null when another copy has it.</summary>
    internal static FileStream? Claim(string folder)
    {
        const UnixFileMode Mine = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        Directory.CreateDirectory(folder);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(folder, Mine);
        try { return new FileStream(Path.Combine(folder, "running.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { return null; }
    }

    /// <summary>Sends the running copy what this launch was for. It is escaped, since a Linux file name can hold a line
    /// break. The wait covers a copy that is still starting.</summary>
    internal static bool HandOver(string message, string? to = null)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", to ?? LaunchPipe, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(5000);
            using var write = new StreamWriter(pipe) { AutoFlush = true };
            write.WriteLine(Uri.EscapeDataString(message));
            return true;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException) { return false; }
    }

    private void StartLaunchPipeServer() => new Thread(() => RunLaunchPipeLoop(
        () => CreateOwnerOnlyPipe(LaunchPipe, PipeDirection.In),
        message => Avalonia.Threading.Dispatcher.UIThread.Post(() => OnForwardedLaunch(Uri.UnescapeDataString(message))),
        Thread.Sleep, CancellationToken.None))
    { IsBackground = true, Name = "KillerNotes second launches" }.Start();

    private void OnForwardedLaunch(string message)
    {
        if (this.MainWindow is not Shell.MainWindow window) return;
        if (message == Exit) { window.ExitForGood(); return; }
        if (message == QuickCapture.PipeMessage) { window.ShowQuickNote(); return; }
        if (DockList.From([message]) is { } action) { window.RunDockAction(action); return; }
        window.ShowFromTray();
        if (FileFrom([message]) is not { } file) return;
        PendingOpenFile = file;
        window.HandlePendingOpenFile();
    }
}
