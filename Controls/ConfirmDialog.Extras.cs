using System.Windows;
using System.Windows.Input;

namespace KillerNotes.Controls
{
    // APP-OWNED: KillerNotes' side of the family confirm dialog (ConfirmDialog.xaml.cs).
    public partial class ConfirmDialog
    {
        // KillerNotes' dialog keys: Enter answers OK, Esc cancels (also when Cancel is hidden),
        // and Alt+C toggles the first checkbox. Each key shows in its control's tooltip.
        partial void OnDialogSourceInitialized()
        {
            DialogShortcuts.Bind(this, OkButton, "Enter", Key.Enter, ModifierKeys.None,
                () => OK_Click(this, new RoutedEventArgs()), () => !CancelButton.IsDefault);
            DialogShortcuts.Describe(CancelButton, "Esc");
            KeyDown += (_, e) =>
            {
                if (e.Handled || e.Key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None) return;
                e.Handled = true;
                Cancel_Click(this, new RoutedEventArgs());
            };
            DialogShortcuts.Bind(this, Check1, "Alt+C", Key.C, ModifierKeys.Alt,
                () => Check1.IsChecked = Check1.IsChecked != true);
        }
    }
}
