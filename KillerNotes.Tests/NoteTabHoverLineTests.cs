using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace KillerNotes.Tests;

// A note tab that isn't open has the kit's hover line (KillerUI TabHoverLineBrush) under the pointer, in the
// accent line's place and fade and never on the open tab. Only a Windows contrast theme shows it.
public sealed class NoteTabHoverLineTests
{
    [Fact]
    public void ATabThatIsNotOpenShowsTheKitHoverLineInTheAccentLinesPlace()
    {
        string root = Root();
        var document = XDocument.Load(Path.Combine(root, "Shell", "NoteTabStrip.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement Named(string name) => document.Descendants().Single(element => (string?)element.Attribute(x + "Name") == name);

        XElement accent = Named("tabAccentLine"), hover = Named("tabHoverLine");
        Assert.Equal("{DynamicResource TabHoverLineBrush}", (string?)hover.Attribute("Background"));
        Assert.Equal("Collapsed", (string?)hover.Attribute("Visibility"));
        foreach (string attribute in new[] { "Height", "VerticalAlignment", "Margin" })
            Assert.Equal((string?)accent.Attribute(attribute), (string?)hover.Attribute(attribute));

        XElement trigger = document.Descendants().Single(element => element.Name.LocalName == "MultiDataTrigger"
            && element.Descendants().Any(setter => (string?)setter.Attribute("TargetName") == "tabHoverLine"));
        var conditions = trigger.Descendants().Where(element => element.Name.LocalName == "Condition")
            .Select(condition => $"{(string?)condition.Attribute("Binding")}={(string?)condition.Attribute("Value")}").ToArray();
        Assert.Equal(new[] { "{Binding IsMouseOver, ElementName=tabBd}=True", "{Binding IsActive}=False" }, conditions);

        // The name gets brighter instead, so only a Windows contrast theme gives the line a color.
        string theme = File.ReadAllText(Path.Combine(root, "Services", "ThemeManager.cs"));
        Assert.Contains("combined[\"TabHoverLineBrush\"] = Brushes.Transparent;", theme, StringComparison.Ordinal);
        Assert.Contains("\"TabHoverLineBrush\"", File.ReadAllText(Path.Combine(root, "Controls", "HighContrastResources.cs")), StringComparison.Ordinal);
    }

    private static string Root()
    {
        for (var directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); directory != null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "KillerNotes.csproj"))) return directory.FullName;
        throw new InvalidOperationException("Cannot locate the application sources");
    }
}
