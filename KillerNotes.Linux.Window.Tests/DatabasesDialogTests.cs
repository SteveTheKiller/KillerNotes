using Avalonia.Controls;
using Avalonia.Headless;
using KillerFamily.Shell;
using KillerNotes.Controls;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The Databases window on Linux, clicked in its own real window.</summary>
    public sealed class DatabasesDialogTests
    {
        // A new notepad comes with its name in a box, ready to type over.
        [Fact]
        public Task TheNameOfANewNotepadTakesTheTypingRightAway() => RealWindow.Run(async real =>
        {
            var before = Directory.GetFiles(NoteStore.DbDir, "*.db");
            string? demo = NoteStore.DemoDbFile;
            NoteStore.DemoDbFile = null;   // with it, the list shows the demo's own notepad and no other
            var dialog = new DatabasesDialog();
            try
            {
                dialog.Show();
                for (int i = 0; i < 6; i++) { real.Settle(); await Task.Delay(30); }
                real.Click(dialog.FindControl<Button>("NewBtn")!);
                var box = Assert.IsType<TextBox>(exactMatch: false, @object: dialog.FocusManager?.GetFocusedElement());
                Assert.Equal("notes-new", box.SelectedText);
                dialog.KeyTextInput("typed");
                real.Settle();
                Assert.Equal("typed.db", box.Text);
            }
            finally
            {
                dialog.Close();
                NoteStore.DemoDbFile = demo;
                real.Window.Activate();
                real.Settle();
                foreach (string made in Directory.GetFiles(NoteStore.DbDir, "*.db").Except(before)) File.Delete(made);
            }
        });

        // Its folder button opens the notes folder in the desktop's file manager, as Explorer opens it on Windows. Nothing
        // really opens: the test keeps what would.
        [Fact]
        public Task TheFolderButtonOpensTheNotesFolder() => RealWindow.Run(async real =>
        {
            var asked = new System.Collections.Concurrent.ConcurrentQueue<string>(); bool answers = true;
            var (ask, open) = (FolderView.Ask, FolderView.Open);
            FolderView.Ask = (method, path) => { asked.Enqueue(method + " " + path); return Task.FromResult(answers); };
            FolderView.Open = folder => asked.Enqueue("open " + folder);
            var dialog = new DatabasesDialog();
            async Task Asked(params string[] what)
            {
                for (int i = 0; i < 100 && asked.Count < what.Length; i++) { real.Settle(); await Task.Delay(30); }
                Assert.Equal(what, asked); asked.Clear();
            }
            try
            {
                dialog.Show();
                for (int i = 0; i < 6; i++) { real.Settle(); await Task.Delay(30); }
                var button = dialog.FindControl<Button>("ExplorerBtn")!;
                real.Click(button);
                await Asked("ShowFolders " + NoteStore.DbDir);

                // A file in it is picked out in its folder.
                string file = Path.Combine(NoteStore.DbDir, "notes.db");
                FileReveal.Item(file);
                await Asked("ShowItems " + file);

                // Where no file manager answers that call, the folder opens instead.
                answers = false;
                FileReveal.Item(file);
                await Asked("ShowItems " + file, "open " + NoteStore.DbDir);
            }
            finally { (FolderView.Ask, FolderView.Open) = (ask, open); dialog.Close(); real.Window.Activate(); real.Settle(); }
        });
    }
}
