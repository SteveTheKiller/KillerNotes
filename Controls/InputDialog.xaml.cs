using System.Windows;
using System.Windows.Input;

// KillerUI kit.
namespace KillerNotes.Controls
{
    // Themed one-line text prompt (see InputDialog.xaml). Groups.cs uses it for
    // naming and renaming note groups (#4).
    internal partial class InputDialog : Window
    {
        // Cancel the first close, fade out, then close for real (Anim.FadeOutAndClose). A
        // DialogResult set before this survives the cancel and is delivered by the real close.
        private bool _closeFaded;

        public new bool? ShowDialog() { KillerFamily.Windowing.DialogScale.Apply(this); return base.ShowDialog(); }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (Anim.FadeOutAndClose(this, ref _closeFaded)) { e.Cancel = true; return; }
            base.OnClosing(e);
        }

        public bool Confirmed { get; private set; }
        public string Value => ValueBox.Text ?? "";

        public InputDialog(string heading, string initialValue, string confirmText)
        {
            InitializeComponent();
            HeadingText.Text = heading;
            ValueBox.Text = initialValue;
            OkButton.Content = confirmText;
            // Esc from a button too, as in the other dialogs; the text box handles its own.
            DialogShortcuts.Button(this, CancelButton, "Esc", Key.Escape);
            Loaded += (_, _) =>
            {
                Anim.FadeIn(RootBorder);
                ValueBox.Focus();
                ValueBox.SelectAll();
            };
        }

        private void ValueBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { OK_Click(this, new RoutedEventArgs()); e.Handled = true; }
            else if (e.Key == Key.Escape) { Cancel_Click(this, new RoutedEventArgs()); e.Handled = true; }
        }

        private void OK_Click(object sender, RoutedEventArgs e)
        {
            Confirmed = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            Confirmed = false;
            Close();
        }
    }
}
