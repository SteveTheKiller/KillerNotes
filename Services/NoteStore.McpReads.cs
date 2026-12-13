using System;
using KillerNotes.Cli;
using Microsoft.Data.Sqlite;

namespace KillerNotes.Services
{
    internal static class NoteStoreMcpReads
    {
        extension(NoteStore)
        {
            /// <summary>Runs one of the command line's read commands on the open database.</summary>
            internal static string ReadMcpCommand(string[] args)
            {
                if (NoteStore.OpenSession is not SqliteConnection db) throw new InvalidOperationException("Open and unlock KillerNotes first");
                return Program.ReadActive(args, db);
            }
        }
    }
}
