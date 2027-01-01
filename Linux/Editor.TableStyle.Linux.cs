// The table style dialog over the Linux note view, for Shell\Editor.TableStyle.cs and Services\TableStyleSession.cs.
using KillerNotes.Controls;
using KillerNotes.Documents;
using KillerNotes.Services;

namespace KillerNotes.Shell;

public partial class MainWindow
{
    /// <summary>The look the dialog was told to give new tables.</summary>
    private static TableAppearance NewTableLook => TableAppearance.FromSetting(App.GetSetting("DefaultTableStyle"));

    // Stored for programs that show a note in other ways. The view draws every table in the colors of the theme.
    private string TableLineColor => ThemeColor("TextBrush", "#FF808080");
    private string TableShade => ThemeColor("TableHeaderBrush", "#FFD9D9D9");
    private string ThemeColor(string brush, string otherwise) => KillerFamily.Theming.PaneColors.Find(brush) is ISolidColorBrush { Color: var color } ? Hex(color) : otherwise;

    private void TableStyle_Click(object? sender, RoutedEventArgs e) => ShowTableStyle();

    /// <summary>For after a dialog: the app can lock, and another program can change the note, while one is open. False
    /// when the note is no longer the one the dialog was opened for.</summary>
    private bool IsStillOpen(long id, NoteEditor engine, NoteNode note) =>
        _currentId == id && CanEditCurrentNote() && ReferenceEquals(Editor.Engine, engine) && ReferenceEquals(engine.Note, note);

    private void ShowTableStyle(TableSizingMode initialSizing = TableSizingMode.Keep)
    {
        var cell = _tblMenuCell ?? CellAt(Editor.Selection.Start);
        _tblMenuCell = null;
        if (cell is not { } at || !CanEditCurrentNote() || !SaveCurrentNote(false)) return;
        var engine = Editor.Engine;
        if (engine.Caret.Block != at.Block) engine.MoveTo(at);
        if (engine.CaretTable is not { } table) return;
        long note = _currentId;
        var before = engine.Note;
        var surface = Editor.Surface;
        var changed = table;
        try
        {
            var dialog = new TableStyleDialog(NoteTableStyle.Read(table), NoteTableStyle.Widths(table), engine.CaretColumn, initialSizing)
                { Owner = this, MaxHeight = Math.Max(240, ActualHeight - 24) };
            dialog.PreviewChanged += (look, sizing) =>
            {
                changed = Sized(NoteTableStyle.Apply(table, look), sizing, surface);
                surface.Preview(engine.WithCaretTable(changed));
            };
            dialog.ShowDialog();
            if (!dialog.Confirmed) return;
            if (!IsStillOpen(note, engine, before))
            {
                FlashStatus(Loc("Str_TableStyle_ScopeChanged"));
                return;
            }
            surface.Preview(null);
            Edit(editor => editor.SetCaretTable(changed));
            if (!dialog.MakeDefault) return;
            string setting = dialog.Appearance.ToSetting();
            App.SetSetting("DefaultTableStyle", setting);
            if (App.GetSetting("DefaultTableStyle") != setting) FlashStatus(Loc("Str_TableStyle_DefaultFailed"));
        }
        finally
        {
            surface.Preview(null);
            Editor.Focus();
        }
    }

    private static NoteNode Sized(NoteNode table, TableSizing sizing, Surface.NoteSurface surface) => sizing.Mode switch
    {
        TableSizingMode.FitPage => NoteTableStyle.WithWidths(table, null),
        TableSizingMode.FitContent => NoteTableStyle.WithWidths(table, surface.FitColumns(table)),
        TableSizingMode.ColumnWidth => NoteTableStyle.WithColumnWidth(table, sizing.Column, sizing.Width, surface.PageRoom),
        _ => table,
    };
}
