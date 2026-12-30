using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Xml.Linq;
using Xunit;

namespace KillerNotes.Tests
{
    // The format bar matches KillerPDF's tool options bar (KillerPDF d193b5e, 3a00e2b, 40868bd, dc961a9):
    // 27 tall with 24px buttons one pixel from its top and from its bottom edge, and buttons with no box at
    // rest, the row hover fill, the selection fill and text while pressed, a 0.4 fade when disabled, and on
    // 98SE a beveled edge that rises on hover and sinks on press.
    [Collection("Application resources")]
    public sealed class FormatBarFaceTests
    {
        private const string Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        private static string Root()
        {
            for (var d = new DirectoryInfo(System.AppContext.BaseDirectory); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "KillerNotes.csproj"))) return d.FullName;
            throw new DirectoryNotFoundException("KillerNotes sources");
        }

        private static string Key(string file, string key) =>
            XDocument.Load(Path.Combine(Root(), "Themes", "App", file)).Descendants()
                .Single(e => (string?)e.Attribute(XName.Get("Key", Xaml)) == key).Value.Trim();

        private static XElement FmtButtonStyle() =>
            XDocument.Load(Path.Combine(Root(), "Shell", "MainWindow.xaml")).Descendants()
                .Single(e => e.Name.LocalName == "Style" && (string?)e.Attribute(XName.Get("Key", Xaml)) == "FmtButton");

        private static string? Setter(XElement style, string property) =>
            (string?)style.Elements().Where(e => e.Name.LocalName == "Setter")
                .SingleOrDefault(e => (string?)e.Attribute("Property") == property)?.Attribute("Value");

        private static XElement[] Triggers(XElement style) =>
            style.Descendants().Where(e => e.Name.LocalName == "ControlTemplate.Triggers").Single()
                .Elements().Where(e => e.Name.LocalName == "Trigger").ToArray();

        private static int IndexOf(XElement[] triggers, string property, string value) =>
            System.Array.FindIndex(triggers, t => (string?)t.Attribute("Property") == property && (string?)t.Attribute("Value") == value);

        private static string? Set(XElement trigger, string? target, string property) =>
            (string?)trigger.Elements().Where(e => e.Name.LocalName == "Setter")
                .SingleOrDefault(e => (string?)e.Attribute("TargetName") == target && (string?)e.Attribute("Property") == property)
                ?.Attribute("Value");

        private static double[] Sides(string thickness)
        {
            var parts = thickness.Split(',').Select(p => double.Parse(p, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            return parts.Length == 1 ? new[] { parts[0], parts[0], parts[0], parts[0] } : parts;
        }

        [Fact]
        public void TheButtonsAre24TallSoTheBarIs27FloatingOrDocked()
        {
            Assert.Equal("24", Setter(FmtButtonStyle(), "Height"));
            double[] padding = Sides(Key("Defaults.xaml", "BarPadding"));
            Assert.Equal(new double[] { 2, 1, 2, 1 }, padding);
            foreach (string edgeKey in new[] { "BarEdgeThickness", "DockedBarEdgeThickness" })
            {
                double[] edge = Sides(Key("Defaults.xaml", edgeKey));
                Assert.Equal(27, edge[1] + padding[1] + 24 + padding[3] + edge[3]);
            }
        }

        [Fact]
        public void TheBarsGrainAndBevelLayersCancelItsPaddingExactly()
        {
            double[] padding = Sides(Key("Defaults.xaml", "BarPadding"));
            Assert.Equal(padding.Select(p => -p), Sides(Key("Defaults.xaml", "BarLayerMargin")));
            // 98SE keeps the 2px reach its raised frame has always had inside its 3px padding.
            Assert.Equal("3", Key("98SE.xaml", "BarPadding"));
            Assert.Equal("-2", Key("98SE.xaml", "BarLayerMargin"));
        }

        [Fact]
        public void TheButtonFaceHoversPressesAndFadesLikeKillerPdfs()
        {
            var triggers = Triggers(FmtButtonStyle());
            int restingOn = IndexOf(triggers, "IsEnabled", "True"), hover = IndexOf(triggers, "IsMouseOver", "True"),
                pressed = IndexOf(triggers, "IsPressed", "True"), disabled = IndexOf(triggers, "IsEnabled", "False");
            Assert.True(restingOn >= 0 && hover > restingOn && pressed > hover, "The pressed face must come after the hover face.");

            // At rest: the bar's own text color whether enabled or not, so a press can override it.
            Assert.Equal("{DynamicResource TextBrush}", Set(triggers[restingOn], null, "Foreground"));
            Assert.Equal("{DynamicResource TextBrush}", Set(triggers[disabled], null, "Foreground"));

            var hovered = triggers[hover];
            Assert.Equal("{DynamicResource ToolHoverFaceBrush}", Set(hovered, "face", "Background"));
            Assert.Equal("True", Set(hovered, "face", "Lifted"));
            Assert.Equal("{DynamicResource ToolHoverBevelLightThickness}", Set(hovered, "bevelLight", "BorderThickness"));
            Assert.Equal("{DynamicResource ToolHoverBevelDarkThickness}", Set(hovered, "bevelDark", "BorderThickness"));

            var held = triggers[pressed];
            Assert.Equal("{DynamicResource SelectionBg}", Set(held, "face", "Background"));
            // Outside 98SE the held paper is a shade of the bar, and its icon has a text color that can be read on it.
            Assert.Equal("{DynamicResource ToolPressedFaceBrush}", Set(held, "face", "CutFill"));
            Assert.Equal("{DynamicResource FormatHeldTextBrush}", Set(held, null, "Foreground"));
            Assert.Equal("{DynamicResource BevelDarkBrush}", Set(held, "bevelLight", "BorderBrush"));
            Assert.Equal("{DynamicResource BevelLightBrush}", Set(held, "bevelDark", "BorderBrush"));
            Assert.Equal("{DynamicResource ToolHoverBevelLightThickness}", Set(held, "bevelLight", "BorderThickness"));

            Assert.Contains(triggers, t => (string?)t.Attribute("Property") == "IsEnabled" && (string?)t.Attribute("Value") == "False"
                && Set(t, null, "Opacity") == "0.4");
        }

        private static void Open(KillerNotes.Shell.MainWindow window)
        {
            // Wide enough that every button sits on one row.
            window.Width = 1600;
            window.Height = 900;
            MarkdownAuthoringTests.Ready(window);
            ((Button)window.FindName("NewNoteBtn")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
        }

        private static void AssertSlim(KillerNotes.Shell.MainWindow window)
        {
            window.UpdateLayout();
            var bar = (Border)window.FindName("FormatBar");
            var bold = (Button)window.FindName("FmtBoldBtn");
            Assert.Equal(27, bar.ActualHeight);
            Assert.Equal(24, bold.ActualHeight);
            Point at = bold.TranslatePoint(new Point(0, 0), bar);
            Assert.Equal(bar.BorderThickness.Top + 1, at.Y);
            Assert.Equal(1, bar.ActualHeight - bar.BorderThickness.Bottom - (at.Y + bold.ActualHeight));
        }

        [Fact]
        public void TheRealBarIs27TallFloatingDockedAndAfterARestore() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            Open(window);
            Assert.False(KillerNotes.Shell.MainWindow.FormatBarDocked);
            AssertSlim(window);

            window.ToggleFormatBar(animate: false);
            window.ToggleFormatBar(animate: false);
            Assert.False(window.FormatBarMinimized);
            AssertSlim(window);

            window.ToggleFormatBarPlacement();
            Assert.True(KillerNotes.Shell.MainWindow.FormatBarDocked);
            AssertSlim(window);
            window.ToggleFormatBarPlacement();
        });

        [Fact]
        public void ARealButtonTakesTheSelectionFaceWhilePressedAndFadesWhenDisabled() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            Open(window);
            var buttons = (WrapPanel)window.FindName("FmtButtons");
            var probe = new Button { Style = (Style)window.FindResource("FmtButton"), Content = "" };
            buttons.Children.Add(probe);
            try
            {
                window.UpdateLayout();
                Assert.True(probe.ApplyTemplate() || probe.Template != null);
                var face = (Border)probe.Template.FindName("face", probe);
                Assert.Equal(Brushes.Transparent.Color, ((SolidColorBrush)face.Background).Color);
                Assert.Equal(((SolidColorBrush)window.FindResource("TextBrush")).Color, ((SolidColorBrush)probe.Foreground).Color);

                typeof(ButtonBase).GetMethod("SetIsPressed", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(probe, new object[] { true });
                window.UpdateLayout();
                Assert.Same(window.FindResource("SelectionBg"), face.Background);
                Assert.Equal(((SolidColorBrush)window.FindResource("FormatHeldTextBrush")).Color, ((SolidColorBrush)probe.Foreground).Color);

                typeof(ButtonBase).GetMethod("SetIsPressed", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(probe, new object[] { false });
                probe.IsEnabled = false;
                window.UpdateLayout();
                Assert.Equal(0.4, probe.Opacity);
                Assert.Equal(((SolidColorBrush)window.FindResource("TextBrush")).Color, ((SolidColorBrush)probe.Foreground).Color);
            }
            finally { buttons.Children.Remove(probe); }
        });
    }
}
