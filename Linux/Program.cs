using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using KillerNotes.Services;

namespace KillerNotes;

public partial class App : Application
{
    internal static string[] Args = [];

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

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        App.Args = args;
        return AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().StartWithClassicDesktopLifetime(args);
    }
}
