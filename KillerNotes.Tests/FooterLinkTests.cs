using System.Windows;
using System.Windows.Controls;
using KillerFamily.Controls;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    // The footer's three links in the real window. Their clicks are wired in MainWindow's constructor
    // through FooterLink.AddClickHandler, which also sets IsLink: without it PORTABLE never opened the
    // install dialog, and the links are not tab stops for the keyboard.
    [Collection("Application resources")]
    public sealed class FooterLinkTests
    {
        [Fact]
        public void ThePortableLinkIsAFooterLinkSoAClickOpensTheInstallDialog() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            MarkdownAuthoringTests.Ready(window);
            var portable = (TextBlock)window.FindName("PortableBadge");
            var version = (TextBlock)window.FindName("VersionLabel");
            Assert.True(FooterLink.GetIsLink(portable), "PORTABLE has no press states and never raises its click.");
            Assert.True(FooterLink.GetIsLink(version), "The version label lost its link states.");
            var row = (Panel)portable.Parent;
            foreach (UIElement child in row.Children)
            {
                Assert.True(FooterLink.GetIsLink(child), $"A footer link at {row.Children.IndexOf(child)} has no link states.");
                Assert.True(child.Focusable, $"A footer link at {row.Children.IndexOf(child)} is not a keyboard tab stop.");
            }
            // Enter on the focused version label opens About, as a click does.
            version.RaiseEvent(new RoutedEventArgs(FooterLink.ClickEvent, version));
            Assert.Equal(Visibility.Visible, ((FrameworkElement)window.FindName("AboutOverlay")).Visibility);
        });
    }
}
