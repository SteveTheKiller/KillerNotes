// The window's own Linux half: Chrome.cs and Chrome.Extras.cs, whose Windows versions are Win32 calls.
using System.Windows.Input;
using Avalonia.VisualTree;
using KillerNotes.Controls;
using KillerNotes.Services;

namespace KillerNotes.Shell;

public partial class MainWindow
{
    // Every Avalonia control has a Theme of its own. With this one in its place, Theme.Dark means the app's themes.
    private static new Theme Theme => ThemeManager.Current;

    private void InitializeLinux()
    {
        WindowDecorations = Avalonia.Controls.WindowDecorations.None;
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Antialias);   // gray smoothing, as the Windows app draws
        HookEvents();
        _ = (SidebarCol, RailCol, NewNoteCol, GutterCol, EditorCol, PreviewDividerCol, PreviewCol, OutlineCol);
        TitleIcon.Source = AppIcon.Main;
        using (var icon = Avalonia.Platform.AssetLoader.Open(new Uri("avares://KillerNotes/Resources/kn-icon.ico"))) Icon = new WindowIcon(icon);
        NotesTitleBar.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || InChrome(e.Source as Visual)) return;
            if (e.ClickCount == 2) MaximizeBtn_Click(this, new RoutedEventArgs());
            else BeginMoveDrag(e);
        };
        InitializeSystemMenu();
        HoldSessionForHeldEdits();
    }

    /// <summary>Every menu shows its shortcuts as it opens, as MenuPlacement.cs has them do on Windows.</summary>
    private static void HookContextMenuPlacement() =>
        MenuBase.OpenedEvent.AddClassHandler<ContextMenu>((menu, _) => DescribeMenuShortcuts(menu));

    private static bool InChrome(Visual? at)
    {
        for (; at != null; at = at.GetVisualParent())
            if (at is StyledElement e && Wpf.GetInChrome(e)) return true;
        return false;
    }

    // Avalonia gives no field to a named column, and the dock moves these about, so they are taken once, where the
    // XAML has them.
    private ColumnDefinition SidebarCol => field ??= ScaleHost.ColumnDefinitions[0];
    private ColumnDefinition RailCol => field ??= SidebarHost.ColumnDefinitions[1];
    private ColumnDefinition NewNoteCol => field ??= SidebarToolbar.ColumnDefinitions[0];
    private ColumnDefinition GutterCol => field ??= EditorArea.ColumnDefinitions[0];
    private ColumnDefinition EditorCol => field ??= EditorArea.ColumnDefinitions[1];
    private ColumnDefinition PreviewDividerCol => field ??= EditorArea.ColumnDefinitions[2];
    private ColumnDefinition PreviewCol => field ??= EditorArea.ColumnDefinitions[3];
    private ColumnDefinition OutlineCol => field ??= EditorArea.ColumnDefinitions[4];

    // Asked before the tray's Exit. The open note must save first; when it cannot, the window comes back to show why.
    private bool TrayCanExit()
    {
        if (SaveCurrentNote(refreshList: false)) return true;
        _tray.ShowWindow();
        return false;
    }

    /// <summary>The launcher entry's Exit, the same as the tray's.</summary>
    internal void ExitForGood() => _tray.Exit();

    private void MainWindow_SourceInitialized(object? sender, EventArgs e) => KillerFamily.Windowing.WorkAreaFit.Fit(this);
    /// <summary>The window's place is saved as it closes, because a closed window no longer knows where it was. The event comes
    /// after OnClosing (Shell/Notes.EmptyState.cs), which can call the close off. An override here would hide that one: C# skips
    /// overrides when it looks up base.OnClosing, and finds the kit's empty one.</summary>
    private void InitChromeExtras() => Closing += (_, e) => { if (!e.Cancel) WindowPlacement.Save(this, ThemeManager.SetSetting); };
    private static void ApplyCornerState() { }                // the window manager draws the corners
    internal static void ApplyThemeBorder(Window _) { }       // and the frame
    private void ApplyGrainTexture() => GrainTexture.Apply(this, "GrainBrush", "TitleGrainBrush", "ToolbarGrainBrush", "StatusGrainBrush", "FlyoutGrainBrush");
    private void FadeInContent() => Anim.FadeIn(RootGrid);

    private void RestoreWindowPlacement() => WindowPlacement.Restore(this, ThemeManager.GetSetting);

    // ---- Caption buttons ----

    private bool _closeFadeComplete;

    private void MinimizeBtn_Click(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void MaximizeBtn_Click(object? sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void CloseBtn_Click(object? sender, RoutedEventArgs e) => Close();

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (MaximizeBtn == null) return;
        bool maximized = WindowState == WindowState.Maximized;
        SetMaximizeGlyph(MaximizeBtn, char.ConvertFromUtf32(maximized ? 0xE923 : 0xE922));
        MaximizeBtn.ToolTip = FindResource(maximized ? "Str_Sys_Restore" : "Str_Sys_Maximize");
    }

    // 98SE draws its box beside the glyph, so there only the glyph's own text changes.
    private static void SetMaximizeGlyph(Button button, string glyph)
    {
        if (button.Content is null or string) { button.Content = glyph; return; }
        foreach (var text in (button.Content as Visual)?.GetVisualDescendants().OfType<TextBlock>() ?? [])
            if (text.Text is { Length: 1 } was && was[0] is (char)0xE922 or (char)0xE923) text.Text = glyph;
    }

    private void Hyperlink_RequestNavigate(object? sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        e.Handled = true;
    }

    private void ResizeGrip_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (WindowState != WindowState.Normal || e.Pressed == null) return;
        e.Handled = true;
        BeginResizeDrag(FlowDirection == FlowDirection.RightToLeft ? WindowEdge.SouthWest : WindowEdge.SouthEast, e.Pressed);
    }

    private void Toolbar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.Pressed == null) return;
        e.Handled = true;
        BeginMoveDrag(e.Pressed);
    }

    // ---- Full screen (F11): the window covers the panel too, and nothing of it is hidden ----

    private WindowState _preFullscreen = WindowState.Normal;
    private bool _fullscreen => WindowState == WindowState.FullScreen;

    private void ToggleFullscreen()
    {
        if (_fullscreen) { LeaveFullscreen(); return; }
        _preFullscreen = WindowState == WindowState.Minimized ? WindowState.Normal : WindowState;
        WindowState = WindowState.FullScreen;
    }

    private void LeaveFullscreen()
    {
        if (_fullscreen) WindowState = _preFullscreen;
    }

    // ---- Logging out with held edits ----

    /// <summary>Edits held through a lock are only in memory, so a logout that would lose them is refused and the
    /// window says why, as KeepSessionForHeldEdits does on Windows.</summary>
    private void HoldSessionForHeldEdits()
    {
        if (Application.Current?.ApplicationLifetime is not Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop) return;
        desktop.ShutdownRequested += (_, e) =>
        {
            if (e.Cancel || !_heldEdits.Any || _quitAccepted) return;
            e.Cancel = true;
            _tray.ShowWindow();
            StatusText.Text = Loc("Str_St_SessionHeld");
        };
    }
}
