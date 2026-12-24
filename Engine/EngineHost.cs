using KillerFamily.Sync;
using KillerNotes.Models;

namespace KillerNotes.Services
{
    /// <summary>
    /// What the engine needs from the app it runs in. Each host fills these in before it first
    /// touches NoteStore; the Windows app does it in Services/EngineWiring.cs. The starting values
    /// suit a host that has nothing to add: no stored settings, native libraries found beside the
    /// app by .NET itself, recordings kept as WAV.
    /// </summary>
    internal static class EngineHost
    {
        // The app's settings by name ("DataFolder", "ActiveDatabase", "DetectMarkdown", backups, trash).
        internal static Func<string, string?> GetSetting = _ => null;
        internal static Action<string, string> SetSetting = (_, _) => { };
        internal static Action<string> RemoveSetting = _ => { };

        /// <summary>Makes the SQLCipher library loadable. Runs once, before the first database opens.</summary>
        internal static Action LoadDatabaseLibrary = () => { };

        /// <summary>Makes libFLAC loadable and says whether it is.</summary>
        internal static Func<bool> LoadFlac = () => false;

        /// <summary>The strokes of a sketch saved in the old format, Windows ink. Reading it takes
        /// WPF, so elsewhere such a sketch lists no objects and its bytes stay as stored.</summary>
        internal static Func<byte[], List<SketchObject>> ReadInk = _ => [];

        /// <summary>An existing file's path with every link followed. Backups are grouped by it.</summary>
        internal static Func<string, string> RealPath = path =>
#if NETFRAMEWORK
            path;
#else
            File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName ?? path;
#endif

        /// <summary>A fixed id for this machine, or null when there is none to read.</summary>
        internal static Func<string?> MachineId = () =>
            File.Exists("/etc/machine-id") ? File.ReadAllText("/etc/machine-id").Trim() : null;

        /// <summary>Where this system keeps a device's keys for sync, and the ways that are turned on for the open
        /// notepad (SyncLoop.Open). As long as one of them is null, nothing syncs.</summary>
        internal static ISyncSecrets? SyncSecrets;
        internal static Func<SyncDoor, IEnumerable<ISyncPlace>>? SyncWays;
    }
}
