using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>The menu entry a copy run from a folder writes for itself, and the package's own.</summary>
    public sealed class DesktopFileTests : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("kn-linux-tests-").FullName;
        private string Home => Path.Combine(_folder, "home");
        private string Package => Path.Combine(_folder, "usr");
        private static string Entry(string data) => Path.Combine(data, "applications", PortalHotkeys.AppId + ".desktop");

        public void Dispose() => Directory.Delete(_folder, true);

        private static void Put(string data, string text)
        {
            Directory.CreateDirectory(Path.Combine(data, "applications"));
            File.WriteAllText(Entry(data), text);
        }

        [Fact]
        public void ACopyInAFolderWritesAHiddenEntryForItself()
        {
            PortalHotkeys.EnsureDesktopFile("/home/someone/KillerNotes/KillerNotes", Home, [Package]);
            string entry = File.ReadAllText(Entry(Home));
            Assert.Contains("Exec=\"/home/someone/KillerNotes/KillerNotes\"", entry);
            Assert.Contains("NoDisplay=true", entry);
        }

        [Fact]
        public void ThePackageTakesAwayAnEntryThatWouldHideItsOwn()
        {
            PortalHotkeys.EnsureDesktopFile("/home/someone/KillerNotes/KillerNotes", Home, [Package]);
            Put(Package, "[Desktop Entry]\n");
            PortalHotkeys.EnsureDesktopFile("/opt/KillerNotes/KillerNotes", Home, [Package]);
            Assert.False(File.Exists(Entry(Home)));
            Assert.True(File.Exists(Entry(Package)));
        }

        [Fact]
        public void AnEntrySomeonePutInTheirMenuStays()
        {
            Put(Home, "[Desktop Entry]\nName=Mine\n");
            Put(Package, "[Desktop Entry]\n");
            PortalHotkeys.EnsureDesktopFile("/opt/KillerNotes/KillerNotes", Home, [Package]);
            Assert.Contains("Mine", File.ReadAllText(Entry(Home)));
        }
    }
}
