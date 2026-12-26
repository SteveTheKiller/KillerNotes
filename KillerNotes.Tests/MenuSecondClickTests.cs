using System.Windows;
using System.Windows.Controls;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>A second click on a menu's own button closes the menu. The press closes it as a press anywhere else does,
    /// and the button's click must not open it again. Real clicks, so it needs a real desktop, like LanguageMenuTurnTests.</summary>
    [Collection("Application resources")]
    public sealed class MenuSecondClickTests
    {
        [Theory]
        [InlineData("ThemeButton")]
        [InlineData("LangButton")]
        [InlineData("NewMenuBtn")]
        [InlineData("SortBtn")]
        public void ASecondClickClosesTheMenuAndAThirdOpensIt(string name) => CardColorBehaviorTests.WithShell((window, _) =>
        {
            LanguageMenuTurnTests.ShowForClicks(window);
            var button = (Button)window.FindName(name);
            try
            {
                foreach (bool open in new[] { true, false, true })
                {
                    LanguageMenuTurnTests.Click(window, button);
                    LanguageMenuTurnTests.Wait(window, 1500);
                    Assert.Equal(open, button.ContextMenu.IsOpen);
                }
            }
            finally { button.ContextMenu.IsOpen = false; }
        });
    }
}
