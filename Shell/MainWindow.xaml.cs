using System.Windows;
using KillerNotes.Controls;
using KillerNotes.Features.About;
using KillerNotes.Features.Security;

namespace KillerNotes.Shell
{
    // ============================================================
    // MainWindow - shell composition root.
    //
    // The window is intentionally thin: it wires the pieces in the constructor.
    // Everything else lives in focused partials (family pattern):
    //
    //   UI shell (KillerUI kit): Chrome.cs, ThemeFlyout.cs, Controls/Anim.cs
    //   Notes:    Notes.cs (list/search/save), Editor.cs (formatting/paste/tables)
    //   Features: each is a Controller + IHost pair - the controller holds the behavior
    //             and no WPF controls, the Shell/*Host.cs partial maps it onto the XAML.
    //             Features/About + Shell/About.cs, Features/Security + Shell/SecurityHost.cs
    //   Data:     Services/NoteStore.cs (SQLite + FTS5 + SQLCipher)
    // ============================================================
    public partial class MainWindow : Window
    {
        /// <summary>Close to system tray (Shell/CloseToTray.cs): hides the window to the notification
        /// area from the first line of OnClosing when the About option is on.</summary>
        private readonly KillerFamily.Shell.CloseToTray _tray;

        /// <summary>A second launch brings the window back, from the notification area too.</summary>
        internal void ShowFromTray() => _tray.ShowWindow();

        partial void RunStartupAction();

        /// <summary>The tray card's tiles show no shortcut line for a shortcut that is turned off.</summary>
        private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;

#if NET48
        /// <summary>The tray icon's card as it opens now, for tests and renders.</summary>
        internal System.Windows.Controls.ContextMenu BuildTrayCard() => _tray.BuildMenu();
#endif

        public MainWindow()
        {
            LoadPageInk();       // PageInk.cs: the Trash Polka page ink, before anything paints
            TextInputMenu.Register();   // Controls/TextInputMenu.cs: every plain text box's Cut, Copy, Paste, Undo, Redo and Select all card
            InitializeComponent();
            // Footer links: wired here, since an attached FooterLink.Click in XAML never reaches the link.
            // Each is a tab stop and answers Enter and Space as well as the mouse.
            KillerFamily.Controls.FooterLink.AddClickHandler(VersionLabel, VersionLabel_Click);
            KillerFamily.Controls.FooterLink.AddClickHandler(PortableBadge, Install_Click);
            // The About card's version opens the release notes from Enter, Space and a screen reader too.
            AboutVersionBlock.Invoked = () => _about.OpenReleaseNotes();
            WireDragRelease();   // Sharing.cs: a release disarms the sidebar drags
            Deactivated += (_, _) => SetSidebarReplaceOpen(false);
#if NET48
            Loaded += (_, _) => SystemParameters.StaticPropertyChanged += OnSystemContrastChanged;
            Unloaded += (_, _) => SystemParameters.StaticPropertyChanged -= OnSystemContrastChanged;
#endif
            // The icon's card has Open and Quick note (QuickNote.cs), each with its global shortcut while
            // one is set, and "Keep an icon in the system tray" keeps it there while the window is open too.
            _tray = KillerFamily.Shell.CloseToTray.Attach(this, Services.AppInfo.DisplayName, Loc,
                () => AboutController.CloseToTrayEnabled, TrayCanExit,
                [new KillerFamily.Shell.CloseToTray.TrayItem(() => Loc("Str_Quick_Title"), ShowQuickNote, "",
                    () => NullIfEmpty(Services.QuickNoteHotkey.Effective(App.GetSetting(Services.QuickNoteHotkey.Setting))))],
                () => KeepTrayIcon,
                openKeys: () => NullIfEmpty(Services.ShowWindowHotkey.Effective(App.GetSetting(Services.ShowWindowHotkey.Setting))),
                brand: () => KillerFamily.Shell.CloseToTray.Brand(new AppIcon { Source = TitleIcon.Source }, "Killer", "Notes"));
#if NET48
            // After the tray's own handler, which leaves the app's later checks free to cancel.
            Application.Current.SessionEnding += KeepSessionForHeldEdits;   // LockNow.cs
            var titleFrames = System.Windows.Media.Imaging.BitmapDecoder.Create(
                new System.Uri("pack://application:,,,/Resources/kn-icon.ico"),
                System.Windows.Media.Imaging.BitmapCreateOptions.None,
                System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames;
            TitleIcon.Source = titleFrames[0];
#else
            InitializeLinux();   // Linux/MainWindow.Linux.cs: the frame, the icon and the logout hold for held edits
#endif

            _about    = new AboutController(this);               // Features/About
            _security = new SecurityController(this);            // Features/Security
            InitAppSettingsValues();                             // AppSettings.cs (before InitLockNow and InitQuickNote fill them)

            VersionLabel.Text = $"v{Services.AppInfo.Version}";  // Services/AppInfo.cs

            RestoreWindowPlacement();                            // Chrome.cs (size/position from previous run)
            SourceInitialized += MainWindow_SourceInitialized;   // Chrome.cs (taskbar-aware maximize + corners)
            InitChromeExtras();                                  // Chrome.Extras.cs
            ApplyGrainTexture();                                 // Chrome.cs (paints the shared grain)
            ApplyThemeElevation();                               // ThemeFlyout.cs (98SE is deliberately flat)

            InitMenuButtons();                                   // ThemeFlyout.cs
            UpdateThemeSwatchSelection();                        // ThemeFlyout.cs
            UpdateAccentStrip(animate: false);
            SquareNewNoteSplit();                                // NewMenu.cs
            Services.ThemeManager.ThemeChanged += () =>
            {
                SquareNewNoteSplit();
                UpdateThemeSwatchSelection();
                UpdateAccentStrip(animate: false);
                ApplyThemeElevation();
                // Syntax runs carry a resolved Color, not a DynamicResource, so they cannot follow
                // a theme switch on their own - and the palette genuinely differs between a dark
                // page and a light one. Re-run the pass so a switch into 98SE or Light recolors
                // the open note instead of leaving Dark+ greens on white. (2026-08-07)
                QueueSyntaxHighlighting();                       // SyntaxHighlighting.cs
            };

            // BEFORE InitEditor and InitDictation, and the order is load-bearing: all three attach
            // to Editor.PreviewMouseLeftButtonDown, WPF runs same-element handlers in registration
            // order, and a handler that marks the event handled stops the rest. Dragging a floated
            // object has to win over "select this image" and "play this recording".
            InitFloat();                                         // Editor.Float.cs (float + drag to place)
            InitEditor();                                        // Editor.cs (paste handler, Ctrl+S)
            InitNoteTextDirection();                             // NoteTextDirection.cs (each line reads its own way)
            InitDictation();                                     // Editor.Dictation.cs (recording-chip clicks)
            InitSidebar();                                       // Sidebar.cs (restore collapsed state)
            InitTitleSearch();                                   // TitleSearch.cs (restore search field visibility)
            InitSidebarSide();                                   // SidebarDock.cs (left or right)
            InitNoteTabs();                                      // NoteTabs.cs (one tab per open note)
            InitRailOrder();                                     // SidebarDock.cs (family rail order)
            InitLanguageMenu();                                  // Localization.cs (kit LanguageMenu on the rail)
            InitShortcuts();                                     // Shortcuts.cs (hotkeys + F1 overlay)
            InitLockNow();                                       // LockNow.cs (Windows lock, sleep, idle)
            InitQuickNote();                                     // QuickNote.cs (jump list, tray icon, shortcut)
            InitAppScale();                                      // AppScale.cs (restore app-wide size)
            InitPreviewMinimum();
            InitLineNumbers();                                   // LineNumbers.cs (optional gutter)
            InitOutline();                                       // Headings.cs (outline pane state)
            InitBackupSchedule();                                // Backup.cs (quarter-hour due check)
            InitBacklinkBar();                                   // Backlinks.cs (Alt+M hide state)
            InitDensity();                                       // Density.cs (restore sidebar row density)
            InitNoteCard();                                      // NoteCard.cs (swatch row events)
            InitFonts();                                        // Fonts.cs (restore header/content fonts)

            Loaded += (_, _) =>
            {
                FadeInContent();                                 // Chrome.cs (RootGrid 0 -> 1)
                // Portable badge (family install system): hidden when running from the
                // installed location, and in demo mode so screenshots stay clean.
                if (App.IsPortable() && !DemoMode) PortableBadge.Visibility = Visibility.Visible;
                var loading = ShowDatabaseLoading();
                // Deferred, NOT called inline: Loaded fires synchronously inside Show(),
                // and canceling the unlock prompt calls Close() - a reentrant Close()
                // during Show() throws (this was a real crash). Dispatching lets Show()
                // finish first; the prompt appears right after first paint.
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        OpenDatabase();               // Security.cs (unlock prompt if encrypted)
                        HandlePendingOpenFile();      // Sharing.cs (double-clicked .kndb/.knote/.md/.txt)
                        if (App.PendingQuickNote) ShowQuickNote();   // QuickNote.cs (--quick-note, jump list)
                        if (DemoMode && DemoFresh) GenerateDemoNotes();   // DemoMode.cs (--demo, fresh db only)
                        RunStartupAction();           // Linux/DockList.cs (the dock icon's list)
                    }
                    finally { HideDatabaseLoading(loading); }
                    // The What's new card shows the new version's changelog once after an update
                    // (WhatsNew.cs). It waits for the unlock prompt, which is modal inside
                    // OpenDatabase, and is queued ahead of the update check. A notepad left locked
                    // shows it after the unlock instead (LockNow.cs).
                    Dispatcher.BeginInvoke(new Action(ShowWhatsNewAfterUpdate),
                        System.Windows.Threading.DispatcherPriority.Background);
                    // After the unlock prompt, so an update offer never stacks on it (About.cs).
                    _about.CheckOnStartup();
                    // After the window is idle, so a due backup never delays the first paint.
                    Dispatcher.BeginInvoke(new Action(RunScheduledBackup),   // Backup.cs
                        System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                }), System.Windows.Threading.DispatcherPriority.Background);
            };
        }

        // PORTABLE badge Install button (family install system, ported from
        // KillerScan). Notes need no migration: the database lives in
        // %APPDATA%\KillerNotes regardless of where the exe runs from.
        private void Install_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new ConfirmDialog(
                Loc("Str_Dlg_InstallMsg"), Loc("Str_Dlg_InstallBullets"), Loc("Str_Btn_DoInstall"),
                check1Label: Loc("Str_Chk_Desktop"), check1Initial: true) { Owner = this };
            dlg.ShowDialog();
            if (!dlg.Confirmed) return;

            if (!ReadyToShutDown()) return;   // LockNow.cs
            PortableBadge.Visibility = Visibility.Collapsed;
            // A failed install has already told the user why; this copy stays open with its edits.
            if (!App.InstallAndRelaunch(wantDesktop: dlg.Check1Checked))
            {
                PortableBadge.Visibility = Visibility.Visible;
                QuitCalledOff();
            }
        }
    }
}
