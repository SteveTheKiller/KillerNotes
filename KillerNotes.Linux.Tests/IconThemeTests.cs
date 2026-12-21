using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>The file window shows the desktop's own icons, as Explorer shows Windows' own: a file's type comes from
    /// shared-mime-info, as the desktop reads it, and its icon from the desktop's icon theme.</summary>
    public sealed class IconThemeTests
    {
        private static readonly MimeIcons Types = MimeIcons.Parse(
            [
                "# a comment",
                "50:text/plain:*.txt",
                "50:text/markdown:*.md",
                "80:text/x-readme:README*",
                "50:application/zip:*.zip",
                "50:image/png:*.png",
                "90:text/x-c:*.C:cs",
                "50:text/x-c++src:*.C",
            ],
            ["application/zip:package-x-generic"]);

        [Fact]
        public void AFileGoesByItsTypesIconThenTheGenericOne() =>
            Assert.Equal(["text-plain", "text-x-generic"], Types.Names("Notes.txt"));

        [Fact]
        public void TheExtensionIsReadWhateverItsCase() =>
            Assert.Equal("text-markdown", Types.Names("Todo.MD")[0]);

        [Fact]
        public void TheHeavierPatternWins() =>
            Assert.Equal("text-x-readme", Types.Names("README.txt")[0]);

        [Fact]
        public void AnArchiveTakesTheGenericIconItsTypeNames() =>
            Assert.Equal(["application-zip", "package-x-generic"], Types.Names("photos.zip"));

        [Fact]
        public void ACaseSensitivePatternOnlyMatchesItsCase()
        {
            Assert.Equal("text-x-c", Types.Names("main.C")[0]);
            Assert.Equal("text-x-c++src", Types.Names("main.c")[0]);
        }

        [Fact]
        public void ACharacterClassMatchesAnyOfItsLetters()
        {
            var types = MimeIcons.Parse(["50:text/x-chdr:*.[hH]", "50:text/x-log:*.log[0-9]"], []);
            Assert.Equal("text-x-chdr", types.Names("main.h")[0]);
            Assert.Equal("text-x-log", types.Names("app.log3")[0]);
            Assert.Equal(["application-x-generic"], types.Names("app.logx"));
        }

        // update-mime-database for one person's own types writes a small database in ~/.local/share/mime, and the
        // desktop reads that and the system's together.
        [Fact]
        public void EveryDataFolderIsRead()
        {
            string root = Path.Combine(Path.GetTempPath(), "kn-mime-" + Guid.NewGuid().ToString("N"));
            try
            {
                string mine = Path.Combine(root, "mine", "mime"), system = Path.Combine(root, "system", "mime");
                Directory.CreateDirectory(mine);
                Directory.CreateDirectory(system);
                File.WriteAllLines(Path.Combine(mine, "globs2"), ["50:application/x-game-save:*.sav", "50:text/x-mine:*.txt"]);
                File.WriteAllLines(Path.Combine(system, "globs2"), ["50:text/plain:*.txt", "50:application/zip:*.zip"]);
                File.WriteAllLines(Path.Combine(system, "generic-icons"), ["application/zip:package-x-generic"]);
                var types = MimeIcons.FromFolders([Path.Combine(root, "mine"), Path.Combine(root, "system")])!;
                Assert.Equal("application-x-game-save", types.Names("level.sav")[0]);
                Assert.Equal(["application-zip", "package-x-generic"], types.Names("photos.zip"));
                Assert.Equal("text-x-mine", types.Names("notes.txt")[0]);   // the person's own wins a tie
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void AnUnknownFileIsAGenericOne() =>
            Assert.Equal(["application-x-generic"], Types.Names("thing.zzz"));

        // A folder of icon themes: Plain inherits Base, which has 16 px pictures and a scalable set; hicolor has one icon.
        private sealed class Themes : IDisposable
        {
            internal readonly string Root = Path.Combine(Path.GetTempPath(), "kn-icons-" + Guid.NewGuid().ToString("N"));

            internal Themes()
            {
                Theme("Plain", "Inherits=Base\nDirectories=16x16/places\n[16x16/places]\nSize=16\nType=Fixed\n");
                Theme("Base", "Directories=16x16/mimetypes,32x32/devices,scalable/mimetypes\n[16x16/mimetypes]\nSize=16\n[32x32/devices]\nSize=32\n" +
                              "[scalable/mimetypes]\nSize=128\nType=Scalable\nMinSize=8\nMaxSize=512\n");
                Theme("hicolor", "Directories=48x48/apps\n[48x48/apps]\nSize=48\n");
                Icon("Plain/16x16/places/folder.png");
                Icon("Base/16x16/mimetypes/text-plain.png");
                Icon("Base/scalable/mimetypes/text-plain.svg");
                Icon("Base/scalable/mimetypes/image-png.svg");
                Icon("Base/32x32/devices/drive-harddisk.png");
                Icon("hicolor/48x48/apps/killernotes.png");
            }

            private void Theme(string name, string index) =>
                File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(Root, name)).FullName, "index.theme"), "[Icon Theme]\nName=" + name + "\n" + index);

            private void Icon(string path)
            {
                string at = Path.Combine(Root, path);
                Directory.CreateDirectory(Path.GetDirectoryName(at)!);
                File.WriteAllText(at, "");
            }

            internal string? Find(int size, params string[] names) =>
                IconTheme.Find(names, size, "Plain", [Root]) is { } found ? Path.GetRelativePath(Root, found).Replace('\\', '/') : null;

            public void Dispose() => Directory.Delete(Root, true);
        }

        [Fact]
        public void TheThemesOwnIconComesFirst()
        {
            using var themes = new Themes();
            Assert.Equal("Plain/16x16/places/folder.png", themes.Find(16, "folder"));
        }

        [Fact]
        public void AnIconTheThemeLacksComesFromTheOneItInherits()
        {
            using var themes = new Themes();
            Assert.Equal("Base/16x16/mimetypes/text-plain.png", themes.Find(16, "text-plain"));
        }

        [Fact]
        public void AScalableIconServesASizeWithNoPicture()
        {
            using var themes = new Themes();
            Assert.Equal("Base/scalable/mimetypes/text-plain.svg", themes.Find(48, "text-plain"));
        }

        [Fact]
        public void WithNoIconOfTheSizeTheNearestOneServes()
        {
            using var themes = new Themes();
            Assert.Equal("Base/32x32/devices/drive-harddisk.png", themes.Find(16, "drive-harddisk"));
        }

        [Fact]
        public void TheNextNameIsTriedWhenTheFirstHasNoIcon()
        {
            using var themes = new Themes();
            Assert.Equal("Base/scalable/mimetypes/image-png.svg", themes.Find(16, "image-x-photoshop", "image-png"));
        }

        [Fact]
        public void KdeGoesByItsOwnSettingThenBreeze()
        {
            Assert.Equal("Papirus", IconTheme.Chosen("KDE", portal: "Adwaita", kdeglobals: "[General]\nx=1\n[Icons]\nTheme=Papirus\n", gtk: null));
            Assert.Equal("breeze", IconTheme.Chosen("KDE", portal: null, kdeglobals: null, gtk: null));
        }

        [Fact]
        public void OtherDesktopsGoByThePortalThenGtksSettings()
        {
            Assert.Equal("Yaru", IconTheme.Chosen("ubuntu:GNOME", portal: "Yaru", kdeglobals: null, gtk: "[Settings]\ngtk-icon-theme-name=Mint-Y\n"));
            Assert.Equal("Mint-Y", IconTheme.Chosen("X-Cinnamon", portal: null, kdeglobals: null, gtk: "[Settings]\ngtk-icon-theme-name = Mint-Y\n"));
            Assert.Equal("Adwaita", IconTheme.Chosen(null, portal: null, kdeglobals: null, gtk: null));
        }

        [Fact]
        public void HicolorIsAskedLast()
        {
            using var themes = new Themes();
            Assert.Equal("hicolor/48x48/apps/killernotes.png", themes.Find(16, "killernotes"));
            Assert.Null(themes.Find(16, "nothing-like-it"));
        }
    }

    /// <summary>A test that needs the desktop's picture reader: skipped, with the reason, where gdk-pixbuf or its SVG
    /// loader isn't installed, so a bare machine says what is missing instead of failing. The Linux lab machines
    /// (SN03, SN04) have both, so the tests run there.</summary>
    public sealed class PictureReaderFactAttribute : FactAttribute
    {
        private static readonly string? Missing = Probe();

        public PictureReaderFactAttribute() { if (Missing != null) Skip = Missing; }

        /// <summary>Why the reader can't be used, or null when it can.</summary>
        internal static string? Probe(string library = "libgdk_pixbuf-2.0.so.0")
        {
            if (!System.Runtime.InteropServices.NativeLibrary.TryLoad(library, out var handle))
                return $"needs gdk-pixbuf ({library}): install libgdk-pixbuf-2.0-0, or run on SN03/SN04";
            System.Runtime.InteropServices.NativeLibrary.Free(handle);
            string svg = Path.Combine(Path.GetTempPath(), "kn-probe-" + Guid.NewGuid().ToString("N") + ".svg");
            try
            {
                File.WriteAllText(svg, "<svg xmlns='http://www.w3.org/2000/svg' width='8' height='8'/>");
                return IconTheme.Decode(svg, 8) == null ? "needs gdk-pixbuf's SVG loader: install librsvg2-common, or run on SN03/SN04" : null;
            }
            finally { File.Delete(svg); }
        }
    }

    public sealed class PictureReaderProbeTests
    {
        [Fact]
        public void AMissingReaderIsNamed() =>
            Assert.Contains("needs gdk-pixbuf", PictureReaderFactAttribute.Probe("libnot-a-real-reader.so.0"));
    }

    /// <summary>Icon files are read by the desktop's own picture reader, so SVG themes (Adwaita, Breeze) show too.</summary>
    public sealed class IconPictureTests
    {
        [PictureReaderFact]
        public void AnSvgIconIsDrawnAtTheSizeAskedFor()
        {
            string svg = Path.Combine(Path.GetTempPath(), "kn-icon-" + Guid.NewGuid().ToString("N") + ".svg");
            File.WriteAllText(svg, "<svg xmlns='http://www.w3.org/2000/svg' width='128' height='128'><rect x='16' y='16' width='96' height='96' fill='#ff0000'/></svg>");
            try
            {
                var (width, height, rgba) = IconTheme.Decode(svg, 24) ?? throw new Xunit.Sdk.XunitException("gdk-pixbuf read nothing");
                Assert.Equal((24, 24), (width, height));
                int middle = (12 * 24 + 12) * 4;
                Assert.Equal((255, 0, 0, 255), (rgba[middle], rgba[middle + 1], rgba[middle + 2], rgba[middle + 3]));
                Assert.True(rgba[3] < 20, "the corner, outside the square, stays clear");
            }
            finally { File.Delete(svg); }
        }

        [PictureReaderFact]
        public void AFileThatIsNoPictureGivesNone()
        {
            string bad = Path.Combine(Path.GetTempPath(), "kn-icon-" + Guid.NewGuid().ToString("N") + ".png");
            File.WriteAllText(bad, "not a picture");
            try { Assert.Null(IconTheme.Decode(bad, 16)); }
            finally { File.Delete(bad); }
        }
    }
}
