using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.IO.Pipes;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace KillerNotes
{
    public partial class App : Application
    {
        static App() => KillerFamily.Controls.SelectedWords.DrawOverSelection();

        /// <summary>A .kndb/.knote path passed on the command line (double-clicked file);
        /// MainWindow picks it up after the database opens (Sharing.cs).</summary>
        internal static string? PendingOpenFile;
        internal static bool PendingQuickNote;

        /// <summary>The colors only KillerNotes writes with, for Windows high contrast: a warning is in the contrast
        /// text color, and its icon says that it's one. A held format button is in the selection's colors.</summary>
        internal static void AddContrastNames()
        {
            KillerFamily.Accessibility.HighContrastResources.Add(KillerFamily.Accessibility.ContrastColor.WindowText, "WarnBrush");
            KillerFamily.Accessibility.HighContrastResources.Add(KillerFamily.Accessibility.ContrastColor.HighlightText, "FormatHeldTextBrush");
            KillerFamily.Accessibility.HighContrastResources.Add(KillerFamily.Accessibility.ContrastColor.Highlight, "EditorSelectionBrush", "ReadingSelectionBrush");
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            HookCrashLogging();   // CrashLog.cs - first, so it covers startup itself
            if (e.Args.Length > 0 && string.Equals(e.Args[0], "/apply-verified-update", StringComparison.OrdinalIgnoreCase))
            {
                Shutdown(Services.TrustedUpdate.Apply(e.Args));
                return;
            }
            var installRelaunch = new Services.InstallRelaunch();
            if (installRelaunch.TryRunHelper(e.Args, Process.GetCurrentProcess().MainModule?.FileName ?? "", out int helperExit))
            {
                Shutdown(helperExit);
                return;
            }

            AddContrastNames();   // before the first color is swapped, which the next line can do
            KillerFamily.Accessibility.AccessibleControls.Initialize();
            KillerFamily.Theming.AccentShadow.Initialize();
            Controls.SharpEdges.Install();   // lines stay whole pixels when a window changes screens (Controls/SharpEdges.cs)
            Controls.AltDrag.Register();  // Alt+drag moves any window (Controls/AltDrag.cs)
            Services.AppTheme.Configure();
            Controls.AnimationSwitch.Start();   // the Animations box in App Settings, before the first window
            // Right-to-left languages turn every window, menu and tooltip around (LayoutDirection.cs).
            // Before the uninstall prompts and the first window, so they turn too.
            Services.LayoutDirection.Install();
            var cliArgs = KillerFamily.CommandLine.CommandLineEntry.GetArguments(e.Args, KillerNotes.Cli.Program.Commands);
            if (cliArgs != null)
            {
                Services.CliConsole.AttachToParent();
                using var output = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
                using var error = new StreamWriter(Console.OpenStandardError()) { AutoFlush = true };
                Console.SetOut(output);
                Console.SetError(error);
                Shutdown(KillerNotes.Cli.Program.Main(cliArgs));
                return;
            }

            base.OnStartup(e);
            // The motif cache builder: a windowless child the main window starts at idle priority
            // (Controls/ThemeMotif.cs). It renders the Trash Polka ink to the disk cache and exits.
            // Nobody sees it, so one that hangs in the graphics driver has to end by itself.
            if (e.Args.Length > 0 && e.Args[0] == Controls.ThemeMotif.CacheBuilderArgument) KillerFamily.Shell.DrawingGuard.TryOut();
            if (Controls.ThemeMotif.TryRunCacheBuilder(e.Args, Services.AppInfo.DisplayName) is int builderExit)
            {
                Shutdown(builderExit);
                return;
            }
            // Every window (dialogs, pads, pickers) takes the family UI face from the active theme
            // unless it sets its own, so no dialog falls back to the system Segoe UI.
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) =>
            {
                if (s is Window w && DependencyPropertyHelper.GetValueSource(w, Control.FontFamilyProperty).BaseValueSource == BaseValueSource.Default)
                    w.SetResourceReference(Control.FontFamilyProperty, "UiFont");
            }));
            KillerFamily.Controls.WheelScroll.Register();   // Controls/WheelScroll.cs - the family wheel step
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            // Before the first drawing: a graphics driver that hangs would leave KillerNotes running without a window
            // (Shell/DrawingGuard.cs). Only starts that open one, so an install or an update is never ended.
            KillerFamily.Shell.DrawingGuard.Watch(e.Args, KillerFamily.Deployment.StartupRegistration.MinimizedArgument, "--quick-note", "/quick-note",
                "--demo", "/demo", "--syntaxcheck", "/syntaxcheck", Services.FinishUpdate.FailedArgument, HandOverArgument);
            KillerNotes.Shell.MainWindow.PublishGrainTile();   // install and uninstall dialogs open before any main window

            // Silent install: KillerNotes.exe /silent
            // No UI. With admin rights (winget/choco/RMM) it installs machine-wide to Program
            // Files; without them (the Microsoft Store) it installs for the current user.
            if (e.Args.Length > 0 &&
                string.Equals(e.Args[0], "/silent", StringComparison.OrdinalIgnoreCase))
            {
                Shutdown(DoSilentInstall());
                return;
            }

            // Uninstall flags (Add/Remove Programs runs /uninstall; package managers run
            // /uninstall-silent, the registered QuietUninstallString, which shows no UI)
            if (e.Args.Length > 0 &&
                (string.Equals(e.Args[0], "/uninstall", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(e.Args[0], "/uninstall-silent", StringComparison.OrdinalIgnoreCase)))
            {
                bool silent = string.Equals(e.Args[0], "/uninstall-silent", StringComparison.OrdinalIgnoreCase);
                if (!silent)
                {
                    Services.ThemeManager.InitializeInstaller();
                    Services.LocaleManager.Initialize();
                }
                Controls.TaskbarIdentity.UseUninstall();
                Shutdown(Uninstall(silent, LauncherId(e.Args)));
                return;
            }

            // The all-users copy's half of the dual-install repair below: the per-user copy handed
            // over and is exiting. Removing it waits for that, then this copy starts as the app with
            // the command line the per-user copy was launched with; from here on that is the one read.
            string[] args = e.Args;
            if (HandOverParent(args) is { } handedOver)
            {
                FinishHandOver(handedOver);
                args = handedOver.Rest;
            }

            // Syntax audit: --syntaxcheck (or /syntaxcheck) makes the highlighter verify its own
            // work after every paint and write what it finds to syntax-audit.log. Off by default
            // and costly, because it re-reads each paragraph it just painted - this exists to
            // catch tokens landing on the wrong characters, which has been reported and
            // "fixed" more than once without the failing case ever being captured.
            foreach (string a in args)
                if (a.Equals("--syntaxcheck", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("/syntaxcheck", StringComparison.OrdinalIgnoreCase))
                    KillerNotes.Shell.MainWindow.SyntaxAudit = true;

            // Screenshot / demo mode: --demo (or /demo) fills a scratch database with
            // fabricated notes (DemoMode.cs). The real notes.db is never touched.
            foreach (string a in args)
            {
                if (!a.Equals("--demo", StringComparison.OrdinalIgnoreCase) &&
                    !a.Equals("/demo", StringComparison.OrdinalIgnoreCase)) continue;
                // Fully qualified: inside App, bare "MainWindow" is the
                // Application.MainWindow property (a Window), not our class.
                KillerNotes.Shell.MainWindow.DemoMode = true;
                Services.NoteStore.DemoDbFile = "demo-notes.db";
                string demoDb = Path.Combine(Services.NoteStore.DbDir, "demo-notes.db");
                try
                {
                    File.Delete(demoDb);
                    File.Delete(demoDb + "-wal");   // SQLite sidecars, if a run crashed
                    File.Delete(demoDb + "-shm");
                }
                catch { /* locked - usually another demo window still open */ }
                // Only generate into a FRESH database. If the delete failed (a second
                // demo instance holds the file), reuse its notes instead of appending
                // a duplicate set - every parallel launch used to add one full copy.
                KillerNotes.Shell.MainWindow.DemoFresh = !File.Exists(demoDb);
            }

            // Double-clicked share file (association registered below).
            if (OpenFileArgument(args) is string openFile) PendingOpenFile = openFile;
            // Taskbar jump list, tray-less shortcut or script: open the quick-note window.
            PendingQuickNote = Services.QuickCapture.IsQuickNoteLaunch(args);

            // Single instance (per desktop session). Two instances sharing the same
            // notes.db is how the password-change file swap fails with "in use by
            // another process" (#3) - SQLite happily lets both open the file, so the
            // user never notices the double launch. A second launch forwards its
            // command line (a double-clicked .knote/.kndb, or nothing) to the running
            // window through a named pipe and exits; the running window activates and
            // imports the file exactly as a first-launch double-click would.
            // --demo is exempt: it only ever touches the scratch demo database.
            if (!KillerNotes.Shell.MainWindow.DemoMode)
            {
                _instanceMutex = new Mutex(true, @"Local\KillerNotes-SingleInstance", out bool firstInstance);
                if (!firstInstance)
                {
                    ForwardToRunningInstance(PendingQuickNote ? Services.QuickCapture.PipeMessage : PendingOpenFile);
                    Shutdown(0);
                    return;
                }
                StartPipeServer();
                // Only the first instance owns TEMP\KillerNotes, so only it clears files that
                // earlier note drags left for their receivers (Shell/NoteDragData.cs).
                KillerNotes.Shell.NoteDragData.RemoveLeftovers(KillerNotes.Shell.NoteDragData.DefaultTempRoot);
                KillerNotes.Shell.NoteDragData.RemoveSharedRecordings(KillerNotes.Shell.NoteDragData.DefaultTempRoot);
                // Vault export snapshots an earlier run could not remove (Services/VaultSnapshot.cs).
                Services.VaultSnapshot.RemoveLeftovers(KillerNotes.Shell.NoteDragData.DefaultTempRoot);
                // Takes the Windows speech engine was reading when an earlier run ended (Services/DictationRecorder.cs).
                Services.DictationRecorder.SweepTempRecordings(KillerNotes.Shell.NoteDragData.DefaultTempRoot, System.IO.Path.GetTempPath());
            }

            // Portable/per-user: HKCU, best-effort, idempotent. The machine-wide copy skips
            // this - the elevated installer already registered HKLM for every account, and an
            // HKCU copy would shadow it for just this user.
            if (!string.Equals(Process.GetCurrentProcess().MainModule?.FileName, MachineExe,
                    StringComparison.OrdinalIgnoreCase))
                RegisterFileAssociations();
            // Start with Windows (App Settings): keep the Run value pointing at this exe.
            KillerFamily.Deployment.StartupRegistration.Refresh(Services.AppInfo.DisplayName);

            Services.ThemeManager.InitializeInstaller();
            Services.LocaleManager.Initialize();
            if (OfferInstallConflictRepair(args)) return;

            // GPU rendering, like KillerPDF (no SoftwareOnly here): the format bar and pane
            // drop shadows are recomputed on the CPU under software rendering, which made
            // typing visibly lag. If a remote-capture tool ever shows this window black,
            // revisit with a --software fallback switch rather than forcing CPU for everyone.

            // Wire the kit's pluggable persistence to the registry, then restore the saved
            // theme + accent before the window is built (no first-paint flash).
            // AppTheme.Configure, at the top of OnStartup, has already pointed the theme engine
            // at the registry.
            KillerFamily.Layout.ShortcutHints.Initialize(GetSetting, SetSetting);
            Services.AppTheme.MigrateSavedTheme();
            Services.ThemeManager.Initialize();
            KillerNotes.Shell.RailSizes.Init();
            Services.FilmGrain.Initialize();       // after the theme, before the window is built

            if (!KillerNotes.Shell.MainWindow.DemoMode) Services.EngineHost.SyncMeans = KillerNotes.Shell.MainWindow.WaysToSync();
            ShutdownMode = ShutdownMode.OnLastWindowClose;
            MainWindow = new KillerNotes.Shell.MainWindow();
            // Started from the Run value: open minimized on the taskbar.
            // A --quick-note first launch keeps the main window out of the way too: the quick-note
            // window is what was asked for.
            if (KillerFamily.Deployment.StartupRegistration.HasMinimizedArgument(args) || PendingQuickNote)
                KillerFamily.Deployment.StartupRegistration.StartMinimized(MainWindow);
            MainWindow.Show();
            // Fills the motif disk cache in the background so a first switch to Trash Polka decodes
            // instead of rendering.
            Controls.ThemeMotif.PrewarmWhenIdle(MainWindow);
            // A demo session holds scratch notes only, and it would fight a normal copy for the one
            // pipe name or take the CLI's writes meant for the real notes.
            if (!KillerNotes.Shell.MainWindow.DemoMode) StartMcpPipeServer();
        }

        // ============================================================
        // Single instance (see OnStartup): "Local\" mutex + named pipe, both scoped
        // to the desktop session, so RDS/multi-user boxes still get one per user.
        // ============================================================

        // Held for the process lifetime; the OS releases it on exit or crash.
        private static Mutex? _instanceMutex;

        private static string PipeName =>
            $"KillerNotes-{Process.GetCurrentProcess().SessionId}";

        /// <summary>Second launch: hands the double-clicked file path (or an empty line,
        /// meaning "just come to the front") to the running instance, then this process
        /// exits. Best-effort: if the pipe is unreachable the launch simply ends.</summary>
        private static void ForwardToRunningInstance(string? path)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
                pipe.Connect(2000);
                // A path goes only to a copy running as this user.
                if (!KillerNotes.Cli.Program.ServerRunsAsCurrentUser(pipe)) return;
                using var w = new StreamWriter(pipe) { AutoFlush = true };
                w.WriteLine(path ?? "");
            }
            catch { /* running instance not listening (mid-shutdown) - nothing to do */ }
        }

        /// <summary>The file a command line asks to open: a .kndb, .knote or Open with type that exists.</summary>
        internal static string? OpenFileArgument(string[] args)
        {
            if (args.Length == 0 || !File.Exists(args[0])) return null;
            // Full path, because a second launch forwards it to a running copy with another working folder.
            return Opens(args[0]) ? Path.GetFullPath(args[0]) : null;
        }

        private static bool Opens(string path) => Path.GetExtension(path).ToLowerInvariant() is var ext
            && (ext is ".kndb" or ".knote" || Array.Exists(OpenWith, type => Array.IndexOf(type.Exts, ext) >= 0));

        /// <summary>First instance: listens for forwarded launches for the process
        /// lifetime on a background thread; each message is dispatched to the UI thread.</summary>
        private void StartPipeServer()
        {
            // Asynchronous, so the bounded read can give up on a client that stalls; disposing the
            // server at the end of each pass drops it.
            var thread = new Thread(() => RunLaunchPipeLoop(
                () => CreateOwnerOnlyPipe(PipeName, PipeDirection.In),
                path => Dispatcher.BeginInvoke(new Action(() => OnForwardedLaunch(path))),
                Thread.Sleep, CancellationToken.None))
            { IsBackground = true, Name = "KillerNotes single-instance pipe" };
            thread.Start();
        }

        /// <summary>UI thread: brings the window to the front and routes a forwarded
        /// .knote/.kndb/.md/.txt through the same import path as a first-launch double-click.
        /// A forwarded --quick-note opens only the quick-note window, leaving the main window
        /// where it is, in the tray included.</summary>
        private void OnForwardedLaunch(string? path)
        {
            if (MainWindow is not KillerNotes.Shell.MainWindow win) return;
            if (path == Services.QuickCapture.PipeMessage) { win.ShowQuickNote(); return; }

            // Also brings it back from the notification area (Close to system tray).
            win.ShowFromTray();
            win.Topmost = true; win.Topmost = false;   // foreground nudge past focus rules

            if (path is not { Length: > 0 } || !File.Exists(path) || !Opens(path)) return;

            PendingOpenFile = path;
            win.HandlePendingOpenFile();
        }

        // ============================================================
        // File associations (.kndb = database, .knote = single shared note)
        // Registered per hive: HKCU on every portable/per-user launch (no elevation,
        // follows the exe if it moves), HKLM once by the elevated machine-wide install
        // so every account sees the types. NOT .kdb: that belongs to KeePass 1.x.
        // ============================================================

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);
        private const uint SHCNE_ASSOCCHANGED = 0x08000000;
        private const uint SHCNF_IDLIST       = 0x0000;

        /// <summary>Per-user registration for the running exe, HKCU, every launch.</summary>
        private static void RegisterFileAssociations()
        {
            try
            {
                RegisterFileAssociations(Registry.CurrentUser,
                    Process.GetCurrentProcess().MainModule!.FileName,
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                                 "KillerNotes", "icons"));
            }
            catch { /* best-effort - sharing still works via the in-app import */ }
        }

        /// <summary>Registers .kndb/.knote in one hive, plus the Capabilities and
        /// RegisteredApplications entries that put KillerNotes in Default Apps and Open With
        /// for that scope. Per-user installs pass HKCU and AppData paths; the machine-wide
        /// install passes HKLM and Program Files paths.</summary>
        private static void RegisterFileAssociations(RegistryKey root, string exe, string iconDir)
        {
            try
            {
                // Dedicated per-type icons, extracted where Explorer (and for HKLM, every
                // account) can read them; the exe icon is the fallback if extraction fails.
                string Icon(string name) => ExtractIcon(name, iconDir) is string path ? $"{path},0" : $"{exe},0";
                RegisterType(root, ".kndb",  "KillerNotes.Database", "KillerNotes Database",    exe, Icon("kn-db.ico"));
                RegisterType(root, ".knote", "KillerNotes.Note",     "KillerNotes Shared Note", exe, Icon("kn-note.ico"));
                foreach (var (progId, icon, exts) in OpenWith) RegisterOpenWith(root, exe, progId, Icon(icon), exts);

                using (var cap = root.CreateSubKey(@"Software\KillerNotes\Capabilities"))
                {
                    cap.SetValue("ApplicationName", AppName);
                    cap.SetValue("ApplicationDescription", "Notes that live in a file on your own machine.");
                }
                using (var fa = root.CreateSubKey(@"Software\KillerNotes\Capabilities\FileAssociations"))
                {
                    fa.SetValue(".kndb",  "KillerNotes.Database");
                    fa.SetValue(".knote", "KillerNotes.Note");
                    foreach (var (progId, _, exts) in OpenWith)
                        foreach (string ext in exts) fa.SetValue(ext, progId);
                }
                using (var ra = root.CreateSubKey(@"Software\RegisteredApplications"))
                    ra.SetValue(AppName, @"Software\KillerNotes\Capabilities");

                SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            }
            catch { /* best-effort - sharing still works via the in-app import */ }
        }

        /// <summary>Takes the associations back out of one hive: extension keys, ProgIDs,
        /// Capabilities and the RegisteredApplications value.</summary>
        internal static void UnregisterFileAssociations(RegistryKey root)
        {
            UnregisterOwnedExtension(root, ".kndb", "KillerNotes.Database");
            UnregisterOwnedExtension(root, ".knote", "KillerNotes.Note");
            try { root.DeleteSubKeyTree(@"Software\Classes\KillerNotes.Database", false); } catch { }
            try { root.DeleteSubKeyTree(@"Software\Classes\KillerNotes.Note", false); } catch { }
            foreach (var (progId, _, exts) in OpenWith)
            {
                try { root.DeleteSubKeyTree($@"Software\Classes\{progId}", false); } catch { }
                foreach (string ext in exts)
                {
                    // Only our entries: the extension, its default app and other apps' entries stay.
                    try
                    {
                        using var open = root.OpenSubKey($@"Software\Classes\{ext}\OpenWithProgids", writable: true);
                        open?.DeleteValue(progId, throwOnMissingValue: false);
                        open?.DeleteValue(TextProgId, throwOnMissingValue: false);   // from 2.0.1 and older
                    }
                    catch { }
                }
            }
            try { root.DeleteSubKeyTree(@"Software\KillerNotes\Capabilities", false); } catch { }
            try
            {
                using var ra = root.OpenSubKey(@"Software\RegisteredApplications", writable: true);
                ra?.DeleteValue(AppName, throwOnMissingValue: false);
            }
            catch { }
            SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
        }

        private static void UnregisterOwnedExtension(RegistryKey root, string extension, string progId)
        {
            try
            {
                string path = $@"Software\Classes\{extension}";
                bool empty;
                using (var key = root.OpenSubKey(path, writable: true))
                {
                    if (key == null) return;
                    if (string.Equals(key.GetValue("") as string, progId, StringComparison.OrdinalIgnoreCase))
                        key.DeleteValue("", throwOnMissingValue: false);
                    bool emptyOpenWith = false;
                    using (var open = key.OpenSubKey("OpenWithProgids", writable: true))
                    {
                        if (open != null)
                        {
                            open.DeleteValue(progId, throwOnMissingValue: false);
                            emptyOpenWith = open.ValueCount == 0 && open.SubKeyCount == 0;
                        }
                    }
                    if (emptyOpenWith) key.DeleteSubKey("OpenWithProgids", throwOnMissingSubKey: false);
                    empty = key.ValueCount == 0 && key.SubKeyCount == 0;
                }
                if (empty) root.DeleteSubKey(path, throwOnMissingSubKey: false);
            }
            catch { /* best-effort, preserving registrations that cannot be changed */ }
        }

        /// <summary>Copies an embedded .ico to <paramref name="iconDir"/> (DefaultIcon needs
        /// a real file path). Rewrites when the embedded copy changes. Null on failure.</summary>
        private static string? ExtractIcon(string name, string iconDir)
        {
            try
            {
                Directory.CreateDirectory(iconDir);
                string dest = Path.Combine(iconDir, name);

                var sri = GetResourceStream(new Uri($"pack://application:,,,/Resources/{name}"));
                if (sri == null) return null;
                using var ms = new MemoryStream();
                using (var src = sri.Stream) src.CopyTo(ms);
                WriteIconIfChanged(dest, ms.ToArray());
                return dest;
            }
            catch { return null; }
        }

        internal static void WriteIconIfChanged(string dest, byte[] bytes)
        {
            if (!File.Exists(dest) || new FileInfo(dest).Length != bytes.Length
                || !System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(dest), bytes))
                File.WriteAllBytes(dest, bytes);
        }

        // Open with (1.6.0, KN-P04): KillerNotes is offered for Markdown and text files and imports
        // the opened file as a note (Sharing.cs). It is never made their default app: only an
        // OpenWithProgids entry is added, so whatever opens them today keeps doing so.
        // Each kind of file has an entry of its own, because an icon belongs to the entry. Windows shows
        // it for people who chose KillerNotes as the default.
        // Up to 2.0.1 this one was for all of them, so somebody's default for .md can still name it. It has to stay.
        private const string TextProgId = "KillerNotes.Text";
        private static readonly (string ProgId, string Icon, string[] Exts)[] OpenWith =
        [
            (TextProgId, "kn-text.ico", [".txt", ".rtf", ".log"]),
            ("KillerNotes.Markdown", "kn-markdown.ico", [".md", ".markdown"]),
            ("KillerNotes.Html", "kn-html.ico", [".html", ".htm"]),
        ];

        private static void RegisterOpenWith(RegistryKey root, string exe, string progId, string iconSpec, string[] exts)
        {
            using (var k = root.CreateSubKey($@"Software\Classes\{progId}"))
            {
                k.SetValue("", "KillerNotes note");
                k.SetValue("FriendlyTypeName", "KillerNotes note");
            }
            using (var k = root.CreateSubKey($@"Software\Classes\{progId}\DefaultIcon"))
                k.SetValue("", iconSpec);
            using (var k = root.CreateSubKey($@"Software\Classes\{progId}\shell\open\command"))
                k.SetValue("", $"\"{exe}\" \"%1\"");
            foreach (string ext in exts)
                using (var k = root.CreateSubKey($@"Software\Classes\{ext}\OpenWithProgids"))
                {
                    k.SetValue(progId, Array.Empty<byte>(), RegistryValueKind.None);
                    // With both, KillerNotes could be listed twice under Open with.
                    if (progId != TextProgId) k.DeleteValue(TextProgId, throwOnMissingValue: false);
                }
        }

        private static void RegisterType(RegistryKey root, string ext, string progId, string display, string exe, string iconSpec)
        {
            using (var k = root.CreateSubKey($@"Software\Classes\{ext}"))
                k.SetValue("", progId);
            using (var k = root.CreateSubKey($@"Software\Classes\{progId}"))
                k.SetValue("", display);
            using (var k = root.CreateSubKey($@"Software\Classes\{progId}\DefaultIcon"))
                k.SetValue("", iconSpec);
            using (var k = root.CreateSubKey($@"Software\Classes\{progId}\shell\open\command"))
                k.SetValue("", $"\"{exe}\" \"%1\"");
        }

        // ============================================================
        // Install system (ported from KillerScan)
        // Portable badge Install = per-user (%LOCALAPPDATA%\Programs); /silent =
        // machine-wide Program Files for winget/choco/RMM; /uninstall from ARP.
        // ============================================================

        private const string AppName = "KillerNotes";
        private const string ExeName = "KillerNotes.exe";
        private static readonly string InstallDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", AppName);
        private static readonly string InstallExe = Path.Combine(InstallDir, ExeName);

        /// <summary>Where /silent puts a machine-wide install. Needed by IsPortable: without it a
        /// Program Files copy does not recognize itself as installed.</summary>
        private static readonly string MachineDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AppName);
        private static readonly string MachineExe = Path.Combine(MachineDir, ExeName);

        private static readonly string StartMenuDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName);
        private static readonly string StartMenuLnk = Path.Combine(StartMenuDir, $"{AppName}.lnk");
        private static readonly string DesktopLnk = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"{AppName}.lnk");

        /// <summary>True when running from outside EITHER installed location (i.e. portable mode).
        ///
        /// Both locations matter. This used to compare against the per-user path only, so a
        /// machine-wide copy in Program Files reported itself as portable: it showed the PORTABLE
        /// badge and offered to install itself, and accepting created a SECOND, per-user copy
        /// alongside it. That is how a machine ends up running one version while Add/Remove
        /// Programs describes another (seen in the field, 2026-08-05).</summary>
        internal static bool IsPortable()
        {
            string currentExe = Process.GetCurrentProcess().MainModule!.FileName;
            return !string.Equals(currentExe, InstallExe,  StringComparison.OrdinalIgnoreCase)
                && !string.Equals(currentExe, MachineExe, StringComparison.OrdinalIgnoreCase);
        }

        // ============================================================
        // One installation per account. The all-users copy in Program Files wins over a
        // per-user copy: an administrator or an RMM put it there, and only administrators can
        // write to its folder. Nothing here elevates the per-user exe, whose folder any program
        // running as the user can write to (SEC-102).
        // ============================================================

        internal enum InstallPlan { Install, OpenAllUsersCopy, InstallThenRemoveUserCopy }
        internal enum ConflictRepair { None, RemoveUserCopy, SwitchToAllUsersCopy }

        private const string HandOverArgument = "--remove-user-copy";

        /// <summary>What an install does about the copy in the other scope.</summary>
        internal static InstallPlan PlanInstall(bool machine, bool userCopyExists, bool machineCopyExists)
        {
            if (machine) return userCopyExists ? InstallPlan.InstallThenRemoveUserCopy : InstallPlan.Install;
            return machineCopyExists ? InstallPlan.OpenAllUsersCopy : InstallPlan.Install;
        }

        /// <summary>What startup does when both installations exist. A portable copy leaves them alone.</summary>
        internal static ConflictRepair PlanConflictRepair(string current, string userExe, string machineExe, bool userExists, bool machineExists)
        {
            if (!userExists || !machineExists) return ConflictRepair.None;
            if (string.Equals(current, machineExe, StringComparison.OrdinalIgnoreCase)) return ConflictRepair.RemoveUserCopy;
            if (string.Equals(current, userExe, StringComparison.OrdinalIgnoreCase)) return ConflictRepair.SwitchToAllUsersCopy;
            return ConflictRepair.None;
        }

        /// <summary>The per-user copy that handed over: its process id and start time (a FILETIME, so a
        /// reused PID is told apart, as InstallRelaunch does), and the command line it was started with.</summary>
        internal sealed record HandOver(int Parent, long Created, string[] Rest);

        /// <summary>The per-user copy cannot delete its own running exe, so it starts the all-users
        /// copy as the same user, without elevation, and exits. That copy waits for it, removes it,
        /// and carries on as the app with the command line the per-user copy was given (a file to
        /// open, a quick note, starting minimized).</summary>
        internal static ProcessStartInfo HandOverToAllUsersCopy(string machineExe, int parent, long created, IEnumerable<string> forward) =>
            new(machineExe, string.Join(" ", new[]
                {
                    HandOverArgument,
                    parent.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    created.ToString(System.Globalization.CultureInfo.InvariantCulture),
                }.Concat(forward.Select(Controls.ThemeMotif.QuoteArgument))))
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(machineExe) ?? "",
            };

        /// <summary>The per-user copy that handed over, or null for any other command line.</summary>
        internal static HandOver? HandOverParent(string[] args) =>
            args.Length >= 3 && string.Equals(args[0], HandOverArgument, StringComparison.OrdinalIgnoreCase)
                && int.TryParse(args[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int id) && id > 0
                && long.TryParse(args[2], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long created)
                && created > 0 && created <= DateTime.MaxValue.ToFileTimeUtc()
                ? new HandOver(id, created, args.Skip(3).ToArray()) : null;

        /// <summary>The all-users copy's half of the hand-over: wait for the per-user copy to exit,
        /// then remove it. Only the Program Files exe acts on this. A PID whose start time differs
        /// is a later process that reused it, so the per-user copy is already gone and nothing waits.</summary>
        private static void FinishHandOver(HandOver handOver)
        {
            if (!string.Equals(Process.GetCurrentProcess().MainModule?.FileName, MachineExe, StringComparison.OrdinalIgnoreCase)) return;
            try
            {
                using var p = Process.GetProcessById(handOver.Parent);
                _ = p.Handle;   // one handle before the identity check, so the wait cannot move to another process
                if (p.StartTime.ToFileTimeUtc() == handOver.Created) p.WaitForExit(30000);
            }
            catch (ArgumentException) { /* already gone */ }
            catch (InvalidOperationException) { /* already gone */ }
            catch (System.ComponentModel.Win32Exception) { /* not ours to open: not the copy that handed over */ }
            if (!IsRunningElsewhere(InstallExe)) RemovePerUserInstall();
        }

        /// <summary>Repairs an account that carries BOTH a per-user and an all-users install, the
        /// state where each Add/Remove Programs entry describes the other copy's version and
        /// launching gets whichever exe the shell resolves first. The per-user copy always goes.
        /// True when this copy handed over to the all-users copy and is shutting down.</summary>
        private static bool OfferInstallConflictRepair(string[] args)
        {
            string current = Process.GetCurrentProcess().MainModule?.FileName ?? "";
            var repair = PlanConflictRepair(current, InstallExe, MachineExe, File.Exists(InstallExe), File.Exists(MachineExe));
            if (repair == ConflictRepair.None) return false;

            var confirm = new Controls.ConfirmDialog(
                (string)Current.FindResource("Str_Dlg_InstallConflict"),
                (string)Current.FindResource(repair == ConflictRepair.RemoveUserCopy ? "Str_Dlg_InstalledTwiceUser" : "Str_Dlg_InstalledTwiceSwitch"),
                (string)Current.FindResource("Str_Btn_Yes"),
                (string)Current.FindResource("Str_Btn_No")) { WindowStartupLocation = WindowStartupLocation.CenterScreen };
            confirm.ShowDialog();
            if (!confirm.Confirmed) return false;

            if (repair == ConflictRepair.RemoveUserCopy)
            {
                if (!IsRunningElsewhere(InstallExe)) RemovePerUserInstall();
                return false;
            }
            try
            {
                using var self = Process.GetCurrentProcess();
                using var p = Process.Start(HandOverToAllUsersCopy(MachineExe, self.Id, self.StartTime.ToFileTimeUtc(), args));
                if (p == null) return false;
            }
            catch { return false; /* this copy keeps running and both stay */ }
            Current.Shutdown();
            return true;
        }

        /// <summary>Remove a per-user install: files, shortcuts and the HKCU install markers.
        /// Settings under Software\KillerNotes\Settings and the notes databases are deliberately
        /// left alone. Deletes the marker VALUES, not the key - the Settings subkey lives under
        /// the same key.</summary>
        /// <remarks>The copy for everyone stays, so the desktop icon goes over to it.</remarks>
        private static void RemovePerUserInstall() =>
            Services.DesktopIcon.HandOver(DesktopLnk, link => CreateShortcut(link, MachineExe), RemovePerUserFiles);

        private static void RemovePerUserFiles()
        {
            try { if (File.Exists(StartMenuLnk)) File.Delete(StartMenuLnk); } catch { }
            try { if (Directory.Exists(StartMenuDir)) Directory.Delete(StartMenuDir, false); } catch { }
            try { if (File.Exists(DesktopLnk)) File.Delete(DesktopLnk); } catch { }
            KillerFamily.Deployment.InstalledFileCleanup.Remove(InstallDir, FilesToRemove(InstallDir));
            Services.CommandLinePath.Unregister(InstallDir, machine: false);
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\KillerNotes", writable: true);
                key?.DeleteValue("Installed", throwOnMissingValue: false);
                key?.DeleteValue("InstallPath", throwOnMissingValue: false);
                key?.DeleteValue("Version", throwOnMissingValue: false);
            }
            catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall\KillerNotes", throwOnMissingSubKey: false); }
            catch { }
            // The machine install's HKLM associations serve every account; drop the per-user
            // registration so it cannot shadow the shared Program Files paths.
            UnregisterFileAssociations(Registry.CurrentUser);
        }

        /// <summary>Installs KillerNotes, then relaunches from the installed location. False when the
        /// install failed or the installed copy could not be started; the user has been told, and this
        /// copy keeps running. With an all-users copy already in Program Files nothing is installed,
        /// and that copy opens instead.</summary>
        internal static bool InstallAndRelaunch(bool wantDesktop)
        {
            if (PlanInstall(machine: false, File.Exists(InstallExe), File.Exists(MachineExe)) == InstallPlan.OpenAllUsersCopy)
            {
                ShowInstallError((string)Current.FindResource("Str_Dlg_InstalledForAllUsers"));
                if (new Services.InstallRelaunch().StartInstalled(MachineExe, () => Current.Shutdown())) return true;
                ShowInstallError(string.Format((string)Current.FindResource("Str_Dlg_InstallFailed"), "The installed copy could not be started."));
                return false;
            }
            if (!DoInstall(wantDesktop)) return false;

            if (new Services.InstallRelaunch().StartInstalled(InstallExe, () => Current.Shutdown())) return true;
            ShowInstallError(string.Format((string)Current.FindResource("Str_Dlg_InstallFailed"), "The installed copy could not be started."));
            return false;
        }

        // Silent install, used by winget / choco / RMM and the Microsoft Store
        private static int DoSilentInstall()
        {
            try
            {
                // With admin rights the install is machine-wide. The same per-folder lease the update
                // helpers take, so an install and an update of one folder never publish over each other.
                bool machine = KillerFamily.Deployment.InstallerExitCodes.IsElevated();
                string installDir = machine
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AppName)
                    : InstallDir;
                using var installLease = KillerFamily.Deployment.InstallerExitCodes.Acquire(AppName, installDir);

                // An unsigned or tampered exe must not be able to write itself into
                // Program Files, least of all while elevated.
                var (valid, _, _) = Services.CodeSignature.GetSignerInfo();
                if (!valid)
                {
                    Console.Error.WriteLine("Silent install refused: EXE has no valid Authenticode signature.");
                    return KillerFamily.Deployment.InstallerExitCodes.SecurityRejected;
                }

                // Without admin rights, as the Microsoft Store runs installers, this is the normal
                // per-user install with no prompt. The app never needs admin rights.
                var plan = PlanInstall(machine, File.Exists(InstallExe), File.Exists(MachineExe));
                if (!machine)
                {
                    // The all-users copy already serves this account; a second, per-user one is how
                    // a machine ends up running one version while Add/Remove Programs shows another.
                    if (plan == InstallPlan.OpenAllUsersCopy)
                    {
                        Console.Error.WriteLine($"KillerNotes is already installed for all users in {MachineDir}. Nothing was installed.");
                        return KillerFamily.Deployment.InstallerExitCodes.Success;
                    }
                    InstallForCurrentUser(wantDesktop: false);
                    return KillerFamily.Deployment.InstallerExitCodes.Success;
                }

                string installExe = Path.Combine(installDir, ExeName);
                string startMenuDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppName);
                string startMenuLnk = Path.Combine(startMenuDir, $"{AppName}.lnk");

                Directory.CreateDirectory(installDir);
                // The image this process mapped, never whatever another user has since put at its
                // start path, and only when the copy carries the publisher's signature.
                if (IsRunningElsewhere(installExe)) throw StillRunning();
                Services.ExecutableDeployment.InstallRunningImage(installExe, requireSignature: true);
                Services.CommandLinePath.Register(installDir, machine: true);

                Directory.CreateDirectory(startMenuDir);
                CreateShortcut(startMenuLnk, installExe);

                string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "";

                using (var key = Registry.LocalMachine.CreateSubKey(@"Software\KillerNotes"))
                {
                    key.SetValue("Installed",   1);
                    key.SetValue("InstallPath", installExe);
                    key.SetValue("Version",     version);
                }

                using (var key = Registry.LocalMachine.CreateSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Uninstall\KillerNotes"))
                {
                    key.SetValue("DisplayName",          AppName);
                    key.SetValue("DisplayVersion",       version);
                    key.SetValue("Publisher",            "Steve the Killer");
                    key.SetValue("InstallLocation",      installDir);
                    key.SetValue("DisplayIcon",          $"{installExe},0");
                    key.SetValue("UninstallString",      $"\"{installExe}\" /uninstall");
                    key.SetValue("QuietUninstallString", $"\"{installExe}\" /uninstall-silent");
                    key.SetValue("NoModify",             1);
                    key.SetValue("NoRepair",             1);
                }

                // HKLM associations for every account, icons in Program Files where all
                // accounts can read them. This pass runs elevated by definition.
                RegisterFileAssociations(Registry.LocalMachine, installExe,
                    Path.Combine(installDir, "icons"));
                // Elevated through UAC, this is the same account, and its per-user copy would now
                // sit beside the one just installed. Run as SYSTEM (an RMM) it sees no user's copy;
                // those are removed by the startup repair the first time that user opens the app.
                if (plan == InstallPlan.InstallThenRemoveUserCopy && !IsRunningElsewhere(InstallExe))
                    RemovePerUserInstall();
                return KillerFamily.Deployment.InstallerExitCodes.Success;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Silent install failed: {ex.Message}");
                return KillerFamily.Deployment.InstallerExitCodes.FromException(ex);
            }
        }

        // Per-user install (the PORTABLE badge's Install button)
        private static bool DoInstall(bool wantDesktop)
        {
            try
            {
                RunInteractiveInstall(InstallDir, () => InstallForCurrentUser(wantDesktop));
                return true;
            }
            catch (Exception ex)
            {
                ShowInstallError(string.Format((string)Current.FindResource("Str_Dlg_InstallFailed"), ex.Message));
                return false;
            }
        }

        internal static void RunInteractiveInstall(string installDir, Action install)
        {
            using var installLease = KillerFamily.Deployment.InstallerExitCodes.Acquire(AppName, installDir);
            install();
        }

        /// <summary>Puts the exe in place through a staged, verified copy, so a full disk or an
        /// interrupted copy leaves the working exe as it was. Installing a file onto itself does nothing.</summary>
        internal static void InstallExecutable(string source, string destination, Services.ExecutableDeployment.FileOperations? files = null)
        {
            // A staged replacement can rename a running exe out of the way, so it is stopped here:
            // an install over a running copy reports busy (1618) instead of succeeding beside it.
            if (!string.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase)
                && IsRunningElsewhere(destination))
                throw StillRunning();
            Services.ExecutableDeployment.Install(source, destination, files ?? new Services.ExecutableDeployment.FileOperations());
        }

        /// <summary>True when another process is running the exe at this path.</summary>
        internal static bool IsRunningElsewhere(string exe, int? launcher = null) =>
            Services.RunningCopy.IsRunning(exe, Process.GetCurrentProcess().Id, launcher);

        /// <summary>The per-user install itself, shared by the Install button and a silent install
        /// without admin rights. Failures propagate to the caller.</summary>
        private static void InstallForCurrentUser(bool wantDesktop)
        {
            Directory.CreateDirectory(InstallDir);
            string src = Process.GetCurrentProcess().MainModule!.FileName;
            InstallExecutable(src, InstallExe);
            Services.CommandLinePath.Register(InstallDir, machine: false);

            Directory.CreateDirectory(StartMenuDir);
            CreateShortcut(StartMenuLnk, InstallExe);
            if (wantDesktop)
                CreateShortcut(DesktopLnk, InstallExe);

            string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "";

            using (var key = Registry.CurrentUser.CreateSubKey(@"Software\KillerNotes"))
            {
                key.SetValue("Installed",   1);
                key.SetValue("InstallPath", InstallExe);
                key.SetValue("Version",     version);
            }

            using (var key = Registry.CurrentUser.CreateSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall\KillerNotes"))
            {
                key.SetValue("DisplayName",          AppName);
                key.SetValue("DisplayVersion",       version);
                key.SetValue("Publisher",            "Steve the Killer");
                key.SetValue("InstallLocation",      InstallDir);
                key.SetValue("DisplayIcon",          $"{InstallExe},0");
                key.SetValue("UninstallString",      $"\"{InstallExe}\" /uninstall");
                key.SetValue("QuietUninstallString", $"\"{InstallExe}\" /uninstall-silent");
                key.SetValue("NoModify",             1);
                key.SetValue("NoRepair",             1);
            }
        }

        private static void ShowInstallError(string message)
        {
            var dialog = new Controls.ConfirmDialog(AppName, message,
                Current.TryFindResource("Str_Btn_OK") as string ?? "OK", notice: true)
            { WindowStartupLocation = WindowStartupLocation.CenterScreen };
            if (Current.MainWindow?.IsVisible == true) dialog.Owner = Current.MainWindow;
            dialog.ShowDialog();
        }

        private static void CreateShortcut(string lnkPath, string targetPath)
        {
            // Reflection over IDispatch instead of `dynamic` - avoids needing the
            // Microsoft.CSharp runtime binder reference this project doesn't carry.
            try
            {
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType is null) return;
                object shell = Activator.CreateInstance(shellType)!;
                object shortcut = shellType.InvokeMember("CreateShortcut",
                    BindingFlags.InvokeMethod, null, shell, [lnkPath])!;
                var sc = shortcut.GetType();
                sc.InvokeMember("TargetPath", BindingFlags.SetProperty,
                    null, shortcut, [targetPath]);
                sc.InvokeMember("WorkingDirectory", BindingFlags.SetProperty,
                    null, shortcut, [Path.GetDirectoryName(targetPath)!]);
                sc.InvokeMember("Save", BindingFlags.InvokeMethod,
                    null, shortcut, null);
            }
            catch { /* best-effort */ }
        }

        // Uninstall (Add/Remove Programs). Removes the installed exe, shortcuts, file
        // associations, and registry entries. The notes databases in %APPDATA%\KillerNotes
        // are user data and are deliberately KEPT.
        // Null when this copy is the one to uninstall; otherwise the exit code to end with, which is
        // the elevated copy's own, so a caller without admin rights hears about a busy app or a
        // declined prompt instead of a success with nothing removed.
        private static int? RelaunchMachineUninstallElevatedIfNeeded(bool machine, bool silent)
        {
            if (!machine) return null;
            string exe;
            try
            {
                using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
                var principal = new System.Security.Principal.WindowsPrincipal(identity);
                if (principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
                    return null;
                exe = Process.GetCurrentProcess().MainModule!.FileName;
            }
            catch (Exception ex)
            {
                return ReportElevateFailure(silent, ex);
            }
            return RunElevatedUninstall(exe, silent, Process.GetCurrentProcess().Id, StartAndWait);
        }

        private static int StartAndWait(ProcessStartInfo info)
        {
            using var process = Process.Start(info);
            if (process == null) return KillerFamily.Deployment.InstallerExitCodes.Failure;
            process.WaitForExit();
            return process.ExitCode;
        }

        private const string LauncherSwitch = "/launcher:";

        /// <summary>The copy that asked for elevation. It is the same exe and it waits here for the
        /// result, so the elevated copy must not count it as a copy left running.</summary>
        internal static int? LauncherId(string[] args)
        {
            foreach (string arg in args)
                if (arg.StartsWith(LauncherSwitch, StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(arg.Substring(LauncherSwitch.Length), out int id))
                    return id;
            return null;
        }

        /// <summary>How the deferred cleanup script is started. It may run elevated, so cmd comes from
        /// System32 by full path, /d skips the user's AutoRun, and the working folder is System32, so
        /// nothing the signed-in user can write is searched first.</summary>
        internal static ProcessStartInfo UninstallCleanupStart(string bat)
        {
            string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
            return new ProcessStartInfo(Path.Combine(system, "cmd.exe"), $"/d /c \"{bat}\"")
            {
                WindowStyle      = ProcessWindowStyle.Hidden,
                UseShellExecute  = true,
                WorkingDirectory = system,
            };
        }

        internal static int RunElevatedUninstall(string exe, bool silent, int launcher, Func<ProcessStartInfo, int> run)
        {
            try
            {
                return run(new ProcessStartInfo(exe, (silent ? "/uninstall-silent " : "/uninstall ") + LauncherSwitch + launcher)
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System),
                });
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                // UAC was declined. Leave the installation untouched.
                return KillerFamily.Deployment.InstallerExitCodes.Cancelled;
            }
            catch (Exception ex)
            {
                return ReportElevateFailure(silent, ex);
            }
        }

        private static int ReportElevateFailure(bool silent, Exception ex)
        {
            if (silent) Console.Error.WriteLine($"Uninstall could not request administrator access:\n{ex.Message}");
            else ShowInstallError(string.Format((string)Current.FindResource("Str_Dlg_UninstallElevateFailed"), ex.Message));
            return KillerFamily.Deployment.InstallerExitCodes.FromException(ex);
        }

        /// <summary>Takes out the install markers. A per-user uninstall deletes the marker VALUES, not
        /// the key: the Settings subkey (data folder, active database, backups) lives under the same
        /// key and outlives the install.</summary>
        internal static void RemoveInstallMarkers(RegistryKey hive, string path, bool machine)
        {
            if (machine) { hive.DeleteSubKeyTree(path, throwOnMissingSubKey: false); return; }
            using var key = hive.OpenSubKey(path, writable: true);
            key?.DeleteValue("Installed", throwOnMissingValue: false);
            key?.DeleteValue("InstallPath", throwOnMissingValue: false);
            key?.DeleteValue("Version", throwOnMissingValue: false);
        }

        private static readonly string[] InstalledFiles =
            { ExeName, @"icons\kn-note.ico", @"icons\kn-db.ico", @"icons\kn-text.ico", @"icons\kn-markdown.ico", @"icons\kn-html.ico" };

        /// <summary>The installed files and whatever an interrupted update left beside them, which
        /// would otherwise keep the folder.</summary>
        private static string[] FilesToRemove(string directory) =>
            [.. InstalledFiles, .. Services.ExecutableDeployment.UninstallLeftovers(directory, ExeName)];

        /// <summary>The retryable result, saying what actually stands in the way. Windows' own text for
        /// this code talks about another installation, and the tray keeps the app running unseen.</summary>
        private static System.ComponentModel.Win32Exception StillRunning() => new(KillerFamily.Deployment.InstallerExitCodes.Busy,
            Current?.TryFindResource("Str_Dlg_AppRunning") as string ?? "KillerNotes is still running. Close it and try again.");

        private static int Uninstall(bool silent, int? launcher)
        {
            bool machine = string.Equals(Process.GetCurrentProcess().MainModule?.FileName,
                                         MachineExe, StringComparison.OrdinalIgnoreCase);
            if (RelaunchMachineUninstallElevatedIfNeeded(machine, silent) is { } relaunched) return relaunched;

            string startMenuDir = machine
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppName)
                : StartMenuDir;
            string targetDir = machine ? MachineDir : InstallDir;

            // A running copy keeps its exe open, so the cleanup below could not delete it and would leave
            // an orphan exe with no Add/Remove entry. Nothing is removed; the code is the retryable one.
            if (IsRunningElsewhere(Path.Combine(targetDir, ExeName), launcher))
            {
                ReportUninstallFailure(silent, StillRunning().Message);
                return KillerFamily.Deployment.InstallerExitCodes.Busy;
            }

            if (!silent)
            {
                var confirm = new Controls.ConfirmDialog(
                    (string)Current.FindResource("Str_Dlg_UninstallConfirm"),
                    (string)Current.FindResource("Str_Dlg_UninstallKeepNotes"),
                    (string)Current.FindResource("Str_Btn_Uninstall")) { WindowStartupLocation = WindowStartupLocation.CenterScreen };
                confirm.ShowDialog();
                if (!confirm.Confirmed) return KillerFamily.Deployment.InstallerExitCodes.Success;
            }

            // The cleanup script is written before anything is removed, so a failure here removes nothing.
            string bat;
            try { bat = Services.UninstallScript.Write(Services.UninstallScript.Build(targetDir, FilesToRemove(targetDir), removeFolder: machine), machine); }
            catch (Exception ex)
            {
                ReportUninstallFailure(silent, ex.Message);
                return KillerFamily.Deployment.InstallerExitCodes.FromException(ex);
            }

            // Self-delete: deferred via cmd batch so the EXE can exit first. Started before anything is
            // removed, so a cmd that will not start leaves the installation whole; the script keeps
            // trying the exe until this copy has finished the removal below and exited.
            try
            {
                Process.Start(UninstallCleanupStart(bat));
            }
            catch (Exception ex)
            {
                try { File.Delete(bat); } catch { }
                if (machine) try { Directory.Delete(Path.GetDirectoryName(bat)!, recursive: false); } catch { }
                ReportUninstallFailure(silent, ex.Message);
                return KillerFamily.Deployment.InstallerExitCodes.FromException(ex);
            }

            try { File.Delete(Path.Combine(startMenuDir, $"{AppName}.lnk")); } catch { }
            try { Directory.Delete(startMenuDir, recursive: false); } catch { }
            if (!machine) try { File.Delete(DesktopLnk); } catch { }
            Services.CommandLinePath.Unregister(targetDir, machine);
            try { Services.StartupEntry.RemoveFor(targetDir); } catch { }

            // Delete only the scope represented by the executable Add/Remove Programs launched.
            var hive = machine ? Registry.LocalMachine : Registry.CurrentUser;
            try { RemoveInstallMarkers(hive, @"Software\KillerNotes", machine); } catch { }
            try { hive.DeleteSubKeyTree(
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall\KillerNotes"); } catch { }

            // Drop the associations from the same scope that installed them. A machine
            // uninstall also removes the HKCU shadow this account may carry from an older
            // per-user registration.
            if (machine) UnregisterFileAssociations(Registry.LocalMachine);
            UnregisterFileAssociations(Registry.CurrentUser);

            SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            return KillerFamily.Deployment.InstallerExitCodes.Success;
        }

        private static void ReportUninstallFailure(bool silent, string message)
        {
            if (silent) Console.Error.WriteLine(message);
            else ShowInstallError(message);
        }

        // ============================================================
        // Preference store  (Software\KillerNotes\Settings)
        // Mirrors KillerPDF/KillerScan: simple per-user string settings, used by
        // ThemeManager (theme + accent) and Chrome.cs (window placement).
        // ============================================================

        internal static string? GetSetting(string name)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\KillerNotes\Settings");
                return key?.GetValue(name) as string;
            }
            catch { return null; }
        }

        internal static void SetSetting(string name, string value)
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(@"Software\KillerNotes\Settings");
                key?.SetValue(name, value);
            }
            catch { /* best-effort */ }
        }

        internal static void RemoveSetting(string name)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\KillerNotes\Settings", writable: true);
                key?.DeleteValue(name, throwOnMissingValue: false);
            }
            catch { /* best-effort */ }
        }
    }
}
