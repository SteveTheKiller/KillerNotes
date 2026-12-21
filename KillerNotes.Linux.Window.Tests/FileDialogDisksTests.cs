using KillerNotes.Controls;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The file window in its own real window: its folder tree starts at the disks people use, as Explorer's
    /// starts at the drives, not at every mount the kernel keeps.</summary>
    public sealed class FileDialogDisksTests
    {
        [Fact]
        public Task TheTreeStartsAtTheDisks() => RealWindow.Run(async real =>
        {
            var dialog = new FileDialog(FileDialogMode.Folder);
            try
            {
                // ShowDialog's own loop doesn't run headless, so the window is set up as it would and shown.
                dialog.Prepare();
                dialog.Show();
                await real.Until(() => dialog.TreeRoots.Count > 0, "the tree has its roots");
                for (int i = 0; i < 6; i++) { real.Settle(); await Task.Delay(30); }
                RealWindow.Shoot("file-window-disks", dialog);
                Assert.Contains(dialog.TreeRoots, r => r.Path == "/");
                Assert.DoesNotContain(dialog.TreeRoots, r => r.Path.StartsWith("/proc") || r.Path.StartsWith("/sys") || r.Path.StartsWith("/run/user"));
            }
            finally { dialog.Close(); real.Window.Activate(); real.Settle(); }
        });
    }
}
