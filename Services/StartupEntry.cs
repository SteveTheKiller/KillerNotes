using System;
using System.IO;
using KillerFamily.Deployment;
using Microsoft.Win32;

namespace KillerNotes.Services
{
    /// <summary>"Start with Windows" has one entry in the account, under one name for every copy of the app. Two copies can be
    /// installed at once, for everyone and for one account, so an uninstall looks which one the entry starts.</summary>
    internal static class StartupEntry
    {
        /// <summary>Removes the entry when it starts the copy in this folder.</summary>
        internal static void RemoveFor(string directory)
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRegistration.RunKeyPath, writable: true);
            if (key?.GetValue(AppInfo.DisplayName) is string command && Starts(command, directory))
                key.DeleteValue(AppInfo.DisplayName, throwOnMissingValue: false);
        }

        /// <summary>Whether a command line starts a program that is directly in this folder.</summary>
        internal static bool Starts(string command, string directory)
        {
            command = command.Trim();
            int end = command.StartsWith("\"", StringComparison.Ordinal)
                ? command.IndexOf('"', 1)
                : command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) + 4;
            if (end <= 3) return false;   // no program in it
            try
            {
                string folder = Path.GetDirectoryName(Path.GetFullPath(command.Substring(0, end).Trim('"'))) ?? "";
                return string.Equals(folder.TrimEnd('\\'), Path.GetFullPath(directory).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException) { return false; }
        }
    }
}
