using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>The title bar database name sits on the wordmark's "Killer" baseline, exactly like
    /// KillerPDF's file name. It reads ThemeManager's FileNameTransform and never pins its own shift.</summary>
    public sealed class TitleBarDatabaseNameTests
    {
        private static string Root()
        {
            for (var directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); directory != null; directory = directory.Parent)
                if (File.Exists(Path.Combine(directory.FullName, "KillerNotes.csproj"))) return directory.FullName;
            throw new InvalidOperationException("Cannot locate the application sources");
        }

        [Fact]
        public void TheDatabaseNameTakesTheFileNameShift()
        {
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            var document = XDocument.Load(Path.Combine(Root(), "Shell", "MainWindow.xaml"));
            var label = document.Descendants().Single(e => (string?)e.Attribute(x + "Name") == "ActiveDatabaseText");

            Assert.Equal("{DynamicResource FileNameTransform}", (string?)label.Attribute("RenderTransform"));
        }

        /// <summary>KillerPDF's title block on a 32px bar, as measured on screen (KillerUI 6e1b463, #490):
        /// logo margin 4,3, file name margin 16,0 and a 1px drop. Nothing else may set those keys.</summary>
        [Fact]
        public void TheTitleBlockIsKillerPdfsWithNoOverrides()
        {
            var root = Root();
            var manager = File.ReadAllText(Path.Combine(root, "Services", "ThemeManager.cs"));
            Assert.Contains("SetIfAbsent(\"TitleBarHeight\", 32.0);", manager);
            Assert.Contains("? combined[\"TitleBarPadding\"] : new Thickness(4, 3, 0, 0));", manager);
            Assert.Contains("new TranslateTransform(0, flatTitle ? 0 : 1);", manager);
            Assert.Contains("SetIfAbsent(\"FileNameMargin\", new Thickness(16, 0, 12, 0));", manager);

            var others = Directory.GetFiles(Path.Combine(root, "Themes"), "*.xaml", SearchOption.AllDirectories)
                .Concat(Directory.GetFiles(Path.Combine(root, "Services"), "*.cs"))
                .Where(f => !f.EndsWith("ThemeManager.cs", StringComparison.Ordinal));
            foreach (var file in others)
            {
                var text = File.ReadAllText(file);
                foreach (var key in new[] { "FileNameTransform", "FileNameMargin" })
                    Assert.False(text.Contains("\"" + key + "\""), file + " sets " + key);
                if (!file.EndsWith("98SE.xaml", StringComparison.Ordinal))
                    Assert.False(text.Contains("\"TitleLogoMargin\""), file + " sets TitleLogoMargin");
            }
        }
    }
}
