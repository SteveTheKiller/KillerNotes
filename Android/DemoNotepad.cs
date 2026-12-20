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
        internal static Task Make(AppView app)
        {
            string made = Path.Combine(NoteStore.DbDir, File);
            if (NoteStore.IsOpen || System.IO.File.Exists(made)) return Task.CompletedTask;
            bool isFirst = Databases.All().Count == 0;
            // A phone needs seconds for it. When it fails, the app starts without it and tries again next time.
            return app.Work(() => Fill(made), () => { if (isFirst) Databases.Choose(File); }, _ => { });
        }

        private static void Fill(string made)
        {
            string unfinished = Path.Combine(NoteStore.DbDir, Unfinished);
            System.IO.File.Delete(unfinished);
            System.IO.File.Delete(unfinished + "-journal");
            NoteStore.DemoDbFile = Unfinished;
            try
            {
                NoteStore.Open(Password);
                Shell.MainWindow.FillWithDemoNotes();
                NoteStore.Close();
                System.IO.File.Move(unfinished, made);
            }
            finally
            {
                NoteStore.Close();
                NoteStore.DemoDbFile = null;
            }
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
