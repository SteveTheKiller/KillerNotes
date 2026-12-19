using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using KillerNotes.Services;

namespace KillerNotes;

public partial class App : Application
{
    internal static string[] Args = [];
    /// <summary>Started with --quick-note, as the desktop file's Quick note action does.</summary>
    internal static bool PendingQuickNote => QuickCapture.IsQuickNoteLaunch(Args);
    /// <summary>The file the app was started with, opened once the notepad is (Sharing.cs).</summary>
    internal static string? PendingOpenFile = null;
    /// <summary>The package puts the app in place, so there is no portable copy that could install itself.</summary>
    internal static bool IsPortable() => false;
    internal static bool InstallAndRelaunch(bool wantDesktop) => false;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        AppTheme.Configure();
        ThemeManager.Initialize();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new Window
            {
                Title = "KillerNotes",
                Width = 1100,
                Height = 720,
                Content = new Surface.NoteSurface(Documents.MarkdownNote.ToNote("")),
            };
        base.OnFrameworkInitializationCompleted();
    }
}

/// <summary>Not called Program: the command line's own Program is compiled in too, and the window calls it.</summary>
internal static class Startup
{
    [STAThread]
    private static int Main(string[] args)
    {
        App.Args = args;
        App.PendingOpenFile = args.FirstOrDefault(File.Exists) is { } file ? Path.GetFullPath(file) : null;
        return AppBuilder.Configure<App>().UsePlatformDetect().With(new FontManagerOptions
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
        }).StartWithClassicDesktopLifetime(args);
    }
}
