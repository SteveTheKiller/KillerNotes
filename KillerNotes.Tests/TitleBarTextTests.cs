using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>Title bar text draws like KillerPDF's file name: the FileName face and size, Ideal
    /// formatting and ClearType. Under the window's Display formatting, or under an Effect, Killer Sans
    /// draws thinner or in grayscale and reads as another font. The dialog subtitle used to sit inside
    /// the beveled wordmark, and Bevel is an Effect, so it now has its own TextBlock.</summary>
    public sealed class TitleBarTextTests
    {
        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

        private static string Root()
        {
            for (var directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); directory != null; directory = directory.Parent)
                if (File.Exists(Path.Combine(directory.FullName, "KillerNotes.csproj"))) return directory.FullName;
            throw new InvalidOperationException("Cannot locate the application sources");
        }

        private static XElement Named(XDocument document, string name)
            => document.Descendants().Single(e => (string?)e.Attribute(X + "Name") == name);

        private static void AssertClearType(XElement text)
        {
            Assert.Equal("Ideal", (string?)text.Attribute("TextOptions.TextFormattingMode"));
            Assert.Equal("ClearType", (string?)text.Attribute("TextOptions.TextRenderingMode"));
            Assert.Equal("Enabled", (string?)text.Attribute("RenderOptions.ClearTypeHint"));
            foreach (var element in text.AncestorsAndSelf())
            {
                Assert.Null(element.Attribute("Effect"));
                Assert.DoesNotContain(element.Elements(), e => e.Name.LocalName.EndsWith(".Effect", StringComparison.Ordinal));
                Assert.DoesNotContain(element.Attributes(), a => a.Name.LocalName == "Bevel.Enabled");
            }
        }

        [Fact]
        public void TheDatabaseNameDrawsAsLargeAsATabsNameWithClearType()
        {
            var label = Named(XDocument.Load(Path.Combine(Root(), "Shell", "MainWindow.xaml")), "ActiveDatabaseText");

            Assert.Equal("{DynamicResource TitleNameFont}", (string?)label.Attribute("FontFamily"));
            Assert.Equal("{DynamicResource TitleNameFontSize}", (string?)label.Attribute("FontSize"));
            AssertClearType(label);
        }

        /// <summary>The notepad icon and the open notepad's name are one button, in one color that follows its
        /// hover and press, so neither sets its own.</summary>
        [Fact]
        public void TheDatabaseNameAndIconAreOneButton()
        {
            var window = XDocument.Load(Path.Combine(Root(), "Shell", "MainWindow.xaml"));
            var button = Named(window, "DatabasesBtn");
            var parts = button.Elements().Single().Elements().ToList();

            Assert.Equal("{StaticResource TitleNameButton}", (string?)button.Attribute("Style"));
            Assert.Equal(2, parts.Count);
            Assert.Equal("CutIcon", parts[0].Name.LocalName);
            Assert.Equal("Glyph", parts[0].Elements().Single().Name.LocalName);   // what 98SE shows
            Assert.Same(Named(window, "ActiveDatabaseText"), parts[1]);
            Assert.All(parts.Append(button), part => Assert.Null(part.Attribute("Foreground")));
        }

        [Fact]
        public void TheDialogSubtitleDrawsLikeTheFileNameOutsideTheBevel()
        {
            var document = XDocument.Load(Path.Combine(Root(), "Controls", "DialogTitleBar.xaml"));
            foreach (var shadow in new[] { "Sub0", "Sub1" })
            {
                var run = Named(document, shadow);
                Assert.Equal("{DynamicResource FileNameFont}", (string?)run.Attribute("FontFamily"));
                Assert.Equal("{DynamicResource FileNameFontSize}", (string?)run.Attribute("FontSize"));
            }

            var sub = Named(document, "Sub2");
            Assert.Equal("{DynamicResource FileNameFont}", (string?)sub.Attribute("FontFamily"));
            Assert.Equal("{DynamicResource FileNameFontSize}", (string?)sub.Attribute("FontSize"));
            Assert.Equal("{DynamicResource FilenameBrush}", (string?)sub.Attribute("Foreground"));

            var block = sub.Parent!;
            AssertClearType(block);
            Assert.All(block.Elements().Where(e => e != sub), run => Assert.Equal("Transparent", (string?)run.Attribute("Foreground")));
            Assert.Equal(new[] { "WordLead3", "WordAccent3", "Sub2" }, block.Elements().Select(e => (string?)e.Attribute(X + "Name")));

            var code = File.ReadAllText(Path.Combine(Root(), "Controls", "DialogTitleBar.xaml.cs"));
            Assert.Contains("WordLead0, WordLead1, WordLead2, WordLead3", code);
            Assert.Contains("WordAccent0, WordAccent1, WordAccent2, WordAccent3", code);
        }
    }
}
