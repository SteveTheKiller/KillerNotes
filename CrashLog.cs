// ═══════════════════════════════════════════════════════════
//  CRASH LOG  -  last-resort diagnostics
// ═══════════════════════════════════════════════════════════
//
// Until this existed, a failure left nothing behind: no dialog worth reading, no file, no event
// log entry that named a line of KillerNotes, so every diagnosis started from "it closed".
//
// WHAT THIS DOES NOT CATCH. Environment.FailFast produces no exception, no debugger break and
// no Windows error report - see the FailFast note in GrowAnchorsTo, which is how the image-drag
// kill behaved. Nothing can hook that. A handler is still worth having for it, because the
// absence of a log entry establishes in seconds that there was nothing to catch, which was
// itself hours of guessing.
//
// The handler deliberately does NOT set e.Handled. Swallowing a dispatcher exception leaves the
// app running in a state nobody reasoned about, and this app writes a database on a 2 second
// timer - a save from a half-broken editor is worse than a crash. The log is written, then the
// failure carries on exactly as it did before.
//
// Everything here is wrapped in catch-all: a crash reporter that throws while reporting turns a
// diagnosable failure into a mystery.

using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace KillerNotes
{
    public partial class App : Application
    {
        /// <summary>Fixed under %APPDATA%, deliberately NOT the configurable data folder: a
        /// crash log belongs on the machine that crashed, and the DataFolder setting can point
        /// at a network share that is unreachable at the moment things are going wrong.</summary>
        private static string CrashLogPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            AppName, "crash.log");

        // One file, trimmed when it gets long, rather than a folder that grows forever. The
        // interesting entry is nearly always the last one.
        private const long CrashLogMaxBytes = 256 * 1024;

        /// <summary>Hooks the two places an unhandled exception can surface. Called first thing
        /// in OnStartup so it covers startup itself, which is where the worst ones live.</summary>
        private void HookCrashLogging()
        {
            DispatcherUnhandledException += (_, e) => WriteCrashLog("dispatcher", e.Exception);
            // Background threads: the process is already going down by the time this runs, so
            // there is nothing to do but write.
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
                WriteCrashLog("appdomain", e.ExceptionObject as Exception);
        }

        private static void WriteCrashLog(string source, Exception? ex) => WriteCrashLog(source, ex, CrashLogPath);

        // The dispatcher handler leaves e.Handled false, so WPF rethrows and the AppDomain handler
        // sees the same exception again. One failure gets one entry.
        private static Exception? _lastCrashLogged;

        internal static void WriteCrashLog(string source, Exception? ex, string path)
        {
            try
            {
                if (ex != null && ReferenceEquals(ex, Interlocked.Exchange(ref _lastCrashLogged, ex))) return;
                var sb = new StringBuilder();
                sb.Append("=== ")
                  .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))
                  .Append("  ").Append(source).Append(" ===\n");
                sb.Append("version: ").Append(VersionString()).Append('\n');
                sb.Append("os: ").Append(Environment.OSVersion.VersionString)
                  .Append(Environment.Is64BitProcess ? " (x64)" : " (x86)").Append('\n');
                sb.Append("clr: ").Append(Environment.Version).Append('\n');
                sb.Append(ex == null ? "(no exception object)" : Describe(ex)).Append("\n\n");

                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                TrimCrashLog(path, CrashLogMaxBytes);
                File.AppendAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch { /* nothing useful is left to do at this point */ }
        }

        /// <summary>Type, HResult and stack for the exception and each inner one, outermost first.
        /// Messages stay out: one can carry a note title, a search pattern or parsed note text, and
        /// this file is plaintext beside an encrypted store and gets pasted into public issues.</summary>
        private static string Describe(Exception ex)
        {
            var sb = new StringBuilder();
            int depth = 0;
            for (Exception? e = ex; e != null && depth < 16; e = e.InnerException, depth++)
            {
                if (depth > 0) sb.Append("---> inner: ");
                sb.Append(e.GetType().FullName)
                  .Append(" (HResult 0x").Append(e.HResult.ToString("X8", CultureInfo.InvariantCulture)).Append(")\n");
                if (e.StackTrace is string stack) sb.Append(ScrubPaths(stack)).Append('\n');
                if (e is AggregateException { InnerExceptions.Count: > 1 } many)
                    for (int i = 1; i < many.InnerExceptions.Count && i < 8; i++)
                        sb.Append("---> also: ").Append(Describe(many.InnerExceptions[i]).Replace("\n", "\n    ")).Append('\n');
            }
            return sb.ToString().TrimEnd('\n');
        }

        // A quoted path may hold spaces (.NET quotes the path in IO messages); a bare one ends at a space.
        private static readonly System.Text.RegularExpressions.Regex PathPattern = new(
            @"(?<=')(?:[A-Za-z]:\\|\\\\)[^'\r\n]*(?=')|(?<="")(?:[A-Za-z]:\\|\\\\)[^""\r\n]*(?="")|(?:[A-Za-z]:\\|\\\\)[^\s""'<>|*?\r\n]*",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        /// <summary>Masks file paths in an exception's text. An export, attachment or backup path
        /// can carry a note's title or the user's name, and a crash log gets pasted into public
        /// issues. Only a path's extension is kept, which is what a diagnosis needs. Source paths
        /// in stack frames (a .cs file) stay, since they name this app's code.</summary>
        internal static string ScrubPaths(string text) => PathPattern.Replace(text, m =>
        {
            string path = m.Value.TrimEnd('.', ',', ';', ')');
            string tail = m.Value.Substring(path.Length);
            if (System.Text.RegularExpressions.Regex.IsMatch(path, @"\.cs(:line)?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                return m.Value;
            string ext = Path.GetExtension(path);
            return "<path>" + (ext.Length is > 1 and <= 6 ? ext : "") + tail;
        });

        /// <summary>Keeps the newest half when the file passes the cap. Cheap, and it cannot
        /// lose the entry about to be written, which is appended after this runs.</summary>
        internal static void TrimCrashLog(string path, long cap)
        {
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists || fi.Length <= cap) return;
                string text = File.ReadAllText(path);
                int cut = text.IndexOf("\n=== ", text.Length / 2, StringComparison.Ordinal);
                // The newest entry alone is past the midpoint: keep it rather than wiping the file.
                if (cut < 0) cut = text.LastIndexOf("\n=== ", text.Length / 2, StringComparison.Ordinal);
                if (cut < 0 && text.StartsWith("=== ", StringComparison.Ordinal)) return;
                File.WriteAllText(path, cut >= 0 ? text[(cut + 1)..] : "",
                                  new UTF8Encoding(false));
            }
            catch { /* an untrimmable log is still a readable log */ }
        }

        private static string VersionString()
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                return asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                       ?? asm.GetName().Version?.ToString()
                       ?? "unknown";
            }
            catch { return "unknown"; }
        }
    }
}
