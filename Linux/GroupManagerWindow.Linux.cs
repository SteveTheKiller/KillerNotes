namespace KillerNotes.Controls;

internal partial class GroupManagerWindow
{
    // Avalonia gives no field to a named column.
    private ColumnDefinition TreeColumn => PanesGrid.ColumnDefinitions[0];
    private ColumnDefinition SplitterColumn => PanesGrid.ColumnDefinitions[1];
    private ColumnDefinition NotesColumn => PanesGrid.ColumnDefinitions[2];
}
