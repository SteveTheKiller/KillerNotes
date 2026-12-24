using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The menus of the rail open beside it, inside the window, whichever way the language reads.</summary>
    public sealed class RightToLeftMenuTests
    {
        [Theory]
        [InlineData("ThemeButton", "en-US")]
        [InlineData("ThemeButton", "fa-IR")]
        [InlineData("LangButton", "en-US")]
        [InlineData("LangButton", "fa-IR")]
        public Task AMenuOfTheRailOpensBesideIt(string name, string language) => RealWindow.Run(async real =>
        {
            var before = LocaleManager.Current;
            var button = real.Named<Button>(name);
            var menu = button.ContextMenu ?? throw new InvalidOperationException($"{name} has no menu.");
            try
            {
                Speak(language == "fa-IR" ? Locale.FaIR : Locale.EnUS);
                await Task.Delay(300);
                real.Settle();
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await real.Until(() => menu.IsOpen && menu.Bounds.Width > 0, "the menu");
                for (int i = 0; i < 15; i++) { real.Settle(); await Task.Delay(20); }
                Rect card = OnScreen(menu), beside = OnScreen(button), window = OnScreen(real.Window);
                real.Shoot($"rtl-{name}-{language}");
                if (TopLevel.GetTopLevel(menu) is { } top && top != real.Window) RealWindow.Shoot($"rtl-{name}-{language}-menu", top);

                const double halo = 24;   // room for the shadow around the card, which may lie over the rail
                string where = $"menu {card}, button {beside}, window {window}";
                Assert.True(card.Left >= window.Left - halo && card.Right <= window.Right + halo, where);
                double apart = language == "fa-IR" ? beside.Left - card.Right : card.Left - beside.Right;
                Assert.True(apart >= -halo && apart <= halo, $"{apart} apart, {where}");
            }
            finally
            {
                menu.Close();
                Speak(before);
            }

            // What the language menu does with a pick.
            void Speak(Locale spoken)
            {
                LocaleManager.Apply(spoken);
                (typeof(Shell.MainWindow).GetMethod("LanguageChanged", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    ?? throw new MissingMethodException("LanguageChanged")).Invoke(real.Window, null);
                real.Settle();
            }

            // Its own left side is the right one on screen for a control that reads right to left.
            static Rect OnScreen(Control shown) => new Rect(shown.PointToScreen(default).ToPoint(1),
                shown.PointToScreen(new Point(shown.Bounds.Width, shown.Bounds.Height)).ToPoint(1)).Normalize();
        });
    }
}
