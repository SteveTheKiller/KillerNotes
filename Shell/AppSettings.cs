using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using KillerNotes.Controls;

namespace KillerNotes.Shell
{
    /// <summary>
    /// APP-OWNED: App Settings (Ctrl+, or the gear under Theme on the rail). The settings used to
    /// be rows on the About card, and the shared kit files (About.cs, WhatsNew.cs) and this app's
    /// own LockNow.cs, QuickNote.cs, Preview.cs and SaveState.cs still read and set them by their
    /// old names. So the controls with those names live here, detached from any window, and keep
    /// the settings state; the dialog's visible controls bind to them and every click goes to the
    /// handler that already did the work.
    /// </summary>
    public partial class MainWindow
    {
        private readonly CheckBox AboutStartWithWindows = new();
        private readonly CheckBox AboutStartupUpdateCheck = new();
        private readonly CheckBox AboutWhatsNewCheck = new();
        private readonly CheckBox AboutShowTips = new();
        private readonly CheckBox AboutDetectMarkdown = new();
        private readonly CheckBox AboutCloseToTray = new();
        private readonly CheckBox AboutKeepTrayIcon = new();
        private readonly CheckBox AboutLockWithWindows = new();
        private readonly ComboBox AboutIdleLockCombo = new();
        private readonly ComboBox AboutQuickHotkeyCombo = new();
        private readonly TextBlock AboutQuickHotkeyNote = new() { Visibility = Visibility.Collapsed };
        private readonly ComboBox AboutShowHotkeyCombo = new();
        private readonly TextBlock AboutShowHotkeyNote = new() { Visibility = Visibility.Collapsed };

        private AppSettingsDialog? _appSettings;

        /// <summary>Wires the detached controls the way MainWindow.xaml used to, before
        /// InitLockNow and InitQuickNote fill them. The names stay findable so code and tests that
        /// reach a setting by name still find it.</summary>
        private void InitAppSettingsValues()
        {
            AboutIdleLockCombo.SelectionChanged += AboutIdleLock_Changed;
            AboutQuickHotkeyCombo.SelectionChanged += AboutQuickHotkey_Changed;
            AboutShowHotkeyCombo.SelectionChanged += AboutShowHotkey_Changed;
            AboutDetectMarkdown.Click += AboutDetectMarkdown_Click;
            foreach (var (name, control) in new (string, FrameworkElement)[]
            {
                (nameof(AboutStartWithWindows), AboutStartWithWindows),
                (nameof(AboutStartupUpdateCheck), AboutStartupUpdateCheck),
                (nameof(AboutWhatsNewCheck), AboutWhatsNewCheck),
                (nameof(AboutShowTips), AboutShowTips),
                (nameof(AboutDetectMarkdown), AboutDetectMarkdown),
                (nameof(AboutCloseToTray), AboutCloseToTray),
                (nameof(AboutKeepTrayIcon), AboutKeepTrayIcon),
                (nameof(AboutLockWithWindows), AboutLockWithWindows),
                (nameof(AboutIdleLockCombo), AboutIdleLockCombo),
                (nameof(AboutQuickHotkeyCombo), AboutQuickHotkeyCombo),
                (nameof(AboutShowHotkeyCombo), AboutShowHotkeyCombo),
            })
                RegisterName(name, control);
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e) => ShowAppSettings();

        /// <summary>Opens App Settings, or brings it forward when it is already open. Nothing opens
        /// while the notepad is locked: the lock closes every other window and keeps them shut.</summary>
        internal void ShowAppSettings()
        {
            if (_security.IsLocked) return;
            if (_appSettings != null) { _appSettings.Activate(); return; }
            HideShortcutsOverlay();
            if (AboutOverlay.Visibility == Visibility.Visible) FadeOverlayOut(AboutOverlay);
            FinishOverlayFades();   // the keyboard is back in the window before the dialog takes it

            // The values the About card used to refresh each time it opened.
            _about.ShowSettings();     // Features/About/AboutController.Extras.cs
            SyncWhatsNewChecks();      // WhatsNew.cs

            var dialog = new AppSettingsDialog { Owner = this };
            Bind(dialog.StartWithWindowsBox, AboutStartWithWindows, AboutStartWithWindows_Click);
            Bind(dialog.StartupUpdateBox, AboutStartupUpdateCheck, AboutStartupUpdateCheck_Click);
            Bind(dialog.WhatsNewBox, AboutWhatsNewCheck, AboutWhatsNewCheck_Click);
            Bind(dialog.ShowTipsBox, AboutShowTips, AboutShowTips_Click);
            Bind(dialog.DetectMarkdownBox, AboutDetectMarkdown, AboutDetectMarkdown_Click);
            Bind(dialog.CloseToTrayBox, AboutCloseToTray, AboutCloseToTray_Click);
            Bind(dialog.KeepTrayIconBox, AboutKeepTrayIcon, AboutKeepTrayIcon_Click);
#if !NET48
            // Plain GNOME shows no tray icons, so the two boxes above would seem to do nothing there.
            _ = ShowNoTrayNote(dialog);
#endif
            Bind(dialog.LockWithWindowsBox, AboutLockWithWindows, AboutLockWithWindows_Click);
            // NoteTabs.cs keeps this one's state on the tab strip, so the box reads it and sets it directly.
            dialog.TabbedViewBox.IsChecked = !NoteTabBar.Off;
            dialog.TabbedViewBox.Click += (_, _) => SetTabbedView(dialog.TabbedViewBox.IsChecked == true);
            // Read when a note is created (Notes.Crud.cs), so the box only needs the stored value.
            dialog.NewNoteInBodyBox.IsChecked = App.GetSetting(NewNoteInBodySetting) == "1";
            dialog.NewNoteInBodyBox.Click += (_, _) =>
                App.SetSetting(NewNoteInBodySetting, dialog.NewNoteInBodyBox.IsChecked == true ? "1" : "0");
            dialog.AnimationsBox.IsChecked = AnimationSwitch.On;
            dialog.AnimationsBox.Click += (_, _) => AnimationSwitch.On = dialog.AnimationsBox.IsChecked == true;
            Mirror(dialog.IdleLockCombo, AboutIdleLockCombo);
            Mirror(dialog.QuickHotkeyCombo, AboutQuickHotkeyCombo);
            Mirror(dialog.ShowHotkeyCombo, AboutShowHotkeyCombo);
            dialog.QuickHotkeyCombo.DropDownOpened += (_, args) => RecheckHotkeys(dialog.QuickHotkeyCombo, AboutQuickHotkeyCombo, args);
            dialog.ShowHotkeyCombo.DropDownOpened += (_, args) => RecheckHotkeys(dialog.ShowHotkeyCombo, AboutShowHotkeyCombo, args);
            FollowNote(dialog.QuickHotkeyNote, AboutQuickHotkeyNote);
            FollowNote(dialog.ShowHotkeyNote, AboutShowHotkeyNote);

            _appSettings = dialog;
            try { dialog.ShowDialog(); }
            finally { _appSettings = null; }
        }

#if !NET48
        private static async System.Threading.Tasks.Task ShowNoTrayNote(AppSettingsDialog dialog)
        {
            bool tray = await KillerFamily.Shell.CloseToTray.HasTray();
            dialog.NoTrayNote.Visibility = tray ? Visibility.Collapsed : Visibility.Visible;
        }
#endif

        /// <summary>The visible box follows the detached one both ways; its click runs the old
        /// handler, which reads the detached box after the binding has updated it.</summary>
        private static void Bind(ToggleButton shown, ToggleButton state, RoutedEventHandler handler)
        {
            shown.SetBinding(ToggleButton.IsCheckedProperty,
                new Binding(nameof(ToggleButton.IsChecked)) { Source = state, Mode = BindingMode.TwoWay });
            shown.Click += (sender, e) => handler(sender!, e);
        }

        /// <summary>A ComboBoxItem belongs to one list, so the dialog gets copies of the detached
        /// list's items, and the two selections follow each other by index. The detached list's
        /// SelectionChanged handler is what saves the choice.</summary>
        private static void Mirror(ComboBox shown, ComboBox state)
        {
            CopyItems(shown, state);
            shown.SetBinding(Selector.SelectedIndexProperty,
                new Binding(nameof(ComboBox.SelectedIndex)) { Source = state, Mode = BindingMode.TwoWay });
        }

        private static void CopyItems(ComboBox shown, ComboBox state)
        {
            var items = state.Items.OfType<ComboBoxItem>().ToList();
            if (shown.Items.Count != items.Count)
            {
                shown.Items.Clear();
                foreach (var item in items) shown.Items.Add(new ComboBoxItem { Tag = item.Tag });
            }
            for (int i = 0; i < items.Count; i++)
            {
                if (shown.Items[i] is not ComboBoxItem copy) continue;
                copy.Content = items[i].Content;
                copy.IsEnabled = items[i].IsEnabled;
            }
        }

        /// <summary>The shortcut lists gray out what another app holds each time they open
        /// (QuickNote.cs); the check runs on the detached list and the copies follow it.</summary>
        private void RecheckHotkeys(ComboBox shown, ComboBox state, EventArgs args)
        {
            AboutQuickHotkey_DropDownOpened(state, args);
            CopyItems(shown, state);
        }

        private static void FollowNote(TextBlock shown, TextBlock state)
        {
            shown.SetBinding(TextBlock.TextProperty,
                new Binding(nameof(TextBlock.Text)) { Source = state, Mode = BindingMode.OneWay });
            shown.SetBinding(UIElement.VisibilityProperty,
                new Binding { Path = new PropertyPath(UIElement.VisibilityProperty), Source = state, Mode = BindingMode.OneWay });
        }
    }
}
