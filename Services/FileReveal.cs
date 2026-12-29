#if NET48
using System.Diagnostics;
#endif

namespace KillerNotes.Services
{
    /// <summary>
    /// Shows a folder, or a file picked out in its folder, in the system's file manager: Explorer on Windows, and on Linux
    /// the desktop's own (Linux/Kit/FolderView.cs). Best effort: nothing is said when there is none.
    /// </summary>
    internal static class FileReveal
    {
#if NET48
        internal static void Folder(string folder) => Explorer("\"" + folder + "\"");
        internal static void Item(string file) => Explorer("/select,\"" + file + "\"");

        private static void Explorer(string arguments)
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", arguments) { UseShellExecute = true })?.Dispose(); }
            catch { }
        }
#else
        internal static void Folder(string folder) => _ = KillerFamily.Shell.FolderView.Show(folder);
        internal static void Item(string file) => _ = KillerFamily.Shell.FolderView.Show(file);
#endif
    }
}
