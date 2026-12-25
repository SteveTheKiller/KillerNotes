using System.Reflection;
using KillerNotes.Services;
using Microsoft.Data.Sqlite;
using SQLitePCL;

namespace KillerNotes.Engine.Tests
{
    internal static class Sqlite
    {
        /// <summary>What something costs in the open notepad, in SQLite's own steps. They grow with the rows it reads, and are the
        /// same on any computer.</summary>
        internal static int Steps(Action what)
        {
            var db = ((SqliteConnection)typeof(NoteStore).GetField("_db", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!).Handle;
            int steps = 0;
            delegate_progress count = _ => { steps++; return 0; };
            raw.sqlite3_progress_handler(db, 1, count, null);
            try { what(); }
            finally { raw.sqlite3_progress_handler(db, 0, null, null); }
            GC.KeepAlive(count);
            return steps;
        }

        /// <summary>Writes into the open notepad as another program would.</summary>
        internal static void FromOutside(string sql)
        {
            using var db = new SqliteConnection($"Data Source={NoteStore.DbPath};Pooling=False");
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }
    }
}
