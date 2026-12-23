using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using KillerNotes.Features.About;

namespace KillerNotes.Shell
{
    /// <summary>
    /// APP-OWNED: KillerNotes' additions to the shared About core (Shell/About.cs). The start
    /// with Windows and close to tray settings are shown in App Settings (AppSettings.cs).
    /// </summary>
    public partial class MainWindow : IAboutStartup, IAboutTray
    {
        bool IAboutStartup.StartWithWindows { set => AboutStartWithWindows.IsChecked = value; }
        bool IAboutTray.CloseToTray         { set => AboutCloseToTray.IsChecked = value; }

        internal bool SaveOpenNoteForUpdate() => ReadyToShutDown();   // LockNow.cs

        private void AboutStartWithWindows_Click(object sender, RoutedEventArgs e)
            => _about.SetStartWithWindows(AboutStartWithWindows.IsChecked == true);

        private void AboutCloseToTray_Click(object sender, RoutedEventArgs e)
            => _about.SetCloseToTray(AboutCloseToTray.IsChecked == true);

        // The About, F1 and Fonts overlays are keyboard-managed: About opens inside a focus scope
        // and focuses the card after its fade, and the three close through CloseKeyboardOverlay.
        partial void ShowingCard(ref bool handled)
        {
            HideShortcutsOverlay();
            _overlayFocus.Open(RootGrid, AboutOverlay, Keyboard.FocusedElement);
            FadeOverlayIn(AboutOverlay);
            FocusKeyboardOverlay();
            handled = true;
        }

        partial void OverlayFadingOut(UIElement overlay, ref bool handled)
        {
            if (overlay != AboutOverlay && overlay != ShortcutsOverlay && overlay != FontsOverlay) return;
            CloseKeyboardOverlay(overlay);
            handled = true;
        }

        partial void CloseShortcutsForAbout(ref bool handled)
        {
            HideShortcutsOverlay();
            handled = true;
        }

        // The What's new card (Shell/WhatsNew.cs) waits for open notes. Demo mode keeps its
        // screenshots clean, and a locked or unopened notepad shows it after the unlock instead
        // (LockNow.cs, LeaveLocked).
        partial void SkipWhatsNew(ref bool skip)
        {
            skip |= DemoMode || !Services.NoteStore.IsOpen || _security.IsLocked;
            HoldWhatsNew(ref skip);          // Linux/DockList.cs
        }

        partial void HoldWhatsNew(ref bool skip);

        // One overlay at a time: the keyboard-managed cards step aside before the card fades in.
        partial void ShowingWhatsNew()
        {
            HideShortcutsOverlay();
            if (AboutOverlay.Visibility == Visibility.Visible) FadeOverlayOut(AboutOverlay);
            if (FontsOverlay.Visibility == Visibility.Visible) HideFontsOverlay();
            if (!_whatsNewClipFollowsTheme)
            {
                // The clip is a local value cut to one theme's corner, so a theme change cuts it again.
                _whatsNewClipFollowsTheme = true;
                Services.ThemeManager.ThemeChanged += () => Dispatcher.BeginInvoke(new System.Action(() => { SpaceWhatsNewNotes(); ClipWhatsNewNotes(); }),
                    System.Windows.Threading.DispatcherPriority.Background);
            }
            SpaceWhatsNewNotes();
            ClipWhatsNewNotes();
        }

        private bool _whatsNewClipFollowsTheme;

        /// <summary>KillerPDF's header (its About.Extras.cs): it copies the title bar, whose 27px icon
        /// sits 4px down and hangs past the 29px bar into the toolbar. The card has no toolbar, so the
        /// notes pane drops to leave the same gap under the icon as over it. 98SE names the card in its
        /// caption band, so the row under it drops the icon and wordmark and the pane needs no drop.</summary>
        private void SpaceWhatsNewNotes()
        {
            bool caption = TryFindResource("AboutCaptionHeight") is double c && c > 0;
            WhatsNewLogo.Visibility = caption ? Visibility.Collapsed : Visibility.Visible;
            double top = 0;
            if (!caption)
            {
                double bar = TryFindResource("TitleBarHeight") is double b ? b : 29;
                double icon = TryFindResource("TitleIconSize") is double i ? i : 27;
                double shift = TryFindResource("TitleLogoTransform") is TranslateTransform t ? t.Y : 0;
                double above = (bar - icon) / 2 + shift;
                top = System.Math.Max(0, System.Math.Round(above + icon + above - bar));
            }
            WhatsNewNotes.Margin = new Thickness(4, top, 4, 4);
            // The choice and Got it center on the whole band down to the notes, not on the bar alone.
            WhatsNewActions.Margin = new Thickness(0, 0, 0, -top);
        }

        private void WhatsNewNotesClip_SizeChanged(object sender, SizeChangedEventArgs e) => ClipWhatsNewNotes();

        /// <summary>A Border's CornerRadius never clips its children, and the notes' ScrollViewer
        /// clips square, so lines scrolling under the top and bottom edges painted over the rounded
        /// corners. The clip follows the pane's inner edge: the theme's corner less the 1px border.</summary>
        private void ClipWhatsNewNotes()
        {
            double width = WhatsNewNotesClip.ActualWidth, height = WhatsNewNotesClip.ActualHeight;
            if (width <= 0 || height <= 0) return;
            double corner = TryFindResource("ControlCornerRadius") is CornerRadius r ? r.TopLeft : 0;
            double radius = System.Math.Max(0, corner - 1);
            WhatsNewNotesClip.Clip = new RectangleGeometry(new Rect(0, 0, width, height), radius, radius);
        }
    }
}
