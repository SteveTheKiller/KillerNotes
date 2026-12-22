using System;
using System.Diagnostics;
using System.IO;

namespace KillerNotes.Services
{
    /// <summary>
    /// Shows a folder, or a file picked out in its folder, in the system's file manager: Explorer on Windows; on Linux the
    /// desktop's own, through the freedesktop FileManager1 call that Files, Dolphin, Nemo and Thunar answer, or xdg-open
    /// on the folder where nothing answers it.
    /// </summary>
    internal static class FileReveal
    {
        /// <summary>Starts a program. Tests stand in for it, as nothing outside the app may open from one.</summary>
        internal static Func<ProcessStartInfo, bool> Start = info =>
        {
            using var process = Process.Start(info);
            if (process is null) return false;
            if (info.UseShellExecute) return true;
            // A file manager call that nothing answers fails at once; a running one returns at once too.
            return !process.WaitForExit(3000) || process.ExitCode == 0;
        };

        internal static void Folder(string folder)
        {
#if NET48
            Try(new ProcessStartInfo("explorer.exe", Quote(folder)) { UseShellExecute = true });
#else
            var open = new ProcessStartInfo("xdg-open") { UseShellExecute = false };
            open.ArgumentList.Add(folder);
            Try(open);
#endif
        }

        internal static void Item(string file)
        {
#if NET48
            Try(new ProcessStartInfo("explorer.exe", "/select," + Quote(file)) { UseShellExecute = true });
#else
            // To dbus-send a comma ends one item of the array, so a name's own is written as its code.
            string uri = new Uri(Path.GetFullPath(file)).AbsoluteUri.Replace(",", "%2C");
            var show = new ProcessStartInfo("dbus-send") { UseShellExecute = false };
            foreach (string a in new[] { "--session", "--print-reply", "--dest=org.freedesktop.FileManager1", "--type=method_call",
                "/org/freedesktop/FileManager1", "org.freedesktop.FileManager1.ShowItems", "array:string:" + uri, "string:" })
                show.ArgumentList.Add(a);
            if (!Try(show)) Folder(Path.GetDirectoryName(file) ?? file);
#endif
        }

        private static string Quote(string path) => "\"" + path + "\"";

        private static bool Try(ProcessStartInfo info)
        {
            try { return Start(info); }
            catch { return false; }   // no such program: best effort, as before
        }
    }
}
