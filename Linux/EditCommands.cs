// WPF's clipboard and formatting commands, as far as the shared cards run them in code.
using KillerNotes.Documents;

namespace KillerNotes.Shell
{
    /// <summary>A command that a tile runs on the box it belongs to.</summary>
    internal sealed class RoutedUICommand(Action<Avalonia.Controls.Control> run, Func<Avalonia.Controls.Control, bool> can)
    {
        internal void Execute(object? _, Avalonia.Controls.Control target) => run(target);
        internal bool CanExecute(object? _, Avalonia.Controls.Control target) => can(target);
    }

    internal static class ApplicationCommands
    {
        internal static readonly RoutedUICommand
            Cut = On(v => _ = v.Surface.Cut(), b => b.Cut(), v => !v.IsReadOnly && !v.Selection.IsEmpty, b => b.CanCut),
            Copy = On(v => _ = v.Surface.Copy(), b => b.Copy(), v => !v.Selection.IsEmpty, b => b.CanCopy),
            Paste = On(v => _ = v.Surface.Paste(), b => b.Paste(), v => !v.IsReadOnly, b => b.CanPaste),
            Undo = On(v => v.Undo(), b => b.Undo(), v => v.CanUndo, b => b.CanUndo),
            Redo = On(v => v.Engine.Redo(), b => b.Redo(), v => v.Engine.CanRedo, b => b.CanRedo),
            SelectAll = On(v => v.Engine.SelectAll(), b => b.SelectAll(), _ => true, b => b.Text is { Length: > 0 });

        private static RoutedUICommand On(Action<NoteView> view, Action<Avalonia.Controls.TextBox> box,
            Func<NoteView, bool> canView, Func<Avalonia.Controls.TextBox, bool> canBox) =>
            new(target => { if (target is NoteView note) view(note); else if (target is Avalonia.Controls.TextBox text) box(text); },
                target => target is NoteView note ? canView(note) : target is Avalonia.Controls.TextBox text && canBox(text));
    }

    public partial class MainWindow
    {
        /// <summary>The note's formats. A note that keeps markdown gets its signs.</summary>
        private static class EditingCommands
        {
            internal static readonly RoutedUICommand
                ToggleBold = Of(w => w.ToggleBold()),
                ToggleItalic = Of(w => w.ToggleItalic()),
                ToggleBullets = Of(w => w.ToggleList(numbered: false)),
                ToggleNumbering = Of(w => w.ToggleList(numbered: true)),
                IncreaseFontSize = Of(w => w.StepFontSize(Point)),
                DecreaseFontSize = Of(w => w.StepFontSize(-Point));

            private const double Point = 0.75;   // WPF steps by a point, which is 72 to the inch

            private static RoutedUICommand Of(Action<MainWindow> run) => new(
                target => { if (Avalonia.Controls.TopLevel.GetTopLevel(target) is MainWindow window) run(window); },
                target => Avalonia.Controls.TopLevel.GetTopLevel(target) is MainWindow window && window.CanEditCurrentNote(explain: false));
        }

        /// <summary>Markdown has no text sizes.</summary>
        private void StepFontSize(double by) => Edit(editor => { if (!UsesMarkdownTools) editor.StepFontSize(by); });
    }
}
