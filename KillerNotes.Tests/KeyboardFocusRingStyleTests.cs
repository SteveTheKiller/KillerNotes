using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace KillerNotes.Tests
{
    [Collection("Application resources")]
    public sealed class KeyboardFocusRingStyleTests
    {
        // A style that sets FocusVisualStyle to null switches the family keyboard ring off for every
        // control that uses it (the rail, the folder tree, check rows, toolbar buttons and the danger
        // close button) once the style is applied again, as it is on a theme change. WPF only draws
        // FocusVisualStyle for keyboard focus, so leaving it to the family ring keeps clicks ring-free.
        [Fact]
        public void NoSharedStyleSwitchesTheKeyboardFocusRingOff()
        {
            var xaml = XDocument.Load(Path.Combine(Root(), "Controls", "Controls.xaml"));
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            var off = xaml.Descendants()
                .Where(e => e.Name.LocalName == "Setter" && (string?)e.Attribute("Property") == "FocusVisualStyle"
                    && (string?)e.Attribute("Value") == "{x:Null}")
                .Select(e => (string?)e.Parent?.Attribute(x + "Key") ?? "(implicit)")
                .ToList();
            Assert.Empty(off);
        }

        // The main window's own styles follow the same rule, unless the style draws its own
        // keyboard cue (a KeyboardFocus border or an IsKeyboardFocused trigger in its template).
        [Fact]
        public void MainWindowStylesKeepAKeyboardFocusCue()
        {
            var xaml = XDocument.Load(Path.Combine(Root(), "Shell", "MainWindow.xaml"));
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            var off = xaml.Descendants()
                .Where(e => e.Name.LocalName == "Setter" && (string?)e.Attribute("Property") == "FocusVisualStyle"
                    && (string?)e.Attribute("Value") == "{x:Null}")
                .Select(e => e.Parent!)
                .Where(style => !style.Descendants().Any(d =>
                    (string?)d.Attribute(x + "Name") == "KeyboardFocus" ||
                    ((string?)d.Attribute("Property") == "IsKeyboardFocused" && d.Name.LocalName == "Trigger")))
                .Select(style => (string?)style.Attribute(x + "Key") ?? "(implicit)")
                .ToList();
            Assert.Empty(off);
        }

        // The keys of the F1 card's keyboard are borders, which the family ring doesn't reach by itself. WPF's own
        // dotted line hardly shows on them.
        [Fact]
        public void TheKeyboardMapsKeysHaveTheFamilyRing() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            var type = window.GetType();
            const System.Reflection.BindingFlags own = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            type.GetMethod("BuildKeyboardView", own)!.Invoke(window, null);
            var keys = ((System.Collections.IDictionary)type.GetField("_kbKeys", own)!.GetValue(window)!).Values.Cast<object>()
                .Select(key => (System.Windows.FrameworkElement)key.GetType().GetField("Item1")!.GetValue(key)!).ToList();
            Assert.NotEmpty(keys);
            Assert.All(keys, key => Assert.Same(KillerFamily.Accessibility.AccessibleControls.FocusStyleFor(key), key.FocusVisualStyle));
        });

        private static string Root()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "KillerNotes.csproj"))) return dir.FullName;
            throw new InvalidOperationException("KillerNotes.csproj was not found above the test output.");
        }
    }
}
