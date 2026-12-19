using System.Collections.Concurrent;
using System.IO.Pipes;
using KillerNotes.Cli;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>One KillerNotes per account, and what a second launch tells the running one.</summary>
    public sealed class OneInstanceTests : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("kn-linux-tests-").FullName;

        public void Dispose() => Directory.Delete(_folder, true);

        [Fact]
        public void OnlyOneCopyHoldsASettingsFolder()
        {
            string settings = Path.Combine(_folder, "settings");
            using (var first = App.Claim(settings))
            {
                Assert.NotNull(first);
                Assert.Null(App.Claim(settings));
            }
            using var next = App.Claim(settings);
            Assert.NotNull(next);   // the first one ended
        }

        [Fact]
        public void NobodyElseMayLookIntoTheSettingsFolder()
        {
            if (OperatingSystem.IsWindows()) return;   // no such rights there
            string settings = Directory.CreateDirectory(Path.Combine(_folder, "open")).FullName;
            File.SetUnixFileMode(settings, (UnixFileMode)0b111_101_101);
            using var held = App.Claim(settings);
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(settings));
        }

        [Fact]
        public void ASecondLaunchHandsOverAFileNameWithALineBreak()
        {
            string name = "KillerNotes-test-" + Guid.NewGuid().ToString("N")[..12];
            const string file = "/home/someone/Notes/set\nlist.knote";
            var heard = new BlockingCollection<string>();
            using var stop = new CancellationTokenSource();
            new Thread(() => App.RunLaunchPipeLoop(() => App.CreateOwnerOnlyPipe(name, PipeDirection.In), heard.Add, _ => { }, stop.Token)) { IsBackground = true }.Start();

            Assert.True(App.HandOver(file, name));
            Assert.True(heard.TryTake(out string? message, 10000), "Nothing arrived.");
            stop.Cancel();
            Assert.Equal(file, Uri.UnescapeDataString(message!));
        }

        [Fact]
        public void APipeNameInUseIsNotSharedWithASecondServer()
        {
            string name = "KillerNotes-test-" + Guid.NewGuid().ToString("N")[..12];
            using var first = App.CreateOwnerOnlyPipe(name, PipeDirection.In);
            Assert.ThrowsAny<Exception>(() => App.CreateOwnerOnlyPipe(name, PipeDirection.In).Dispose());
        }

        [Fact]
        public void TheCommandLineAndTheAppMeetOnTheSameName()
        {
            Assert.Equal(App.McpPipeName, Program.BridgeName);
            Assert.EndsWith(App.FolderId, App.McpPipeName);
            Assert.Equal(16, App.FolderId.Length);   // a socket's path has to stay short
        }
    }
}
