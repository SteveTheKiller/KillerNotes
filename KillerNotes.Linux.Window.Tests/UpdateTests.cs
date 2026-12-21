using System.Net;
using System.Net.Http;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using KillerNotes.Controls;
using KillerNotes.Services;
using Xunit;
using TopLevel = Avalonia.Controls.TopLevel;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Update on Linux, through the real window. GitHub and the package manager are stood in for; nothing
    /// leaves the machine and nothing is installed.</summary>
    public sealed class UpdateTests
    {
        /// <summary>Answers GitHub's latest-release call with a newer tag.</summary>
        private sealed class NewerRelease : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) =>
                Task.FromResult(request.RequestUri!.AbsolutePath.EndsWith("/releases/latest")
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"tag_name\":\"v9.9.9\",\"draft\":false,\"prerelease\":false}") }
                    : new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        // A package manager that hangs, here a program that keeps its output open, is given up on after its five seconds.
        [Fact]
        public void AnAnswerThatNeverComesIsGivenUpOn()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Assert.Null(LinuxUpdate.Ask("sh", ["-c", "sleep 30"]));
            Assert.InRange(clock.Elapsed.TotalSeconds, 0, 10);
        }

        // Installed from the .deb, with the Killer Tools repo set up: Ctrl+F1 gives the command that upgrades it.
        [Fact]
        public Task ADebInstallGetsItsUpgradeCommand() => RealWindow.Run(async real =>
        {
            var (handler, ask, exists) = (UpdateService.Handler, LinuxUpdate.Ask, LinuxUpdate.Exists);
            UpdateService.Handler = new NewerRelease();
            bool askedOnScreen = false;   // a package manager that is slow to answer must not freeze the window
            LinuxUpdate.Ask = (program, args) =>
            {
                askedOnScreen |= Dispatcher.UIThread.CheckAccess();
                return program == "dpkg-query" ? "killernotes: " + args[^1] + "\n" : null;
            };
            LinuxUpdate.Exists = path => path == "/etc/apt/sources.list.d/killertools.sources";
            try
            {
                real.Window.GetType().GetMethod("ShowAboutOverlay", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(real.Window, null);
                await real.Until(() => real.Named<Avalonia.Controls.Button>("AboutUpdateButton").IsVisible, "the Update row");

                string? shown = null;
                // The dialog is modal, so the look happens inside it.
                Dispatcher.UIThread.Post(async () =>
                {
                    ConfirmDialog? dialog = null;
                    for (int i = 0; i < 60 && dialog == null; i++)
                    {
                        await Task.Delay(30);
                        dialog = Windows().OfType<ConfirmDialog>().FirstOrDefault(w => w.IsVisible);
                    }
                    if (dialog == null) return;
                    real.Settle();
                    shown = string.Join("\n", dialog.GetVisualDescendantsText());
                    Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.Button>(dialog, "OkButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
                    if (dialog.IsVisible) dialog.Close();
                });
                real.Press(Key.F1, RawInputModifiers.Control);
                await real.Until(() => shown != null, "the update dialog");
                Assert.Contains("sudo apt update && sudo apt install --only-upgrade killernotes", shown);
                Assert.False(askedOnScreen);
                var clipboard = TopLevel.GetTopLevel(real.Window)!.Clipboard!;
                await real.Until(() => clipboard.TryGetTextAsync().Result == "sudo apt update && sudo apt install --only-upgrade killernotes", "the copied command");
            }
            finally
            {
                (UpdateService.Handler, LinuxUpdate.Ask, LinuxUpdate.Exists) = (handler, ask, exists);
                foreach (var open in Windows().OfType<ConfirmDialog>().Where(w => w.IsVisible).ToList()) open.Close();
                await CloseAbout(real);
                real.Window.Activate();
                real.Settle();
            }
        });

        // Unpacked from the .tar.gz, no package owns it: Ctrl+F1 points at the release page. Cancel, so no browser opens.
        [Fact]
        public Task ATarballCopyIsSentToTheReleasePage() => RealWindow.Run(async real =>
        {
            var (handler, ask) = (UpdateService.Handler, LinuxUpdate.Ask);
            UpdateService.Handler = new NewerRelease();
            LinuxUpdate.Ask = (_, _) => null;
            try
            {
                real.Window.GetType().GetMethod("ShowAboutOverlay", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(real.Window, null);
                await real.Until(() => real.Named<Avalonia.Controls.Button>("AboutUpdateButton").IsVisible, "the Update row");
                string? shown = null;
                Dispatcher.UIThread.Post(async () =>
                {
                    ConfirmDialog? dialog = null;
                    for (int i = 0; i < 60 && dialog == null; i++)
                    {
                        await Task.Delay(30);
                        dialog = Windows().OfType<ConfirmDialog>().FirstOrDefault(w => w.IsVisible);
                    }
                    if (dialog == null) return;
                    real.Settle();
                    shown = string.Join("\n", dialog.GetVisualDescendantsText());
                    dialog.Close();
                });
                real.Press(Key.F1, RawInputModifiers.Control);
                await real.Until(() => shown != null, "the update dialog");
                Assert.Contains("Download the new version from its release page.", shown);
                Assert.Contains("Open page", shown);
            }
            finally
            {
                (UpdateService.Handler, LinuxUpdate.Ask) = (handler, ask);
                foreach (var open in Windows().OfType<ConfirmDialog>().Where(w => w.IsVisible).ToList()) open.Close();
                await CloseAbout(real);
                real.Window.Activate();
                real.Settle();
            }
        });

        // Ctrl+F1 again while the package manager is still answering the first gives no second dialog.
        [Fact]
        public Task UpdateAskedTwiceWhileThePackageManagerAnswersShowsOneDialog() => RealWindow.Run(async real =>
        {
            var (handler, ask) = (UpdateService.Handler, LinuxUpdate.Ask);
            UpdateService.Handler = new NewerRelease();
            LinuxUpdate.Ask = (_, _) => { Thread.Sleep(600); return null; };
            var seen = new HashSet<ConfirmDialog>();
            try
            {
                real.Window.GetType().GetMethod("ShowAboutOverlay", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(real.Window, null);
                await real.Until(() => real.Named<Avalonia.Controls.Button>("AboutUpdateButton").IsVisible, "the Update row");
                bool again = false;
                Dispatcher.UIThread.Post(async () =>
                {
                    await Task.Delay(200);   // inside the wait for the first answer
                    real.Press(Key.F1, RawInputModifiers.Control);
                    again = true;
                });
                Dispatcher.UIThread.Post(async () =>
                {
                    for (int i = 0; i < 150; i++)
                    {
                        await Task.Delay(30);
                        foreach (var dialog in Windows().OfType<ConfirmDialog>().Where(w => w.IsVisible).ToList()) { seen.Add(dialog); dialog.Close(); }
                    }
                });
                real.Press(Key.F1, RawInputModifiers.Control);
                await real.Until(() => again, "the second Ctrl+F1");
                await Task.Delay(2500);
                Assert.Single(seen);
            }
            finally
            {
                (UpdateService.Handler, LinuxUpdate.Ask) = (handler, ask);
                foreach (var open in Windows().OfType<ConfirmDialog>().Where(w => w.IsVisible).ToList()) open.Close();
                await CloseAbout(real);
                real.Window.Activate();
                real.Settle();
            }
        });

        /// <summary>Serves one release: its SHA256SUMS.txt and one asset.</summary>
        private sealed class Release(string asset, byte[] file, string sums) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
            {
                string path = request.RequestUri!.AbsolutePath;
                var answer = path.EndsWith("/v9.9.9/SHA256SUMS.txt") ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(sums) }
                    : path.EndsWith("/v9.9.9/" + asset) ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(file) }
                    : new HttpResponseMessage(HttpStatusCode.NotFound);
                return Task.FromResult(answer);
            }
        }

        // An AppImage takes the new one only when its checksum matches, beside itself and runnable, and the helper swaps it in
        // once this process is gone and opens it. The helper here is the real one, on a stand-in AppImage in a folder of its own.
        [Fact]
        public async Task AnAppImageSwapsInTheCheckedDownload()
        {
            string folder = Directory.CreateTempSubdirectory("kn-appimage-").FullName;
            var (handler, appImage, asset, start) = (UpdateService.Handler, LinuxUpdate.AppImage, LinuxUpdate.AppImageAsset, LinuxUpdate.Start);
            try
            {
                string image = Path.Combine(folder, "KillerNotes.AppImage"), opened = Path.Combine(folder, "opened");
                File.WriteAllText(image, "old");
                // The new one is a script, so opening it can be seen.
                byte[] fresh = System.Text.Encoding.ASCII.GetBytes($"#!/bin/sh\necho new > '{opened}'\n");
                string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(fresh)).ToLowerInvariant();
                LinuxUpdate.AppImage = () => image;
                LinuxUpdate.AppImageAsset = "KillerNotes-x86_64.AppImage";

                // A checksum for something else: refused, and nothing is left behind.
                UpdateService.Handler = new Release(LinuxUpdate.AppImageAsset, fresh, new string('0', 64) + "  KillerNotes-x86_64.AppImage\n");
                await Assert.ThrowsAsync<UpdateVerificationException>(() => UpdateService.DownloadAsync("v9.9.9"));
                Assert.Equal([image], Directory.GetFiles(folder));

                UpdateService.Handler = new Release(LinuxUpdate.AppImageAsset, fresh, hash + "  KillerNotes-x86_64.AppImage\n");
                string download = await UpdateService.DownloadAsync("v9.9.9");
                Assert.Equal(folder, Path.GetDirectoryName(download));
                Assert.True(File.GetUnixFileMode(download).HasFlag(UnixFileMode.UserExecute));

                // The helper waits for the process it is given. Here that is a stand-in that ends after a moment.
                using var standIn = System.Diagnostics.Process.Start("sleep", "1")!;
                System.Diagnostics.ProcessStartInfo? helper = null;
                LinuxUpdate.Start = info => { helper = info; return true; };
                UpdateService.StartSwap(download, "9.9.9");
                Assert.NotNull(helper);
                helper!.ArgumentList[3] = standIn.Id.ToString();   // the app's own id, swapped for the stand-in's
                using var running = System.Diagnostics.Process.Start(helper)!;
                Assert.False(File.Exists(opened));                    // not while the process it waits for runs
                Assert.True(running.WaitForExit(10_000));
                Assert.Equal("new", File.ReadAllText(opened).Trim());
                Assert.Equal(fresh, File.ReadAllBytes(image));
                Assert.False(File.Exists(download));
            }
            finally
            {
                (UpdateService.Handler, LinuxUpdate.AppImage, LinuxUpdate.AppImageAsset, LinuxUpdate.Start) = (handler, appImage, asset, start);
                Directory.Delete(folder, recursive: true);
            }
        }

        /// <summary>Closes the About card the way its close button does, so the next test starts with nothing over the note.</summary>
        private static async Task CloseAbout(RealWindow real)
        {
            real.Window.GetType().GetMethod("AboutClose_Click", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(real.Window, [real.Window, new Avalonia.Interactivity.RoutedEventArgs()]);
            await real.Until(() => !real.Named<Avalonia.Controls.Control>("AboutOverlay").IsVisible, "the About card to close");
        }

        private static IEnumerable<Avalonia.Controls.Window> Windows() =>
            ((IClassicDesktopStyleApplicationLifetime)Avalonia.Application.Current!.ApplicationLifetime!).Windows;
    }

    internal static class DialogText
    {
        internal static IEnumerable<string> GetVisualDescendantsText(this Avalonia.Visual top) =>
            Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(top).OfType<Avalonia.Controls.TextBlock>()
                .Select(t => t.Text ?? "").Concat(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(top)
                .OfType<Avalonia.Controls.SelectableTextBlock>().Select(t => t.Text ?? ""));
    }
}
