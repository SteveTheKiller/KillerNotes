using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>The menu entry a copy run from a folder or an AppImage keeps for itself, with the dock icon's list from the package's own.</summary>
    public sealed class DesktopFileTests : IDisposable
    {
        private static readonly byte[] Icon = [1, 2, 3], Newer = [6, 7, 8];
        private static readonly string Packaged = MenuEntry.Carried().Packaged;

        private readonly string _folder = Directory.CreateTempSubdirectory("kn-linux-tests-").FullName;
        private string Home => Path.Combine(_folder, "home");
        private string Package => Path.Combine(_folder, "usr");
        private string Picture => Path.Combine(Home, "icons", "hicolor", "256x256", "apps", "killernotes.png");
        private string Own => File.ReadAllText(Entry(Home));
        private static string Entry(string data) => Path.Combine(data, "applications", PortalHotkeys.AppId + ".desktop");

        public void Dispose() => Directory.Delete(_folder, true);

        private bool Keep(string program, byte[]? icon = null) => MenuEntry.Keep(Home, [Package], Packaged, MenuEntry.Quote(program), icon ?? Icon);

        private static void Put(string data, string text)
        {
            Directory.CreateDirectory(Path.Combine(data, "applications"));
            File.WriteAllText(Entry(data), text);
        }

        private static Dictionary<string, Dictionary<string, string>> Groups(string text)
        {
            var groups = new Dictionary<string, Dictionary<string, string>>();
            Dictionary<string, string>? group = null;
            foreach (string line in text.Split('\n').Where(l => l.Length > 0))
                if (line[0] == '[') groups.Add(line[1..^1], group = []);
                else group!.Add(line[..line.IndexOf('=')], line[(line.IndexOf('=') + 1)..]);   // Add throws on a key written twice
            return groups;
        }

        [Fact]
        public void TheListOffersWhatPeopleStartWithAPictureInEveryLanguage()
        {
            var groups = Groups(Packaged);
            Assert.Equal("QuickNote;NewNote;Today;Search;Exit;", groups["Desktop Entry"]["Actions"]);
            foreach (var (id, name, german, argument) in new[]
            {
                ("QuickNote", "Quick note", "Schnellnotiz", "--quick-note"),
                ("NewNote", "New note", "Neue Notiz", DockList.New),
                ("Today", "Today's note", "Heutige Notiz", DockList.Today),
                ("Search", "Search all notes", "Alle Notizen durchsuchen", DockList.Search),
                ("Exit", "Exit", "Beenden", App.Exit),
            })
            {
                var group = groups["Desktop Action " + id];
                Assert.Equal(("/opt/KillerNotes/KillerNotes " + argument, name, german), (group["Exec"], group["Name"], group["Name[de]"]));
                Assert.NotEmpty(group["Icon"]);
                Assert.Equal(28, group.Keys.Count(k => k.StartsWith("Name")));
            }
            Assert.Equal(DockList.Today, DockList.From([DockList.Today]));
            Assert.Null(DockList.From(["--quick-note"]));
        }

        [Fact]
        public void ACopyInAFolderKeepsAHiddenEntryWithTheList()
        {
            Assert.True(Keep("/home/someone/My apps/KillerNotes"));
            var own = Groups(Own);
            Assert.Equal("\"/home/someone/My apps/KillerNotes\" %f", own["Desktop Entry"]["Exec"]);
            Assert.Equal("true", own["Desktop Entry"]["NoDisplay"]);
            Assert.Equal("KillerNotes", own["Desktop Entry"]["StartupWMClass"]);
            Assert.False(own["Desktop Entry"].ContainsKey("MimeType"));
            Assert.Equal("\"/home/someone/My apps/KillerNotes\" --today", own["Desktop Action Today"]["Exec"]);
            Assert.DoesNotContain("/opt/", Own);
            Assert.Equal(Icon, File.ReadAllBytes(Picture));
        }

        [Fact]
        public void ItFollowsAMovedCopyAndItsNewIcon()
        {
            Keep("/home/someone/KillerNotes");
            Assert.False(Keep("/moved/KillerNotes", Newer));
            Assert.Equal("/moved/KillerNotes %f", Groups(Own)["Desktop Entry"]["Exec"]);
            Assert.Equal(Newer, File.ReadAllBytes(Picture));
        }

        /// <summary>2.0.1 and older wrote an entry without the list, and it is still there.</summary>
        [Fact]
        public void AnEntryFromAnOlderVersionGetsTheList()
        {
            Put(Home, "[Desktop Entry]\nType=Application\nName=KillerNotes\nExec=\"/home/someone/KillerNotes\"\nIcon=killernotes\nCategories=Office;\nStartupWMClass=KillerNotes\nNoDisplay=true\n");
            Keep("/home/someone/KillerNotes");
            Assert.Contains("[Desktop Action Today]", Own);
        }

        [Fact]
        public void ThePackageTakesAwayAnEntryThatWouldHideItsOwn()
        {
            Keep("/home/someone/KillerNotes");
            Put(Package, "[Desktop Entry]\n");
            Keep("/opt/KillerNotes/KillerNotes");
            Assert.False(File.Exists(Entry(Home)));
            Assert.False(File.Exists(Picture));
            Assert.True(File.Exists(Entry(Package)));
        }

        [Fact]
        public void AnEntrySomeoneWroteOrChangedStays()
        {
            Keep("/home/someone/KillerNotes");
            string changed = Own.Replace("NoDisplay=true", "NoDisplay=false");
            Put(Home, changed);
            Keep("/moved/KillerNotes");
            Assert.Equal(changed, Own);
            Put(Package, "[Desktop Entry]\n");
            Keep("/opt/KillerNotes/KillerNotes");
            Assert.Equal(changed, Own);
        }
    }
}
