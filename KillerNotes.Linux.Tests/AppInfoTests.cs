using System.Text.RegularExpressions;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>What About says this build is.</summary>
    public sealed class AppInfoTests
    {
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
