using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using KillerNotes.Models;
using Microsoft.Win32.SafeHandles;

namespace KillerNotes.Services
{
    /// <summary>Gives the engine (Engine\KillerNotes.Engine.csproj) what only this app has: the
    /// registry settings, the native libraries it unpacks from its exe, and the Windows calls
    /// behind backup names. Runs when this assembly loads, so the window, the command line and
    /// the silent installer are all covered.</summary>
    internal static class EngineWiring
    {
        [ModuleInitializer]
        internal static void Connect()
        {
            EngineHost.GetSetting = App.GetSetting;
            EngineHost.SetSetting = App.SetSetting;
            EngineHost.RemoveSetting = App.RemoveSetting;
            EngineHost.LoadDatabaseLibrary = SqlCipherBootstrap.EnsureLoaded;
            EngineHost.LoadFlac = () => { AudioNativeBootstrap.EnsureLoaded(); return AudioNativeBootstrap.FlacAvailable; };
            EngineHost.ReadInk = SketchModel.FromIsf;
            EngineHost.RealPath = FinalPath;
            EngineHost.MachineId = () =>
                Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid", null) as string;
        }

        private static string FinalPath(string path)
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var resolved = new StringBuilder(32768);
            uint count = GetFinalPathNameByHandle(file.SafeFileHandle, resolved, (uint)resolved.Capacity, 0);
            if (count == 0 || count >= resolved.Capacity) throw new IOException("Cannot identify backup source.");
            return resolved.ToString();
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle file, StringBuilder path, uint length, uint flags);
    }
}
