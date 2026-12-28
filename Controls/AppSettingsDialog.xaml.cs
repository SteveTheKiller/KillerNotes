using System.Windows;
using System.Windows.Input;
using KillerNotes.Services;

namespace KillerNotes.Controls
{
    /// <summary>
    /// App Settings, opened by Ctrl+, or the gear under Theme on the rail. The window holds the
    /// controls and nothing else: Shell/AppSettings.cs binds them to the main window's settings
    /// state each time it opens and wires every click, because the settings belong to the main
    /// window. Each change applies as it is made, so there is no OK to forget.
    /// </summary>
    public partial class AppSettingsDialog : Window
    {
        private bool _closeFaded;

        public new bool? ShowDialog() { KillerFamily.Windowing.DialogScale.Apply(this); return base.ShowDialog(); }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            // A valid number typed without leaving the box still counts; an invalid one is dropped.
            if (!_closeFaded) TrashRetention.TrySave(TrashRetentionBox.Text);
            if (Anim.FadeOutAndClose(this, ref _closeFaded)) { e.Cancel = true; return; }
            base.OnClosing(e);
        }

        public AppSettingsDialog()
        {
            InitializeComponent();
            foreach (var note in new[] { QuickHotkeyNote, ShowHotkeyNote, TrashRetentionNote }) KillerFamily.Accessibility.LiveText.Announce(note);
            VoiceModels.Children.Add(new Dictation.VoiceModelList());
            TrashRetentionBox.Text = TrashRetention.Days.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Title = "KillerNotes - " + (Application.Current.TryFindResource("Str_Settings_Title") as string ?? "App Settings");
            DialogShortcuts.Bind(this, CloseBtn, "Esc", Key.Escape, ModifierKeys.None, Close);
            // Ctrl+, closes the window it opened, like Esc.
            DialogShortcuts.Bind(this, CloseBtn, "Esc / Ctrl+,", Key.OemComma, ModifierKeys.Control, Close);
            DialogShortcuts.Describe(TitleBar, "Esc");
            Loaded += (_, _) =>
            {
                Anim.FadeIn(RootBorder);
                ShortcutsInMenusBox.Focus();   // the keyboard starts on the first setting
            };
        }

        private void TrashRetention_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            bool valid = TrashRetention.TrySave(TrashRetentionBox.Text);
            TrashRetentionNote.Text = valid ? "" : Application.Current.TryFindResource("Str_Trash_RetentionInvalid") as string ?? "";
            TrashRetentionNote.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
