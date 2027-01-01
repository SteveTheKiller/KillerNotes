using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>The title bar database name takes its font and size from the family's TitleName keys, which are
    /// those of the tab names, and never pins its own.</summary>
    public sealed class TitleBarDatabaseNameTests
    {
        private static string Root()
        {
            for (var directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); directory != null; directory = directory.Parent)
                if (File.Exists(Path.Combine(directory.FullName, "KillerNotes.csproj"))) return directory.FullName;
            throw new InvalidOperationException("Cannot locate the application sources");
        }

        [Fact]
        public void TheDatabaseNameIsAsLargeAsTheTabNames()
        {
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            var document = XDocument.Load(Path.Combine(Root(), "Shell", "MainWindow.xaml"));
            var label = document.Descendants().Single(e => (string?)e.Attribute(x + "Name") == "ActiveDatabaseText");

            Assert.Equal("{DynamicResource TitleNameFont}", (string?)label.Attribute("FontFamily"));
            Assert.Equal("{DynamicResource TitleNameFontSize}", (string?)label.Attribute("FontSize"));
            // The kit's keys put it on the button's middle by themselves.
            Assert.Null(label.Attribute("RenderTransform"));
        }

        /// <summary>KillerPDF 1.9.7's title block on its 29px bar: logo margin 4,0 with a 3px logo shift,
        /// file name margin 16,3 and a 1px drop. Nothing else may set those keys. The drag band and the
        /// editor pane's gutter follow the same bar, or 3px of the toolbar drag the window.</summary>
        [Fact]
        public void TheTitleBlockIsKillerPdfsWithNoOverrides()
        {
            var root = Root();
            var manager = File.ReadAllText(Path.Combine(root, "Services", "ThemeManager.cs"));
            Assert.Contains("SetIfAbsent(\"TitleBarHeight\", 29.0);", manager);
            Assert.Contains("? combined[\"TitleBarPadding\"] : new Thickness(4, 0, 0, 0));", manager);
            Assert.Contains("new TranslateTransform(0, captionLogo ? 0 : 3);", manager);
            Assert.Contains("new TranslateTransform(0, flatTitle ? 0 : 1);", manager);
            Assert.Contains("SetIfAbsent(\"FileNameMargin\", new Thickness(16, flatTitle ? 0 : 3, 12, 0));", manager);

            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            var window = XDocument.Load(Path.Combine(root, "Shell", "MainWindow.xaml"));
            var logo = window.Descendants().Single(e => (string?)e.Attribute(x + "Name") == "LogoBar");
            Assert.Equal("{DynamicResource TitleLogoTransform}", (string?)logo.Elements().Single().Attribute("RenderTransform"));   // the row 98SE shows
            var defaults = XDocument.Load(Path.Combine(root, "Themes", "App", "Defaults.xaml"));
            Assert.Equal("0,0,4,0", defaults.Root!.Elements().Single(e => (string?)e.Attribute(x + "Key") == "ContentPaneMargin").Value);
            Assert.Contains("chrome.CaptionHeight = Math.Max(0, foot - chrome.ResizeBorderThickness.Top);", File.ReadAllText(Path.Combine(root, "Shell", "Chrome.Extras.cs")));
            foreach (var theme in Directory.GetFiles(Path.Combine(root, "Themes"), "*.xaml"))
            {
                var bar = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(theme), "x:Key=\"TitleBarHeight\"[^>]*>([0-9.]+)<");
                if (bar.Success && !theme.EndsWith("98SE.xaml", StringComparison.Ordinal))
                    Assert.True(bar.Groups[1].Value == "29", theme + " sets TitleBarHeight " + bar.Groups[1].Value);
            }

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
