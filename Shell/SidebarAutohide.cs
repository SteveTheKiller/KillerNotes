using System.Windows;

namespace KillerNotes.Shell
{
    // Autohide rail (RailAutohide.cs) in this window: with the setting on, a folded sidebar's rail leaves the
    // window, and comes back over the note when the mouse rests at that edge.
    public partial class MainWindow
    {
        private const string RailAutohideSetting = "SidebarRailAutohide";

        private RailAutohide? _railAutohide;
        // The rail is inside ScaleHost, so its size is the logical one at every app size.
        private RailAutohide Autohide => _railAutohide ??= new RailAutohide(ScaleHost, ContentPane, () => RailW, SidebarHost) { Ground = SidebarChrome };

        private RailToggle? _railToggle;

        /// <summary>The free part of the rail opens and closes the sidebar, as its chevron does.</summary>
        private void InitRailToggle() => _railToggle = new RailToggle(SidebarRail, SidebarToggleBtn, () => RailIcons)
        {
            JustOut = () => _railAutohide?.JustOut == true,
        };

        private static bool RailAutohides => App.GetSetting(RailAutohideSetting) == "1";
        private bool RailAway => _railAutohide?.Away == true;

        /// <summary>Whether a rail that is put away now is out at first: as it was if it is away already, and out if it
        /// stood beside the note, except at startup.</summary>
        private bool RailStaysOut => RailAway ? Autohide.IsOut : IsLoaded;

        /// <summary>Takes a folded sidebar's rail off the note when the setting is on. shown: it stays out until the mouse
        /// has left it.</summary>
        private void HideRail(bool shown)
        {
            if (!_sidebarCollapsed || !RailAutohides) return;
            SidebarCol.Width = new GridLength(0);
            Autohide.Fold(_sidebarRight ? SidebarSide.Right : SidebarSide.Left, shown);
            ApplySidebarInsets();   // SidebarDock.cs: the note card has a window edge on this side now
        }

        /// <summary>Puts the rail back beside the note.</summary>
        private void ShowRail()
        {
            if (!RailAway) return;
            Autohide.Release();
            SidebarCol.Width = new GridLength(RailW);
            ApplySidebarInsets();
        }

        private void ToggleRailAutohide()
        {
            App.SetSetting(RailAutohideSetting, RailAutohides ? "0" : "1");
            if (RailAutohides) HideRail(shown: true);
            else ShowRail();
        }
    }
}
