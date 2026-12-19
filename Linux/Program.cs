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
    /// <summary>Started with --quick-note, as the desktop file's Quick note action does.</summary>
    internal static bool PendingQuickNote => QuickCapture.IsQuickNoteLaunch(Args);
    /// <summary>The file the app was started with, opened once the notepad is (Sharing.cs).</summary>
    internal static string? PendingOpenFile = null;
    /// <summary>The package puts the app in place, so there is no portable copy that could install itself.</summary>
    internal static bool IsPortable() => false;
    internal static bool InstallAndRelaunch(bool wantDesktop) => false;

    private static readonly string[] Opens = [".kndb", ".knote", ".md", ".markdown", ".txt", ".rtf", ".log", ".html", ".htm"];
    /// <summary>The full path of a file the app opens, because a second launch hands it to a copy running in another folder.</summary>
    internal static string? FileFrom(IEnumerable<string> args) =>
        args.FirstOrDefault(a => !a.StartsWith('-') && File.Exists(a) && Opens.Contains(Path.GetExtension(a).ToLowerInvariant())) is { } file ? Path.GetFullPath(file) : null;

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
        Features.Security.IdleClock.Watch();
        KillerFamily.Accessibility.AccessibleControls.Initialize();
        KillerFamily.Theming.AccentShadow.Initialize();
        KillerFamily.Layout.ShortcutHints.Initialize(GetSetting, SetSetting);
        AppTheme.MigrateSavedTheme();
        ThemeManager.Initialize();
        // The order App.xaml merges them in: the theme first, then these.
        Resources.MergedDictionaries.Add((IResourceProvider)AvaloniaXamlLoader.Load(new Uri("avares://KillerNotes/Controls/Controls.xaml")));
        Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("pack://application:,,,/Strings/en-US.xaml") });
        Resources.MergedDictionaries.Add((IResourceProvider)AvaloniaXamlLoader.Load(new Uri("avares://KillerNotes/Controls/AppStyles.xaml")));
        LocaleManager.Initialize();
        FilmGrain.Initialize();
        if (Args.Contains("--demo", StringComparer.OrdinalIgnoreCase)) StartDemo();
        else ClearLeftovers();

        var window = new Shell.MainWindow();
        ((IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!).MainWindow = window;
        // Wayland has no window to put away before it is shown.
        if (Args.Contains(KillerFamily.Deployment.StartupRegistration.MinimizedArgument) || PendingQuickNote)
            window.Opened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => window.WindowState = WindowState.Minimized);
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
    [STAThread]
    private static int Main(string[] args)
    {
        // WPF registers pack: addresses; the shared files name their theme files and fonts with them.
        if (!UriParser.IsKnownScheme("pack")) UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);
        if (KillerFamily.CommandLine.CommandLineEntry.GetArguments(args, Cli.Program.Commands) is { } command) return Cli.Program.Main(command);

        App.Args = args;
        App.PendingOpenFile = App.FileFrom(args);
        bool exit = args is [App.Exit];
        // Two programs on one notepad are two writers, so a second launch hands over and leaves. A demo has its own notepad.
        if (!args.Contains("--demo", StringComparer.OrdinalIgnoreCase) && !App.Claim())
            return App.HandOver(exit ? App.Exit : App.PendingQuickNote ? QuickCapture.PipeMessage : App.PendingOpenFile ?? "") ? 0 : 1;
        if (exit) return 0;   // nothing was running

        // WPF lets a button draw outside its own box; Avalonia cuts it off there (theme radios sit 8 px to the left).
        Visual.ClipToBoundsProperty.OverrideDefaultValue<Avalonia.Controls.Button>(false);
        // A WPF list takes the keyboard itself, so a dialog can open with its results ready for the arrows and Enter.
        Avalonia.Input.InputElement.FocusableProperty.OverrideDefaultValue<Avalonia.Controls.ListBox>(true);

        var app = AppBuilder.Configure<App>().UsePlatformDetect().With(new FontManagerOptions
        {
            DefaultFamilyName = "avares://KillerNotes/Fonts/#Killer Sans UI",
            // The Windows faces the themes name, as their closest faces here.
            FontFamilyMappings = new Dictionary<string, Avalonia.Media.FontFamily>
            {
                ["Segoe MDL2 Assets"] = new("avares://KillerNotes/Fonts/#Killer Icons"),
                ["Marlett"] = new("avares://KillerNotes/Fonts/#Killer Icons"),
                ["Segoe UI"] = new("avares://KillerNotes/Fonts/#Killer Sans UI"),
                ["Microsoft Sans Serif"] = new("Liberation Sans"), ["Consolas"] = new("Liberation Mono"), ["Courier New"] = new("Liberation Mono"),
            },
        }).LogToTrace(Avalonia.Logging.LogEventLevel.Warning);
        System.Diagnostics.Trace.Listeners.Add(new System.Diagnostics.TextWriterTraceListener(Console.Error));
        if (OperatingSystem.IsLinux())
            app = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 } && !args.Contains("--x11")
                // The app id names the menu entry, so the dock groups the window under KillerNotes' icon.
                ? app.With(new WaylandPlatformOptions { GlProfiles = [], ForceDrawnDecorations = true, AppId = PortalHotkeys.AppId }).UseWayland()
                : app.With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Software] });
        return app.StartWithClassicDesktopLifetime(args);
    }
}
