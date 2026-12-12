using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>The sidebar's chevron and the mentions strip's point where their panel goes. A right-to-left window
    /// puts each panel on its other side but draws the icon font's arrows as they are, so the arrows have to swap.</summary>
    [Collection("Application resources")]
    public sealed class SidebarChevronDirectionTests
    {
        private const string Left = "", Right = "";

        [Theory]
        [InlineData(false, Left, Right)]
        [InlineData(true, Right, Left)]
        public void TheSidebarChevronTurnsWithTheWindow(bool dockedRight, string english, string arabic)
            => CardColorBehaviorTests.WithShell((window, _) =>
        {
            var previous = LocaleManager.Current;
            LayoutDirection.Install();   // App.OnStartup does this
            var toggle = (Button)window.FindName("SidebarToggleBtn");
            void Click() => toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            try
            {
                LocaleManager.Apply(Locale.EnUS);
                typeof(KillerNotes.Shell.MainWindow).GetMethod("SelectSidebarSide",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(window, new object[] { dockedRight });
                string open = (string)toggle.Content;
                if (open != english) { Click(); open = (string)toggle.Content; }   // started collapsed
                Assert.Equal(english, open);

                // A live switch turns the arrow without another click, and folding the panel turns it round again.
                LocaleManager.Apply(Locale.Ar);
                Assert.Equal(FlowDirection.RightToLeft, window.FlowDirection);
                Assert.Equal(arabic, toggle.Content);
                Click();
                Assert.Equal(english, toggle.Content);
                LocaleManager.Apply(Locale.EnUS);
                Assert.Equal(arabic, toggle.Content);
            }
            finally { LocaleManager.Apply(previous); }
        });

        [Fact]
        public void TheMentionsChevronTurnsWithTheWindow() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            var previous = LocaleManager.Current;
            LayoutDirection.Install();
            var toggle = (Button)window.FindName("BacklinkCollapseBtn");
            try
            {
                LocaleManager.Apply(Locale.EnUS);
                string english = (string)toggle.Content;
                LocaleManager.Apply(Locale.HeIL);
                Assert.Equal(english == Left ? Right : Left, toggle.Content);
                LocaleManager.Apply(Locale.EnUS);
                Assert.Equal(english, toggle.Content);
            }
            finally { LocaleManager.Apply(previous); }
        });
    }
}
