using KillerNotes.Controls;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>The file picker's folder tree.</summary>
    public sealed class FolderTreeTests
    {
        [Fact]
        public async Task AFolderNamedLikeAnotherExceptForCapitalsJoinsTheTree()
        {
            string home = Directory.CreateTempSubdirectory("kn-tree-").FullName;
            try
            {
                Directory.CreateDirectory(Path.Combine(home, "Docs"));
                var node = new FolderNode(home, "home", true);
                await node.LoadChildrenAsync();
                var first = Assert.Single(node.Children);

                Directory.CreateDirectory(Path.Combine(home, "docs"));
                await node.RefreshAsync();
                Assert.Equal(["Docs", "docs"], node.Children.Select(c => c.Name).Order(StringComparer.Ordinal));
                Assert.Contains(first, node.Children);   // what was open stays open

                Directory.Delete(Path.Combine(home, "Docs"));
                await node.RefreshAsync();
                Assert.Equal("docs", Assert.Single(node.Children).Name);
            }
            finally { Directory.Delete(home, true); }
        }
    }
}
