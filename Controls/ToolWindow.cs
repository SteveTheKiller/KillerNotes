using System;
using System.Windows;
using KillerFamily.Windowing;

namespace KillerNotes.Controls
{
    /// <summary>
    /// The dictation and sketch pads: free windows beside the main one. An owned window sits permanently above its
    /// owner, so the notes could never be brought over an open pad. What Owner would do is done here: a pad opens at the
    /// app's size in the middle of the main window, and closes with it.
    /// </summary>
    internal static class ToolWindow
    {
        /// <summary>Call it in the pad's constructor, once it has its size, its limits and its content.</summary>
        internal static void OpenOver(Window pad, Window? owner)
        {
            DialogScale.Apply(pad, (FrameworkElement)pad.Content!, DialogScale.Of(owner), shrinks: true);
            if (DialogScale.Drawn(pad) != 1) pad.Loaded += (_, _) => WorkAreaFit.Fit(pad, keepMargin: false);
            if (owner == null) { pad.WindowStartupLocation = WindowStartupLocation.CenterScreen; return; }

            pad.WindowStartupLocation = WindowStartupLocation.Manual;
            Rect r = owner.WindowState == WindowState.Maximized
                ? SystemParameters.WorkArea
                : new Rect(owner.Left, owner.Top,
                           owner.ActualWidth > 0 ? owner.ActualWidth : owner.Width,
                           owner.ActualHeight > 0 ? owner.ActualHeight : owner.Height);
            pad.Left = r.Left + (r.Width - pad.Width) / 2;
            pad.Top = r.Top + (r.Height - pad.Height) / 2;
            void OwnerClosed(object? sender, EventArgs args) => pad.Close();
            owner.Closed += OwnerClosed;
            pad.Closed += (_, _) => owner.Closed -= OwnerClosed;
        }
    }
}
