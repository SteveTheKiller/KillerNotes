using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// The file dialog lists a OneDrive folder only while Explorer shows that account (KillerUI 6d2c654).
    /// SameFolder is this app's net48 version of the kit's, so it is checked here.
    /// </summary>
    public sealed class OneDriveFoldersTests
    {
        [Fact]
        public void FoldersMatchWhateverTheirCaseOrTrailingSeparator()
        {
            Assert.True(OneDriveFolders.SameFolder(@"C:\Users\Pat\OneDrive", @"c:\users\pat\onedrive\"));
            Assert.True(OneDriveFolders.SameFolder(@"C:\Users\Pat\OneDrive/", @"C:\Users\Pat\OneDrive"));
            Assert.False(OneDriveFolders.SameFolder(@"C:\Users\Pat\OneDrive", @"C:\Users\Pat\OneDrive - Work"));
        }

        [Fact]
        public void OnlyAccountsExplorerPinsAreShownOnceEachInAccountOrder()
        {
            var shown = OneDriveFolders.Shown(
                new[] { @"C:\Users\Pat\OneDrive - Work", @"C:\Users\Pat\OneDrive", @"C:\Users\Pat\OneDrive\", @"C:\Old\OneDrive" },
                new[] { (@"C:\Users\Pat\OneDrive", true), (@"C:\Users\Pat\OneDrive - Work\", true), (@"C:\Old\OneDrive", false) });
            Assert.Equal(new[] { @"C:\Users\Pat\OneDrive - Work", @"C:\Users\Pat\OneDrive" }, shown);
        }
    }
}
