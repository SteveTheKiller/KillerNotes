using System.Collections.Generic;
using KillerNotes.Models;

namespace KillerNotes.Services
{
    /// <summary>The store's listings as this app's sidebar rows (Models/Note.cs). The engine lists
    /// any row type, so here NoteStore.List() means a list of those.</summary>
    public static class NoteStoreRows
    {
        extension(NoteStore)
        {
            public static List<Note> List(string? search = null, string sort = "created-desc") => NoteStore.List<Note>(search, sort);

            public static Note? GetNote(long id) => NoteStore.GetNote<Note>(id);

            public static List<Note> ListTrash() => NoteStore.ListTrash<Note>();
        }
    }
}
