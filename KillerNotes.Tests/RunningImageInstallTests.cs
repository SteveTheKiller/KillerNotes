using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>The elevated silent install copies the image this process mapped, so a file another
    /// user swaps in at the start path never lands in Program Files under the app's name.</summary>
    public sealed class RunningImageInstallTests
    {
        [Fact]
        public void InstallingTheRunningImagePublishesExactlyTheMappedBytes()
        {
            string folder = Path.Combine(Path.GetTempPath(), "KillerNotes.Tests", "running-image-" + Guid.NewGuid().ToString("N"));
            try
            {
                string destination = Path.Combine(folder, "copy.exe");
                ExecutableDeployment.InstallRunningImage(destination, requireSignature: false);

                string running = Process.GetCurrentProcess().MainModule!.FileName;
                using var sha = SHA256.Create();
                Assert.True(sha.ComputeHash(File.ReadAllBytes(running)).SequenceEqual(sha.ComputeHash(File.ReadAllBytes(destination))));
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }
    }
}
