using System;
using System.IO;
using System.IO.Packaging;
using System.Runtime.CompilerServices;

namespace System.Runtime.CompilerServices
{
    /// <summary>net48 has no ModuleInitializerAttribute of its own; the compiler only needs the name.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class ModuleInitializerAttribute : Attribute { }
}

namespace KillerNotes.Tests
{
    /// <summary>
    /// ThemeManager builds pack:// URIs in its static initializer, and new Uri only understands
    /// that scheme once WPF has registered it. The app always has by then. In this process it
    /// depended on some earlier test having touched WPF, so the first test to reach ThemeManager
    /// could fail the type initializer for every test after it, depending on the order they ran.
    ///
    /// The engine has the same kind of need. NoteStore and its neighbors are in KillerNotes.Engine,
    /// and a test that uses only those would never load the app, which connects the engine to its
    /// settings and native libraries when it loads (Services/EngineWiring.cs).
    /// </summary>
    internal static class TestStartup
    {
        /// <summary>These tests open windows and take the mouse, the keyboard and the clipboard, so they refuse to run on a
        /// computer somebody works on, even a single one of them. A machine kept for tests says so with a file that a person
        /// puts there by hand. GitHub's machines are thrown away after each run and need none. It comes first, and when it
        /// throws, no test can start.</summary>
        [ModuleInitializer]
        internal static void OnlyOnATestMachine()
        {
            string marker = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "killer-test-machine");
            if (!File.Exists(marker) && Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
                throw new InvalidOperationException("Refused: these tests take over the screen, and this isn't a machine kept for tests (" + marker + " is missing).");
        }

        [ModuleInitializer]
        internal static void RegisterPackScheme() => _ = PackUriHelper.UriSchemePack;

        [ModuleInitializer]
        internal static void LoadTheApp() => RuntimeHelpers.RunModuleConstructor(typeof(App).Module.ModuleHandle);
    }
}
