using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace KillerNotes.Controls
{
    // The quick-note surface (see QuickNoteWindow.xaml). It holds no notepad logic: the shell
    // decides where a note goes and whether it can be saved (Shell/QuickNote.cs), and gets the
    // text back through SaveRequested. Ctrl+Enter saves, Esc closes and keeps the draft.
    public partial class QuickNoteWindow : Window
    {
        private bool _closeFaded;

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (Anim.FadeOutAndClose(this, ref _closeFaded)) { e.Cancel = true; return; }
            base.OnClosing(e);
        }

        /// <summary>Raised by Save and Ctrl+Enter.</summary>
        public event Action? SaveRequested;

        /// <summary>Raised by the banner's Unlock button.</summary>
        public event Action? UnlockRequested;

        public string Text
        {
            get => NoteBox.Text ?? "";
            set => NoteBox.Text = value;
        }

        public int TargetIndex => TargetBox.SelectedIndex;

        public QuickNoteWindow()
        {
            InitializeComponent();
            KillerFamily.Accessibility.LiveText.Announce(BannerText);
            // Ctrl+Enter on the preview pass: the multi-line box would otherwise take it as a
            // line break before the window ever saw it.
            DialogShortcuts.Describe(SaveBtn, "Ctrl+Enter");
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.Control || !SaveBtn.IsEnabled) return;
                e.Handled = true;
                SaveRequested?.Invoke();
            };
            DialogShortcuts.Button(this, PasteBtn, "Alt+P", Key.P, ModifierKeys.Alt);
            DialogShortcuts.Bind(this, CloseBtn, "Esc", Key.Escape, ModifierKeys.None, Close);
            DialogShortcuts.Bind(this, TargetBox, "Alt+T", Key.T, ModifierKeys.Alt, () => { TargetBox.Focus(); TargetBox.IsDropDownOpen = true; });
            DialogShortcuts.Describe(TitleBar, "Esc");
            // The draft is the user's text, not interface: it reads the way its first letter does,
            // and an empty draft starts on the interface's side (Services/TextDirection.cs).
            NoteBox.TextChanged += (_, _) => ApplyTextDirection();
            Loaded += (_, _) =>
            {
                ApplyTextDirection();
                Anim.FadeIn(RootBorder);
                FocusText();
            };
        }

        private void ApplyTextDirection()
        {
            var direction = Services.TextDirection.Of(NoteBox.Text) ?? Services.LayoutDirection.Current;
            if (NoteBox.FlowDirection != direction) NoteBox.FlowDirection = direction;
        }

        public void FocusText()
        {
            NoteBox.Focus();
            NoteBox.CaretIndex = NoteBox.Text?.Length ?? 0;
        }

        public void SetTargets(IReadOnlyList<string> targets, int selected)
        {
            TargetBox.Items.Clear();
            foreach (string target in targets) TargetBox.Items.Add(new ComboBoxItem { Content = target });
            TargetBox.SelectedIndex = Math.Max(0, Math.Min(selected, targets.Count - 1));
        }

        /// <summary>Shows why saving is not possible right now, or hides the banner for null. The
        /// text box stays editable either way.</summary>
        public void SetBlocked(string? reason, bool canUnlock)
        {
            Banner.Visibility = reason == null ? Visibility.Collapsed : Visibility.Visible;
            BannerText.Text = reason ?? "";
            UnlockBtn.Visibility = canUnlock ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Save_Click(object sender, RoutedEventArgs e) => SaveRequested?.Invoke();

        private void Unlock_Click(object sender, RoutedEventArgs e) => UnlockRequested?.Invoke();

#if !NET48
        private async void Paste_Click(object sender, RoutedEventArgs e)
        {
            string? text = null;
            try { if (Clipboard is { } board) text = await Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(board); }
            catch { /* the app that held the clipboard went away */ }
            if (string.IsNullOrEmpty(text)) return;
            NoteBox.SelectedText = text;
            NoteBox.Focus();
        }
#else
        private void Paste_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!Clipboard.ContainsText()) return;
                NoteBox.SelectedText = Clipboard.GetText();
                NoteBox.CaretIndex = NoteBox.SelectionStart + NoteBox.SelectionLength;
                NoteBox.SelectionLength = 0;
                FocusText();
            }
            catch (System.Runtime.InteropServices.ExternalException) { /* another app holds the clipboard */ }
        }
#endif

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
