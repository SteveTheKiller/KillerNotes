using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The arrow keys walk the cards of the rail, which open with the keyboard on the card and not on a row.</summary>
    public sealed class MenuArrowKeyTests
    {
        [Fact]
        public Task TheyWalkTheLanguages() => In("LangButton", "en-US", (press, menu) =>
        {
            var row = press(Key.Down)!;
            Assert.Equal(Locale.EnUS, row.Tag);   // the one that's in use, then on from there
            var ring = TopLevel.GetTopLevel(menu)!.GetVisualDescendants().OfType<Control>().First(c => c.GetType().Name == "FocusRing" && c.IsEffectivelyVisible);
            Assert.Equal(new Point(-8, 0), ring.TranslatePoint(new Point(), row));   // around the row that lights up under the mouse, not through its circle
            Assert.Equal(Locale.Ar, press(Key.Down)?.Tag);
            Assert.Equal(Locale.KoKR, press(Key.Right)?.Tag);
            Assert.Equal(Locale.KkKZ, press(Key.Up)?.Tag);
            Assert.Equal(Locale.EnUS, press(Key.Left)?.Tag);
            press(Key.Right);
            Assert.Equal(Locale.EnUS, LocaleManager.Current);   // going there doesn't pick it
            Assert.Equal(Locale.KkKZ, press(Key.Space)?.Tag);
            Assert.Equal(Locale.KkKZ, LocaleManager.Current);
            Assert.True(menu.IsOpen);
        });

        [Fact]
        public Task RightGoesRightInACardThatReadsFromTheRight() => In("LangButton", "fa-IR", (press, _) =>
        {
            Assert.Equal(Locale.FaIR, press(Key.Down)?.Tag);
            var left = press(Key.Left)?.Tag;   // the second column is the left one here
            Assert.NotEqual(Locale.FaIR, left);
            Assert.Equal(left, press(Key.Left)?.Tag);
            Assert.Equal(Locale.FaIR, press(Key.Right)?.Tag);
        });

        [Fact]
        public Task TheyWalkTheThemes() => In("ThemeButton", "en-US", (press, menu) =>
        {
            var first = press(Key.Down);
            Assert.True(first is RadioButton { IsChecked: true }, $"{first}");
            Assert.NotEqual(first, press(Key.Up) ?? press(Key.Down));
        });

        private static Task In(string name, string language, Action<Func<Key, Control?>, ContextMenu> check) => RealWindow.Run(async real =>
        {
            var before = LocaleManager.Current;
            var button = real.Named<Button>(name);
            var menu = button.ContextMenu!;
            try
            {
                Speak(language == "fa-IR" ? Locale.FaIR : Locale.EnUS);
                await Task.Delay(300);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await real.Until(() => menu.IsOpen && menu.Bounds.Width > 0, "the menu");
                for (int i = 0; i < 15; i++) { real.Settle(); await Task.Delay(20); }
                check(key =>
                {
                    var top = TopLevel.GetTopLevel(menu)!;
                    top.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
                    top.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
                    real.Settle();
                    return top.FocusManager!.GetFocusedElement() as Control;
                }, menu);
                if (TopLevel.GetTopLevel(menu) is { } shown) RealWindow.Shoot($"arrows-{name}-{language}", shown);
            }
            finally
            {
                menu.Close();
                Speak(before);
            }

            void Speak(Locale spoken)
            {
                LocaleManager.Apply(spoken);
                typeof(Shell.MainWindow).GetMethod("LanguageChanged", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(real.Window, null);
                real.Settle();
            }
        });
    }
}
