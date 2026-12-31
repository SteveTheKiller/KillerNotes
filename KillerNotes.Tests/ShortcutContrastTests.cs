using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerFamily.Accessibility;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>The shortcut list and the keyboard map have the colors they were made in, so they are made again when a
    /// contrast theme of Windows comes on while the app runs.</summary>
    [Collection("Application resources")]
    public sealed class ShortcutContrastTests
    {
        [Theory]
        [InlineData("list")]
        [InlineData("keyboard")]
        public void TheOpenViewIsMadeAgainWhenTheColorsOfWindowsChange(string view) => CardColorBehaviorTests.WithShell((window, _) =>
        {
            typeof(MainWindow).GetMethod("ApplyShortcutView", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [view == "keyboard", false]);
            ((FrameworkElement)window.FindName("ShortcutsOverlay")).Visibility = Visibility.Visible;
            object[] Made() => view == "list" ? [.. ((ItemsControl)window.FindName("ShortcutColLeft")).Items.Cast<object>()]
                : [.. ((Panel)window.FindName("ShortcutKeyboardHost")).Children.Cast<object>()];
            object[] before = Made();
            Assert.NotEmpty(before);

            HighContrastResources.RefreshSystemColors();
            window.Dispatcher.Invoke(new Action(() => { }), DispatcherPriority.ApplicationIdle);

            object[] after = Made();
            Assert.Equal(before.Length, after.Length);
            Assert.Empty(before.Intersect(after));
        });
    }
}
