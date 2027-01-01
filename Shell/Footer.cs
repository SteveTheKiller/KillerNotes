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

        /// <summary>The footer is outside ScaleHost, as the title bar is, and takes the app size the same way.</summary>
        private void SizeFooter()
        {
            SizeFooterModes();
            double tall = KillerFamily.Windowing.TitleBarSize.Footer(24, _appScale, FooterParts, FooterGrip);
            var row = RootGrid.RowDefinitions[2];
            if (row.Height.Value == tall) return;
            row.Height = new GridLength(tall);
            // Trash Polka pins its ink to the window, and a surface that only moved doesn't paint again by itself.
            if (IsLoaded) Dispatcher.BeginInvoke(new System.Action(Controls.ThemeMotif.Retune), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        // A cut piece needs room around the icon and has no line under it. The window's own resources have 98SE's sizes.
        private void SizeFooterModes()
        {
            var own = FooterParts.Resources;
            if (TryFindResource("CutPaper") is true)
            {
                own["FooterModeWidth"] = 25.0;
                own["FooterModeHeight"] = 24.0;
                own["FooterModeLine"] = own["FooterModeInset"] = new Thickness(0);
            }
            else foreach (string key in new[] { "FooterModeWidth", "FooterModeHeight", "FooterModeLine", "FooterModeInset" }) own.Remove(key);
        }

        private void InitFooter()
        {
            VersionLabel.Text = $"v{Services.AppInfo.Version}";
            // Not FooterCorner's own VersionClick, which is only the mouse: Enter and Space open About too.
            FooterLink.AddClickHandler(VersionLabel, VersionLabel_Click);
            FooterLink.AddClickHandler(PortableBadge, Install_Click);
            PortableBadge.SetResourceReference(FrameworkElement.ToolTipProperty, "Str_Btn_Install");
            // Ctrl+Shift+F12 looks the link up by this name, to say its key and to do nothing while the link is hidden (ActionShortcuts.cs).
            this.RegisterName(nameof(PortableBadge), PortableBadge);
#if NET48
            // The kit's ring instead of WPF's dotted line, which has the system's text color and vanishes on dark themes.
            foreach (var link in new[] { VersionLabel, PortableBadge, FooterCell.Copyright })
                link.FocusVisualStyle = KillerFamily.Accessibility.AccessibleControls.FocusStyleFor(link);
#endif
        }
    }
}
