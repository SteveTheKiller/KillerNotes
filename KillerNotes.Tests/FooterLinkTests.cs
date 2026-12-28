using System.Windows;
using System.Windows.Controls;
using KillerFamily.Controls;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    // The footer's three links in the real window. Their clicks are wired in Shell/Footer.cs
    // through FooterLink.AddClickHandler, which also sets IsLink: without it PORTABLE never opened the
    // install dialog, and the links are not tab stops for the keyboard.
    [Collection("Application resources")]
    public sealed class FooterLinkTests
    {
        [Fact]
        public void ThePortableLinkIsAFooterLinkSoAClickOpensTheInstallDialog() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            MarkdownAuthoringTests.Ready(window);
            var footer = (FooterCorner)window.FindName("FooterCell");
            var version = footer.VersionText;
            foreach (var link in new[] { version, footer.PortableText, footer.Copyright })
            {
                Assert.True(FooterLink.GetIsLink(link), $"\"{link.Text}\" has no link states and never raises its click.");
                Assert.True(link.Focusable, $"\"{link.Text}\" is not a keyboard tab stop.");
            }
            // Enter on the focused version label opens About, as a click does.
            version.RaiseEvent(new RoutedEventArgs(FooterLink.ClickEvent, version));
            Assert.Equal(Visibility.Visible, ((FrameworkElement)window.FindName("AboutOverlay")).Visibility);
        });
    }
}
