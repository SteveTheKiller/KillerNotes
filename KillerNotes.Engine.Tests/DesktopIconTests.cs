using System;
using System.IO;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>When the copy for everyone replaces the account's own copy, the desktop icon goes over to it. The desktop here
    /// is a folder of the test's own.</summary>
    public sealed class DesktopIconTests : IDisposable
    {
        private readonly string _desktop = Path.Combine(Path.GetTempPath(), "kn-desktop-" + Guid.NewGuid().ToString("N"));
        private readonly string _icon;

        public DesktopIconTests()
        {
            Directory.CreateDirectory(_desktop);
            _icon = Path.Combine(_desktop, "KillerNotes.lnk");
        }

        public void Dispose() => Directory.Delete(_desktop, recursive: true);

        [Fact]
        public void TheIconGoesOverToTheCopyThatStays()
        {
            File.WriteAllText(_icon, "own");
            DesktopIcon.HandOver(_icon, link => File.WriteAllText(link, "everyone"), () => File.Delete(_icon));
            Assert.True(File.Exists(_icon), "The icon is gone.");
            Assert.Equal("everyone", File.ReadAllText(_icon));
        }

        [Fact]
        public void NoIconComesUpWhereThereWasNone()
        {
            DesktopIcon.HandOver(_icon, link => File.WriteAllText(link, "everyone"), () => { });
            Assert.False(File.Exists(_icon));
        }

        [Fact]
        public void ARemovalThatFailsLeavesTheIconWithItsCopy()
        {
            File.WriteAllText(_icon, "own");
            Assert.Throws<IOException>(() => DesktopIcon.HandOver(_icon, link => File.WriteAllText(link, "everyone"), () =>
            {
                File.Delete(_icon);
                throw new IOException("The copy is open.");
            }));
            Assert.True(File.Exists(_icon), "The icon is gone.");
            Assert.Equal("own", File.ReadAllText(_icon));
        }
    }
}
