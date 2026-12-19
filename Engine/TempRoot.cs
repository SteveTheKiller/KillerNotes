namespace KillerNotes.Services
{
    /// <summary>Where decrypted copies stay for as long as they are needed: a shared recording, a note on its way
    /// out, a backup being checked.</summary>
    internal static class TempRoot
    {
        /// <summary>TEMP\KillerNotes on Windows, where TEMP is the user's own. On Linux /tmp belongs to everybody,
        /// so it is a folder in the user's cache there that nobody else can open.</summary>
        internal static string Folder
        {
            get
            {
#if !NETFRAMEWORK
                if (OperatingSystem.IsLinux())
                {
                    string? cache = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
                    if (string.IsNullOrEmpty(cache) || !Path.IsPathRooted(cache)) cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache");
                    string own = Path.Combine(cache, "KillerNotes", "temp");
                    const UnixFileMode Mine = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
                    Directory.CreateDirectory(own, Mine);
                    File.SetUnixFileMode(own, Mine);   // also when it was there already
                    return own;
                }
#endif
                return Path.Combine(Path.GetTempPath(), "KillerNotes");
            }
        }
    }
}
