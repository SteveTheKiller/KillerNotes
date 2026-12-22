using System.Diagnostics;
using Avalonia.Controls;
using KillerNotes.Controls;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The Databases window on Linux, clicked in its own real window.</summary>
    public sealed class DatabasesDialogTests
    {
        // Its folder button opens the notes folder in the desktop's file manager, as Explorer opens it on Windows. Nothing
        // really starts: the test keeps what would.
        [Fact]
        public Task TheFolderButtonOpensTheNotesFolder() => RealWindow.Run(async real =>
        {
            var started = new List<ProcessStartInfo>();
            var previous = FileReveal.Start;
            FileReveal.Start = info => { started.Add(info); return true; };
            var dialog = new DatabasesDialog();
            try
            {
                dialog.Show();
                for (int i = 0; i < 6; i++) { real.Settle(); await Task.Delay(30); }
                var button = dialog.FindControl<Button>("ExplorerBtn")!;
                real.Click(button);
                var open = Assert.Single(started);
                Assert.Equal("xdg-open", open.FileName);
                Assert.Equal([NoteStore.DbDir], open.ArgumentList);

                // A file in it is picked out in its folder, through the file manager's own call.
                started.Clear();
                FileReveal.Item(Path.Combine(NoteStore.DbDir, "notes.db"));
                var show = Assert.Single(started);
                Assert.Equal("dbus-send", show.FileName);
                Assert.Contains("org.freedesktop.FileManager1.ShowItems", show.ArgumentList);
                Assert.Contains("array:string:" + new Uri(Path.Combine(NoteStore.DbDir, "notes.db")).AbsoluteUri, show.ArgumentList);

                // dbus-send takes a comma as the end of one file and the start of the next.
                started.Clear();
                FileReveal.Item("/tmp/a, b.db");
                Assert.Contains("array:string:file:///tmp/a%2C%20b.db", Assert.Single(started).ArgumentList);

                // Where no file manager answers that call, the folder opens instead.
                started.Clear();
                FileReveal.Start = info => { started.Add(info); return info.FileName != "dbus-send"; };
                FileReveal.Item(Path.Combine(NoteStore.DbDir, "notes.db"));
                Assert.Equal(["dbus-send", "xdg-open"], started.Select(s => s.FileName));
            }
            finally { FileReveal.Start = previous; dialog.Close(); real.Window.Activate(); real.Settle(); }
        });
    }
}
