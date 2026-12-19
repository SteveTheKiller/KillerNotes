using KillerNotes.Screens;
using KillerNotes.Services;

namespace KillerNotes.Phone
{
    /// <summary>The made-up notes of Shell/DemoMode.cs as a notepad of their own, so that nobody has to try the
    /// app out on real notes. Only the test app has it (KillerNotes.Android.csproj).</summary>
    internal static class DemoNotepad
    {
        internal const string File = "demo-notes.db", Password = "demo";

        private const string Unfinished = "demo-notes.making";   // no .db, so it is never listed

        /// <summary>Makes the notepad when it is not there, before the app opens one. A phone without any
        /// notepad starts on it; otherwise the one in use stays in use.</summary>
        internal static void Make(Action<Exception> log)
        {
            string made = Path.Combine(NoteStore.DbDir, File), unfinished = Path.Combine(NoteStore.DbDir, Unfinished);
            if (NoteStore.IsOpen || System.IO.File.Exists(made)) return;
            bool isFirst = Databases.All().Count == 0;
            try
            {
                Remove(unfinished);
                NoteStore.DemoDbFile = Unfinished;
                NoteStore.Open(Password);
                Shell.MainWindow.FillWithDemoNotes();
                NoteStore.Close();
                System.IO.File.Move(unfinished, made);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { log(ex); }
            finally
            {
                NoteStore.Close();
                NoteStore.DemoDbFile = null;
            }
            if (isFirst && System.IO.File.Exists(made)) Databases.Choose(File);
        }

        private static void Remove(string file)
        {
            System.IO.File.Delete(file);
            System.IO.File.Delete(file + "-journal");
        }
    }
}

namespace KillerNotes.Shell
{
    /// <summary>What Shell/DemoMode.cs takes from the desktop's window, which a phone does not have.</summary>
    public partial class MainWindow
    {
        private const string SyntaxTag = "KillerNotes.SyntaxHighlight";

        internal static void FillWithDemoNotes() => new MainWindow().GenerateDemoNotes();
    }
}
