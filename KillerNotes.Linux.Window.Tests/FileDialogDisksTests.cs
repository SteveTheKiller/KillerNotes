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

        // The theme menu's switch, on unless it was turned off. A type without a Killer icon keeps the desktop's.
        [Fact]
        public Task TheIconsAreTheKillerIcons() => RealWindow.Run(_ =>
        {
            Assert.True(Services.KillerIcons.Enabled);
            foreach (var (path, isFolder) in new[] { ("/tmp/notes.txt", false), ("/tmp/plan.knote", false), ("/tmp/some folder", true) })
            {
                var icon = Services.KillerIcons.For(path, isFolder, 16);
                Assert.NotNull(icon);
                Assert.Same(icon, Services.ShellIcons.Small(path, isFolder));
            }
            Assert.Null(Services.KillerIcons.For("/tmp/notes.no-such-type", false, 16));
            Assert.NotNull(Services.ShellIcons.Small("/tmp/notes.no-such-type", false));
        });

        // Turned off, they are as Explorer's are Windows' own: files by their type, folders, the home folder and disks, from the desktop's theme.
        [Fact]
        public Task TheIconsAreTheDesktops() => RealWindow.Run(async real =>
        {
            Services.KillerIcons.Set(false);
            try { await TheDesktopsIcons(real); }
            finally { Services.KillerIcons.Set(true); }
        });

        private static async Task TheDesktopsIcons(RealWindow real)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            Assert.Null(Services.KillerIcons.For("/tmp/notes.txt", false, 16));
            Assert.IsAssignableFrom<Avalonia.Media.Imaging.Bitmap>(Services.ShellIcons.Small("/tmp/notes.txt", false));
            Assert.IsAssignableFrom<Avalonia.Media.Imaging.Bitmap>(Services.ShellIcons.Small("/tmp/some folder", true));
            Assert.IsAssignableFrom<Avalonia.Media.Imaging.Bitmap>(Services.ShellIcons.Place(home));
            Assert.IsAssignableFrom<Avalonia.Media.Imaging.Bitmap>(Services.ShellIcons.Place("/"));
            Assert.NotSame(Services.ShellIcons.Small("/tmp/notes.txt", false), Services.ShellIcons.Small("/tmp/song.mp3", false));
            // Read for the screen's pixels: 16 at 100%, 20 at 125%, the same size on screen either way.
            try
            {
                foreach (var (scale, pixels) in new[] { (1.0, 16), (1.25, 20) })
                {
                    Services.IconTheme.Scale = scale;
                    var icon = (Avalonia.Media.Imaging.Bitmap)Services.ShellIcons.Small("/tmp/notes.txt", false)!;
                    Assert.Equal(new Avalonia.PixelSize(pixels, pixels), icon.PixelSize);
                    Assert.Equal(16, icon.Size.Width, 3);
                }
            }
            finally { Services.IconTheme.Scale = 1; }
            var dialog = new FileDialog(FileDialogMode.Open);
            try
            {
                dialog.Prepare();
                dialog.Show();
                for (int i = 0; i < 12; i++) { real.Settle(); await Task.Delay(50); }
                RealWindow.Shoot("file-window-icons", dialog);
            }
            finally { dialog.Close(); real.Window.Activate(); real.Settle(); }
        }
    }
}
