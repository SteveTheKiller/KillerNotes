using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using KillerNotes.Services;

namespace KillerNotes;

/// <summary>The Linux half of App.xaml.cs. Installing, updating and file types belong to the package here.</summary>
public partial class App : Application
{
    private const string AppName = "KillerNotes";
    internal static string[] Args = [];
    /// <summary>The window lives on Wayland, not X11 (Startup picks the backend).</summary>
    internal static bool OnWayland;
    /// <summary>Started with --quick-note, as the desktop file's Quick note action does.</summary>
    internal static bool PendingQuickNote => QuickCapture.IsQuickNoteLaunch(Args);
    /// <summary>Puts the window away before it is shown, so it never flashes up, and brings back a maximized window on
    /// the first restore, as Windows does (StartupRegistration.StartMinimized). Where the desktop shows it anyway
    /// (Wayland has no window to put away before it is shown), it is put away the moment it opens.</summary>
    internal static void StartMinimized(Avalonia.Controls.Window window)
    {
        bool maximized = window.WindowState == WindowState.Maximized, restored = false, opening = OnWayland;
        window.WindowState = WindowState.Minimized;
        window.Opened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            opening = false;
            if (window.WindowState != WindowState.Minimized && !restored) window.WindowState = WindowState.Minimized;
        });
        void Changed(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property != Avalonia.Controls.Window.WindowStateProperty || window.WindowState == WindowState.Minimized) return;
            if (!window.IsVisible || opening) return;   // the desktop's own first show, or its maximizing under Wayland, not a restore
            restored = true;
            window.PropertyChanged -= Changed;
            if (maximized && window.WindowState == WindowState.Normal) window.WindowState = WindowState.Maximized;
        }
        window.PropertyChanged += Changed;
    }

    /// <summary>The demo notepad's switch, in either spelling Windows takes (App.xaml.cs).</summary>
    internal static bool IsDemo(string[] args) => args.Any(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase) || a.Equals("/demo", StringComparison.OrdinalIgnoreCase));
    /// <summary>The file the app was started with, opened once the notepad is (Sharing.cs).</summary>
    internal static string? PendingOpenFile = null;
    /// <summary>The package puts the app in place, so there is no portable copy that could install itself.</summary>
    internal static bool IsPortable() => false;
    internal static bool InstallAndRelaunch(bool wantDesktop) => false;

    /// <summary>The full path of a file the app was started with, because a second launch hands it to a copy running in
    /// another folder. Any name will do: the desktop offers the app for all plain text, with an extension or without.</summary>
    internal static string? FileFrom(IEnumerable<string> args) =>
        args.FirstOrDefault(a => !a.StartsWith('-') && File.Exists(a)) is { } file ? Path.GetFullPath(file) : null;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        HookCrashLogging();
        AppTheme.Configure();
        LayoutDirection.Install();
        // A tooltip sits inside a margin that holds its shadow, so it moves back by that margin.
        ToolTip.HorizontalOffsetProperty.OverrideDefaultValue<Control>(-8);
        ToolTip.VerticalOffsetProperty.OverrideDefaultValue<Control>(14);
        ContentControl.ContentProperty.Changed.AddClassHandler<ToolTip>((tip, _) => KillerFamily.Layout.TooltipTextConverter.SetWrapContent(tip, true));
        KillerFamily.Compat.TreeExtensions.TrackInput();
        KillerFamily.Compat.SelectedText.Track();   // a closed list shows its choice in the new language
        if (OnWayland) { KillerFamily.Accessibility.ScreenReader.StartOnWayland(); KillerFamily.Compat.WaylandPointer.Start(); }
        Controls.AltDrag.Register();  // Alt+drag moves and sizes any window, as on Windows
        KillerFamily.Controls.WheelNotch.Register();   // a notch of the wheel goes as far as on Windows
        // An AppImage copy updates itself from this release asset; build/package-linux.ps1 gives it that name.
        KillerNotes.Services.LinuxUpdate.AppImageAsset = "KillerNotes-x86_64.AppImage";
        Features.Security.IdleClock.Watch();
        KillerFamily.Accessibility.AccessibleControls.Initialize();
        KillerFamily.Theming.AccentShadow.Initialize();
        KillerFamily.Layout.ShortcutHints.Initialize(GetSetting, SetSetting);
        AppTheme.MigrateSavedTheme();
        ThemeManager.Initialize();
        Controls.AnimationSwitch.Start();
        // The order App.xaml merges them in: the theme first, then these.
        Resources.MergedDictionaries.Add(System.Windows.ResourceDictionary.Load("Controls/Controls.xaml"));
        Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("pack://application:,,,/Strings/en-US.xaml") });
        Resources.MergedDictionaries.Add(System.Windows.ResourceDictionary.Load("Controls/AppStyles.xaml"));
        LocaleManager.Initialize();
        FilmGrain.Initialize();
        // Linux desktops give no contrast palette, so while the desktop asks for high contrast the app shows Black with
        // no grain and saves neither, and goes back to the saved theme the moment it stops asking.
        KillerFamily.Accessibility.DesktopContrast.Changed += () =>
        {
            System.Windows.SystemParameters.Changed(nameof(System.Windows.SystemParameters.HighContrast));
            ThemeManager.StandIn(KillerFamily.Accessibility.DesktopContrast.High ? Theme.Black : null);
        };
        KillerFamily.Accessibility.DesktopContrast.Watch();
        KillerNotes.Services.IconTheme.Watch();
        KillerNotes.Services.CursorTheme.PlaceTips();
        KillerNotes.Surface.NoteSurface.DragDistance = () => KillerFamily.Accessibility.DesktopInput.Current.DragDistance;
        if (IsDemo(Args)) StartDemo();
        else
        {
            ClearLeftovers();
            EngineHost.SyncMeans = Shell.MainWindow.WaysToSync();
        }

        var window = new Shell.MainWindow();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) desktop.MainWindow = window;
        // File window icons are read for the screen's own pixels, as Windows hands them out for its scale.
        window.Opened += (_, _) => KillerNotes.Services.IconTheme.Scale = window.RenderScaling;
        window.ScalingChanged += (_, _) => KillerNotes.Services.IconTheme.Scale = window.RenderScaling;
        if (Args.Contains(KillerFamily.Deployment.StartupRegistration.MinimizedArgument) || PendingQuickNote) StartMinimized(window);
        if (!Shell.MainWindow.DemoMode)
        {
            StartLaunchPipeServer();
            StartMcpPipeServer();
        }
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>A scratch notepad with made-up notes (DemoMode.cs). The real one is never touched.</summary>
    private static void StartDemo()
    {
        Shell.MainWindow.DemoMode = true;
        NoteStore.DemoDbFile = "demo-notes.db";
        string file = Path.Combine(NoteStore.DbDir, "demo-notes.db");
        try { foreach (string end in new[] { "", "-wal", "-shm" }) File.Delete(file + end); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        Shell.MainWindow.DemoFresh = !File.Exists(file);
    }

    /// <summary>Decrypted copies an earlier run could not remove. Only the one running copy may do this.</summary>
    private static void ClearLeftovers()
    {
        string temp = Shell.NoteDragData.DefaultTempRoot;
        Shell.NoteDragData.RemoveLeftovers(temp);
        Shell.NoteDragData.RemoveSharedRecordings(temp);
        VaultSnapshot.RemoveLeftovers(temp);
        DictationRecorder.SweepTempRecordings(temp, Path.GetTempPath());
    }
}

/// <summary>Not called Program: the command line's own Program is compiled in too, and the window calls it.</summary>
internal static class Startup
{
    /// <summary>What WPF's controls do that Avalonia's don't, set before the first one is made. The window tests start the app their own way and call this too.</summary>
    internal static void Defaults()
    {
        // WPF lets a button draw outside its own box; Avalonia cuts it off there (theme radios sit 8 px to the left).
        Visual.ClipToBoundsProperty.OverrideDefaultValue<Avalonia.Controls.Button>(false);
        // A WPF list takes the keyboard itself, so a dialog can open with its results ready for the arrows and Enter.
        Avalonia.Input.InputElement.FocusableProperty.OverrideDefaultValue<Avalonia.Controls.ListBox>(true);
        // The title of a note in the tabs' overflow list takes its color from the tab (NoteTabStrip.OverflowTitle).
        KillerFamily.Compat.BindingOperations.Reads<Shell.NoteTab>(nameof(Shell.NoteTab.TitleBrush), tab => tab.TitleBrush);
    }

    /// <summary>The app's own fonts, and the Windows faces the themes name as their closest faces here. One that is installed keeps its
    /// name: the system also picks it for scripts the app's own faces lack, and a stand-in without those letters would leave the text blank.</summary>
    internal static FontManagerOptions Fonts(IEnumerable<string> installed)
    {
        var own = installed.ToHashSet(StringComparer.OrdinalIgnoreCase);
        // A stand-in that isn't installed leaves code in the app's own proportional font.
        string code = new[] { "Liberation Mono", "DejaVu Sans Mono", "Noto Sans Mono", "Noto Mono", "Ubuntu Sans Mono", "Ubuntu Mono", "Adwaita Mono" }.FirstOrDefault(own.Contains) ?? "Liberation Mono";
        var faces = new Dictionary<string, Avalonia.Media.FontFamily>
        {
            ["Segoe UI"] = new("avares://KillerNotes/Fonts/#Killer Sans UI"),
            ["Microsoft Sans Serif"] = new("Liberation Sans"), ["Consolas"] = new(code), ["Courier New"] = new(code),
        };
        foreach (string name in faces.Keys.Where(own.Contains).ToList()) faces.Remove(name);
        faces["Segoe MDL2 Assets"] = faces["Marlett"] = new("avares://KillerNotes/Fonts/#Killer Icons");
        return new() { DefaultFamilyName = "avares://KillerNotes/Fonts/#Killer Sans UI", FontFamilyMappings = faces };
    }

    [System.Runtime.InteropServices.DllImport("libc.so.6", EntryPoint = "dlopen")]
    private static extern nint OpenLibrary(string path, int flags);

    /// <summary>Ties the text shaper that ships with the app to its own code. FreeType 2.14 loads the system's HarfBuzz for the whole process
    /// while fontconfig reads a font that isn't in its cache yet. A shaper still looking for its functions after that finds the system's, and the app crashes.</summary>
    private static void BindTextShaper()
    {
        const int now = 2;
        try { OpenLibrary(Path.Combine(AppContext.BaseDirectory, "libHarfBuzzSharp.so"), now); }
        catch (EntryPointNotFoundException) { }   // a C library from before 2.34, older than any FreeType that does this
    }

    [STAThread]
    private static int Main(string[] args)
    {
        if (OperatingSystem.IsLinux()) BindTextShaper();   // before anything looks for a font
        // WPF registers pack: addresses; the shared files name their theme files and fonts with them.
        if (!UriParser.IsKnownScheme("pack")) UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);
        if (KillerFamily.CommandLine.CommandLineEntry.GetArguments(args, Cli.Program.Commands) is { } command) return Cli.Program.Main(command);

        App.Args = args;
        App.PendingOpenFile = App.FileFrom(args);
        bool exit = args is [App.Exit];
        // Two programs on one notepad are two writers, so a second launch hands over and leaves. A demo has its own notepad.
        if (!App.IsDemo(args) && !App.Claim())
            return App.HandOver(exit ? App.Exit : App.PendingQuickNote ? QuickCapture.PipeMessage : DockList.From(args) ?? App.PendingOpenFile ?? "") ? 0 : 1;
        if (exit) return 0;   // nothing was running
        if (OperatingSystem.IsLinux()) MenuEntry.Keep();   // before the window, so the desktop knows its icon and list

        Defaults();
        var app = AppBuilder.Configure<App>().UsePlatformDetect().With(Fonts(SkiaSharp.SKFontManager.Default.GetFontFamilies()))
            .LogToTrace(Avalonia.Logging.LogEventLevel.Warning);
        System.Diagnostics.Trace.Listeners.Add(new System.Diagnostics.TextWriterTraceListener(Console.Error));
        if (OperatingSystem.IsLinux())
#pragma warning disable AVALONIA_WAYLAND_FORCE_CSD   // Avalonia may still rename it. A build with a newer Avalonia says so.
            app = (App.OnWayland = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 } && !args.Contains("--x11"))
                // The app id names the menu entry, so the dock groups the window under KillerNotes' icon.
                ? app.With(new WaylandPlatformOptions { GlProfiles = [], ForceDrawnDecorations = true, AppId = PortalHotkeys.AppId }).UseWayland()
                : app.With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Software] });
#pragma warning restore AVALONIA_WAYLAND_FORCE_CSD
        return app.StartWithClassicDesktopLifetime(args);
    }
}
