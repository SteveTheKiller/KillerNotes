using System.Windows;
using System.Windows.Controls;
using KillerFamily.Controls;

namespace KillerNotes.Shell
{
    /// <summary>The right end of the footer: the kit's FooterCorner, with what its links do here.</summary>
    public partial class MainWindow
    {
        internal TextBlock VersionLabel => FooterCell.VersionText;
        internal TextBlock PortableBadge => FooterCell.PortableText;

        private void InitFooter()
        {
            VersionLabel.Text = $"v{Services.AppInfo.Version}";
            // Not FooterCorner's own VersionClick, which is only the mouse: Enter and Space open About too.
            FooterLink.AddClickHandler(VersionLabel, VersionLabel_Click);
            FooterLink.AddClickHandler(PortableBadge, Install_Click);
            PortableBadge.SetResourceReference(FrameworkElement.ToolTipProperty, "Str_Btn_Install");
#if NET48
            // The kit's ring instead of WPF's dotted line, which has the system's text color and vanishes on dark themes.
            foreach (var link in new[] { VersionLabel, PortableBadge, FooterCell.Copyright })
                link.FocusVisualStyle = KillerFamily.Accessibility.AccessibleControls.FocusStyleFor(link);
#endif
        }
    }
}
