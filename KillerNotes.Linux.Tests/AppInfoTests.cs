using System.Text.RegularExpressions;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>What About says this build is.</summary>
    public sealed class AppInfoTests
    {
        // Setup and the registry belong to Windows. The shared list takes in all of Services.
        [Theory]
        [InlineData("CommandLinePath")]
        [InlineData("InstallerExitCodes")]
        [InlineData("OneDriveFolders")]
        public void WindowsSetupIsNotInTheLinuxApp(string type) =>
            Assert.DoesNotContain(typeof(App).Assembly.GetTypes(), t => t.Name == type);

        [Fact]
        public void TheReleaseDateIsTheWindowsApps()
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(folder!.FullName, "KillerNotes.csproj"))) folder = folder.Parent;
            string windows = File.ReadAllText(Path.Combine(folder.FullName, "KillerNotes.csproj"));
            Assert.Equal(Regex.Match(windows, "<ReleaseDate>([0-9-]{10})</ReleaseDate>").Groups[1].Value, AppInfo.ReleaseDate);
        }
    }
}
