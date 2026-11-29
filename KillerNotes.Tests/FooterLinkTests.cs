using System.Windows;
using System.Windows.Controls;
using KillerFamily.Controls;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    // The footer's three links in the real window. A FooterLink.Click set in XAML reaches the element
    // through AddHandler, not FooterLink.AddClickHandler, so the link's press states and its click
    // only exist when IsLink is set too: without it PORTABLE never opened the install dialog.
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
                Assert.True(FooterLink.GetIsLink(child), $"A footer link at {row.Children.IndexOf(child)} has no link states.");
        });
    }
}
