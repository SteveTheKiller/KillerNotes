using System.Net;
using System.Net.Http;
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
    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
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

        /// <summary>GitHub's API refuses, as it does after 60 checks an hour from one address. The release page may still answer.</summary>
        private sealed class Refusing(string? latest) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
            {
                if (latest == null || request.RequestUri!.Host != "github.com") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
                var page = new HttpResponseMessage(HttpStatusCode.Redirect);
                page.Headers.Location = new Uri("https://github.com/SteveTheKiller/KillerNotes/releases/tag/" + latest);
                return Task.FromResult(page);
            }
        }

        [Fact]
        public async Task ARefusedCheckAsksTheReleasePageAndOnlyThenFails()
        {
            var handler = UpdateService.Handler;
            try
            {
                UpdateService.Handler = new Refusing("v9.9.9");
                Assert.Equal("v9.9.9", await UpdateService.CheckAsync(new Version(2, 0, 2)));
                UpdateService.Handler = new Refusing("v2.0.2");
                Assert.Null(await UpdateService.LatestAsync(new Version(2, 0, 2)));
                UpdateService.Handler = new Refusing(null);
                await Assert.ThrowsAnyAsync<HttpRequestException>(() => UpdateService.LatestAsync(new Version(2, 0, 2)));
            }
            finally { UpdateService.Handler = handler; }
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

        // Without the repo set up, the line sets it up first. A download that fails has to stop it there: piped into another
        // program, it would leave an empty key behind and go on.
        [Fact]
        public void TheLineThatSetsUpTheRepoStopsAtAFailedDownload()
        {
            var exists = LinuxUpdate.Exists;
            LinuxUpdate.Exists = _ => false;
            try
            {
                string line = LinuxUpdate.Command(LinuxInstall.Deb, "killernotes");
                // Run with stand-ins for the programs, none of which touches the system: this curl fails.
                var run = new System.Diagnostics.ProcessStartInfo("sh") { RedirectStandardOutput = true };
                run.ArgumentList.Add("-c");
                run.ArgumentList.Add("sudo() { \"$@\"; }; curl() { return 22; }; tee() { cat > /dev/null; }; apt() { echo apt; }; " + line);
                using var shell = System.Diagnostics.Process.Start(run)!;
                Assert.Equal("", shell.StandardOutput.ReadToEnd());
                shell.WaitForExit();
                Assert.NotEqual(0, shell.ExitCode);
            }
            finally { LinuxUpdate.Exists = exists; }
        }

        // The new copy can't be moved into place, so the old one opens again and the download doesn't stay beside it.
        [Fact]
        public void AnAppImageThatCannotBeSwappedOpensAgain()
        {
            string folder = Directory.CreateTempSubdirectory("kn-appimage-").FullName, download = Path.Combine(folder, ".new");
            string image = Path.Combine(folder, "KillerNotes.AppImage"), opened = Path.Combine(folder, "opened");
            var (appImage, start) = (LinuxUpdate.AppImage, LinuxUpdate.Start);
            try
            {
                File.WriteAllText(download, "new");
                File.WriteAllText(image, $"#!/bin/sh\necho old > '{opened}'\n");
                File.SetUnixFileMode(image, UnixFileMode.UserRead | UnixFileMode.UserExecute);
                System.Diagnostics.ProcessStartInfo? helper = null;
                LinuxUpdate.AppImage = () => image;
                LinuxUpdate.Start = info => { helper = info; return true; };
                UpdateService.StartSwap(download, "9.9.9");
                using var gone = System.Diagnostics.Process.Start("true")!;
                gone.WaitForExit();
                helper!.ArgumentList[3] = gone.Id.ToString();
                helper.ArgumentList[1] = "mv() { return 1; }; " + helper.ArgumentList[1];   // a disk that won't take it
                using var running = System.Diagnostics.Process.Start(helper)!;
                Assert.True(running.WaitForExit(10_000));
                Assert.Equal("old", File.Exists(opened) ? File.ReadAllText(opened).Trim() : "nothing");
                Assert.False(File.Exists(download));
                // The copy that opens again hears of it once, and Update then goes to the release page.
                Assert.True(LinuxUpdate.TakeFailedSwap());
                Assert.False(LinuxUpdate.TakeFailedSwap());
            }
            finally
            {
                (LinuxUpdate.AppImage, LinuxUpdate.Start) = (appImage, start);
                Directory.Delete(folder, recursive: true);
            }
        }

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
            bool over = false;   // or it would close the next test's questions too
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
                        if (over) return;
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
                over = true;
                (UpdateService.Handler, LinuxUpdate.Ask) = (handler, ask);
                foreach (var open in Windows().OfType<ConfirmDialog>().Where(w => w.IsVisible).ToList()) open.Close();
                await CloseAbout(real);
                real.Window.Activate();
                real.Settle();
            }
        });

        // A release as release.ps1 writes one, signed by gpg 2.4 with an ed25519 key made for this test, whose private part was
        // thrown away. The AppImage in it is a script, so opening it can be seen.
        private static readonly byte[] SignedFile = System.Text.Encoding.ASCII.GetBytes("#!/bin/sh\necho new > \"${0%/*}/opened\"\n");
        private const string SignedList = "147b0ab2e1eaad7c331a57a2ac58e4413f17aaa1c9d128f2e765fa6a503ea0fc  KillerNotes-x86_64.AppImage\nVersion  9.9.9\n";
        private static readonly byte[] Signature = Convert.FromHexString(
            "88750400160A001D162104A4AA3C17E9F0A859C7767A4B5DDCF31A8264699405026B29F65C000A09105DDCF31A82646994C2AB0100A487B206B79D2E811EA0A247904D1313"
            + "B0F86D8260C309C9BB0E95C4F640178400FB056339A58D53D8B388429F684F5205AE6D4B8C263D2AD94AFC0E3C4F396A4F01");
        private static readonly byte[] SigningKey = Convert.FromHexString("F828386F2A8482CF4FDF1820D12BA83F5E46D98B78CE17E46DBC71319D5463F5");

        // release.ps1 puts the version on the list's first line, and every copy still finds its own file's checksum below it.
        [Fact]
        public void TheVersionLineLeavesEveryChecksumReadable()
        {
            string list = "Version  2.0.1\r\nKillerNotes.exe  " + new string('a', 64) + "\r\nKillerNotes-x86_64.AppImage  " + new string('b', 64) + "\r\n";
            Assert.Equal(new string('a', 64), UpdateService.ChecksumFor(list, "KillerNotes.exe"));
            Assert.Equal(new string('b', 64), UpdateService.ChecksumFor(list, "KillerNotes-x86_64.AppImage"));
            Assert.Null(UpdateService.ChecksumFor(list, "Version"));
        }

        /// <summary>Serves one release: its SHA256SUMS.txt, the list's signature if it has one, and one asset.</summary>
        private sealed class Release(string asset, byte[] file, string sums, byte[]? signature) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
            {
                string path = request.RequestUri!.AbsolutePath;
                var answer = path.EndsWith("/v9.9.9/SHA256SUMS.txt") ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(sums) }
                    : path.EndsWith("/v9.9.9/SHA256SUMS.txt.sig") && signature != null ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(signature) }
                    : path.EndsWith("/v9.9.9/" + asset) ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(file) }
                    : new HttpResponseMessage(HttpStatusCode.NotFound);
                return Task.FromResult(answer);
            }
        }

        // An AppImage takes the new one only when the package key signed the checksums and its own matches, beside itself and runnable, and the helper swaps it in
        // once this process is gone and opens it. The helper here is the real one, on a stand-in AppImage in a folder of its own.
        [Fact]
        public async Task AnAppImageSwapsInTheCheckedDownload()
        {
            string folder = Directory.CreateTempSubdirectory("kn-appimage-").FullName;
            var (handler, appImage, asset, start) = (UpdateService.Handler, LinuxUpdate.AppImage, LinuxUpdate.AppImageAsset, LinuxUpdate.Start);
            byte[] packageKey = [.. ReleaseSignature.PackageKey];
            try
            {
                string image = Path.Combine(folder, "KillerNotes.AppImage"), opened = Path.Combine(folder, "opened");
                File.WriteAllText(image, "old");
                LinuxUpdate.AppImage = () => image;
                LinuxUpdate.AppImageAsset = "KillerNotes-x86_64.AppImage";

                // Signed with a key that isn't the package key: refused, and nothing is left behind.
                UpdateService.Handler = new Release(LinuxUpdate.AppImageAsset, SignedFile, SignedList, Signature);
                await Assert.ThrowsAsync<UpdateVerificationException>(() => UpdateService.DownloadAsync("v9.9.9"));

                // From here the test's own key stands in for it. No signature, a list that was changed, a file that was changed.
                SigningKey.CopyTo(ReleaseSignature.PackageKey, 0);
                UpdateService.Handler = new Release(LinuxUpdate.AppImageAsset, SignedFile, SignedList, null);
                await Assert.ThrowsAnyAsync<Exception>(() => UpdateService.DownloadAsync("v9.9.9"));
                UpdateService.Handler = new Release(LinuxUpdate.AppImageAsset, SignedFile, SignedList.Replace("147b", "247b"), Signature);
                await Assert.ThrowsAsync<UpdateVerificationException>(() => UpdateService.DownloadAsync("v9.9.9"));
                UpdateService.Handler = new Release(LinuxUpdate.AppImageAsset, [.. SignedFile, (byte)'\n'], SignedList, Signature);
                await Assert.ThrowsAsync<UpdateVerificationException>(() => UpdateService.DownloadAsync("v9.9.9"));
                Assert.Equal([image], Directory.GetFiles(folder));

                UpdateService.Handler = new Release(LinuxUpdate.AppImageAsset, SignedFile, SignedList, Signature);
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
                Assert.Equal(SignedFile, File.ReadAllBytes(image));
                Assert.False(File.Exists(download));
            }
            finally
            {
                packageKey.CopyTo(ReleaseSignature.PackageKey, 0);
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

        private static IEnumerable<Avalonia.Controls.Window> Windows() => RealWindow.Windows;
    }

    internal static class DialogText
    {
        internal static IEnumerable<string> GetVisualDescendantsText(this Avalonia.Visual top) =>
            Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(top).OfType<Avalonia.Controls.TextBlock>()
                .Select(t => t.Text ?? "").Concat(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(top)
                .OfType<Avalonia.Controls.SelectableTextBlock>().Select(t => t.Text ?? ""));
    }
}
