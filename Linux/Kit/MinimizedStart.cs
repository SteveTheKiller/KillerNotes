using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace KillerFamily.Windowing;

/// <summary>
/// Starting at login with the window put away, the Linux half of Services/StartupRegistration.cs. The window never flashes
/// up, and one that was closed maximized is maximized again at its first restore. Call it after the window has its saved
/// place and before it is shown.
/// </summary>
internal static class MinimizedStart
{
    /// <summary>Wayland has no window to put away before it is shown, so there it is asked once more after opening.</summary>
    internal static void StartMinimized(Avalonia.Controls.Window window, bool wayland)
    {
        bool maximized = window.WindowState == WindowState.Maximized, restored = false, opening = wayland;
        window.WindowState = WindowState.Minimized;
        window.Opened += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            opening = false;
            if (window.WindowState != WindowState.Minimized && !restored) window.WindowState = WindowState.Minimized;
        });
        void Changed(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property != Avalonia.Controls.Window.WindowStateProperty || window.WindowState == WindowState.Minimized) return;
            if (!window.IsVisible || opening) return;   // the desktop's own first show, or its maximizing under Wayland, not a restore
            restored = true;
            window.PropertyChanged -= Changed;
            if (maximized && window.WindowState == WindowState.Normal) window.WindowState = WindowState.Maximized;
        }
        window.PropertyChanged += Changed;
    }
}
