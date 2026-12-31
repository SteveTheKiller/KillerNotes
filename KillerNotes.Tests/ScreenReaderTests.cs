using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Linq;
using KillerNotes.Controls;
using KillerNotes.Controls.Sketch;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    // What JAWS, NVDA and Narrator get from the window (#22): tabs they can find and switch, links they can
    // open, keys and swatches with spoken names, and a file dialog whose recent locations open from the keyboard.
    [Collection("Application resources")]
    public sealed class ScreenReaderTests
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        private static IEnumerable<DependencyObject> Tree(DependencyObject node)
        {
            yield return node;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                foreach (var child in Tree(VisualTreeHelper.GetChild(node, i))) yield return child;
        }

        private static void PumpUntil(Func<bool> done, int ms = 3000)
        {
            var until = DateTime.UtcNow.AddMilliseconds(ms);
            while (!done() && DateTime.UtcNow < until)
            {
                var frame = new DispatcherFrame();
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
                timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
                timer.Start();
                Dispatcher.PushFrame(frame);
            }
        }

        private static string Root()
        {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
                if (File.Exists(Path.Combine(directory.FullName, "KillerNotes.csproj"))) return directory.FullName;
            throw new InvalidOperationException("Cannot locate application sources.");
        }

        [Fact]
        public void TabsAreTabItemsNamedForTheirNoteAndAScreenReaderCanSwitchThem() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            MarkdownAuthoringTests.Ready(window);
            long a = NoteStore.Create("Shopping list"), b = NoteStore.Create("Amp repair");
            typeof(MainWindow).GetMethod("RefreshList", Any)!.Invoke(window, new object[] { false });
            host.OpenNote(b);
            host.OpenNote(a);
            var strip = (NoteTabStrip)window.FindName("NoteTabBar");
            PumpUntil(() => Tree(strip).OfType<NoteTabFace>().Count() == 2);

            var peers = Tree(strip).OfType<NoteTabFace>().Select(f => UIElementAutomationPeer.CreatePeerForElement(f)!).ToList();
            Assert.Equal(2, peers.Count);
            Assert.All(peers, p => Assert.Equal(AutomationControlType.TabItem, p.GetAutomationControlType()));
            Assert.Equal(new[] { "Amp repair", "Shopping list" }, peers.Select(p => p.GetName()).OrderBy(n => n).ToArray());
            Assert.All(peers, p => Assert.True(p.IsKeyboardFocusable(), "A tab is not a keyboard stop."));

            ISelectionItemProvider Item(string name) => (ISelectionItemProvider)peers.Single(p => p.GetName() == name).GetPattern(PatternInterface.SelectionItem)!;
            Assert.True(Item("Shopping list").IsSelected);
            Assert.False(Item("Amp repair").IsSelected);

            Item("Amp repair").Select();
            PumpUntil(() => Item("Amp repair").IsSelected);
            Assert.True(Item("Amp repair").IsSelected, "Select from a screen reader did not switch the tab.");
            Assert.False(Item("Shopping list").IsSelected);
        });

        // The copyright opens a browser and PORTABLE the install dialog, so only the version is invoked here.
        [Fact]
        public void FooterLinksAreHyperlinksAndTheVersionOpensAboutFromAScreenReader() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            MarkdownAuthoringTests.Ready(window);
            var footer = (KillerFamily.Controls.FooterCorner)window.FindName("FooterCell");
            var version = footer.VersionText;
            foreach (UIElement link in new[] { version, footer.PortableText, footer.Copyright })
            {
                var peer = UIElementAutomationPeer.CreatePeerForElement(link)!;
                Assert.Equal(AutomationControlType.Hyperlink, peer.GetAutomationControlType());
                Assert.NotNull(peer.GetPattern(PatternInterface.Invoke));
            }
            var versionPeer = UIElementAutomationPeer.CreatePeerForElement(version)!;
            ((IInvokeProvider)versionPeer.GetPattern(PatternInterface.Invoke)!).Invoke();
            Assert.Equal(Visibility.Visible, ((FrameworkElement)window.FindName("AboutOverlay")).Visibility);

            // The About card's version opens the release notes in a browser, so its peer is checked but not invoked.
            var aboutVersion = UIElementAutomationPeer.CreatePeerForElement((UIElement)window.FindName("AboutVersionBlock"))!;
            Assert.Equal(AutomationControlType.Hyperlink, aboutVersion.GetAutomationControlType());
            Assert.True(aboutVersion.IsKeyboardFocusable());
        });

        // Every Killculator key that is not a digit has a spoken name, and every locale carries it.
        [Fact]
        public void EveryKillculatorSymbolKeyHasASpokenNameInEveryLocale()
        {
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            var keys = XDocument.Load(Path.Combine(Root(), "Shell", "MainWindow.xaml")).Descendants()
                .Where(e => e.Name.LocalName == "Button" && (string?)e.Attribute("Click") == "Kalc_Key")
                .Where(e => !Regex.IsMatch((string?)e.Attribute("Content") ?? "", "^[0-9]$") && e.Attribute("Content") != null)
                .ToList();
            Assert.Equal(10, keys.Count);
            var locales = Directory.GetFiles(Path.Combine(Root(), "Strings"), "*.xaml").Select(File.ReadAllText).ToList();
            Assert.Equal(30, locales.Count);
            foreach (var key in keys)
            {
                string? name = (string?)key.Attribute("AutomationProperties.Name");
                Assert.False(string.IsNullOrEmpty(name), $"Key {(string?)key.Attribute("Tag")} has no spoken name.");
                string resource = Regex.Match(name!, @"DynamicResource (\w+)").Groups[1].Value;
                Assert.All(locales, text => Assert.Contains($"x:Key=\"{resource}\"", text));
            }
        }

        [Fact]
        public void ThemeMenuRowsAndAccentDotsHaveTheirOwnSpokenNames() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            MarkdownAuthoringTests.Ready(window);
            var menu = (ContextMenu)window.FindName("ThemeMenu");
            typeof(MainWindow).GetMethod("OpenThemeMenu", Any)!.Invoke(window, null);
            try
            {
                PumpUntil(() => menu.ItemContainerGenerator.ContainerFromIndex(menu.Items.Count - 1) != null);
                var picker = (MenuItem)menu.ItemContainerGenerator.ContainerFromIndex(0);
                var fonts = (MenuItem)menu.ItemContainerGenerator.ContainerFromIndex(menu.Items.Count - 1);
                Assert.Equal(window.FindResource("Str_TT_Theme"), UIElementAutomationPeer.CreatePeerForElement(picker)!.GetName());
                Assert.Equal(window.FindResource("Str_Fonts_Open"), UIElementAutomationPeer.CreatePeerForElement(fonts)!.GetName());

                var dots = Tree(picker).OfType<PressableBorder>().ToList();
                Assert.NotEmpty(dots);
                foreach (var dot in dots)
                {
                    var peer = UIElementAutomationPeer.CreatePeerForElement(dot)!;
                    Assert.Equal(AutomationControlType.Button, peer.GetAutomationControlType());
                    Assert.False(string.IsNullOrWhiteSpace(peer.GetName()), "An accent dot has no spoken name.");
                    Assert.True(dot.Focusable);
                    Assert.NotNull(peer.GetPattern(PatternInterface.Invoke));
                }
            }
            finally { menu.IsOpen = false; }
        });

        [Fact]
        public void APressableSwatchInvokesItsActionAndRefusesWhenDisabled() => Sta.Run(() =>
        {
            int pressed = 0;
            var swatch = new PressableBorder { Invoked = () => pressed++ };
            AutomationProperties.SetName(swatch, "Red");
            var peer = UIElementAutomationPeer.CreatePeerForElement(swatch)!;
            Assert.Equal("Red", peer.GetName());
            var invoke = (IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)!;
            invoke.Invoke();
            Assert.Equal(1, pressed);
            swatch.IsEnabled = false;
            Assert.Throws<ElementNotEnabledException>(() => invoke.Invoke());
            Assert.Equal(1, pressed);
        });

        [Theory]
        [InlineData(0xDD, 0x50, 0x4B, "Red")]
        [InlineData(0xFF, 0x8C, 0x00, "Orange")]
        [InlineData(0xF5, 0xD0, 0x0A, "Yellow")]
        [InlineData(0x2E, 0xA0, 0x43, "Green")]
        [InlineData(0x1A, 0xA8, 0xA8, "Teal")]
        [InlineData(0x2F, 0x6F, 0xE0, "Blue")]
        [InlineData(0x7B, 0x3F, 0xD0, "Purple")]
        [InlineData(0xD0, 0x30, 0xC0, "Magenta")]
        [InlineData(0xFF, 0xB0, 0xC8, "Pink")]
        [InlineData(0xFF, 0xFF, 0xFF, "White")]
        [InlineData(0x80, 0x80, 0x80, "Gray")]
        [InlineData(0x00, 0x00, 0x00, "Black")]
        public void ASwatchIsSpokenByItsColorFamily(byte r, byte g, byte b, string family)
            => Assert.Equal(family, SpokenColor.FamilyKey(Color.FromRgb(r, g, b)));

        // SketchPad's swatches and the color picker's saved swatches are spoken by color, not by one shared tooltip
        // or a hex code read a symbol at a time; the picker's Replace and Reset chips are buttons under their labels.
        [Fact]
        public void ColorSwatchesAndPickerChipsAreNamedButtonsAScreenReaderCanPress() => CardColorBehaviorTests.WithShell((_, _) =>
        {
            var pad = new SketchPadWindow(null, (_, _, _) => { });
            try
            {
                var swatches = Tree((DependencyObject)pad.Content).OfType<PressableBorder>()
                    .Where(p => p.Child is CutFace { Background: SolidColorBrush }).ToList();
                Assert.NotEmpty(swatches);
                foreach (var swatch in swatches)
                {
                    var color = ((SolidColorBrush)((CutFace)swatch.Child).Background).Color;
                    Assert.Equal(SpokenColor.Name(color), UIElementAutomationPeer.CreatePeerForElement(swatch)!.GetName());
                    Assert.DoesNotContain("#", SpokenColor.Name(color));
                }

                var canvas = (Canvas)typeof(SketchPadWindow).GetField("_canvas", Any)!.GetValue(pad)!;
                var canvasPeer = UIElementAutomationPeer.CreatePeerForElement(canvas)!;
                Assert.Equal(AutomationControlType.Pane, canvasPeer.GetAutomationControlType());
                Assert.Equal(pad.FindResource("Str_Sketch_Title"), canvasPeer.GetName());
            }
            finally { pad.Close(); }

            var picker = new ColorPickerDialog(null, Colors.Red);
            try
            {
                var row = (Panel)typeof(ColorPickerDialog).GetField("_savedRow", Any)!.GetValue(picker)!;
                var saved = row.Children.OfType<PressableBorder>().ToList();
                Assert.NotEmpty(saved);
                var names = saved.Select(s => UIElementAutomationPeer.CreatePeerForElement(s)!.GetName()).ToList();
                Assert.Equal(names.Count, names.Distinct().Count());
                static Color Shown(PressableBorder swatch) => ((SolidColorBrush)((Border)swatch.Child).Background).Color;
                Assert.All(saved, s => Assert.Equal(SpokenColor.Name(Shown(s)),AutomationProperties.GetName(s)));
                Assert.All(saved, s => Assert.False(string.IsNullOrEmpty(AutomationProperties.GetHelpText(s))));

                var last = saved[saved.Count - 1];
                var target = Shown(last);
                ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(last)!.GetPattern(PatternInterface.Invoke)!).Invoke();
                var shown = ((SolidColorBrush)((Border)typeof(ColorPickerDialog).GetField("_newSwatch", Any)!.GetValue(picker)!).Background).Color;
                Assert.True(Math.Abs(shown.R - target.R) <= 1 && Math.Abs(shown.G - target.G) <= 1 && Math.Abs(shown.B - target.B) <= 1,
                    "Pressing a saved swatch from a screen reader did not pick its color.");

                var replace = (System.Windows.Controls.Primitives.ToggleButton)typeof(ColorPickerDialog).GetField("_replaceBtn", Any)!.GetValue(picker)!;
                var replacePeer = UIElementAutomationPeer.CreatePeerForElement(replace)!;
                Assert.Equal(AutomationControlType.Button, replacePeer.GetAutomationControlType());
                Assert.Equal(picker.FindResource("Str_Btn_Replace"), replacePeer.GetName());
                replace.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.Equal(ToggleState.On, ((IToggleProvider)replacePeer.GetPattern(PatternInterface.Toggle)!).ToggleState);
                Assert.True((bool)typeof(ColorPickerDialog).GetField("_replaceArmed", Any)!.GetValue(picker)!, "Replace did not arm from a screen reader.");
            }
            finally { picker.Close(); }
        });

        [Fact]
        public void LinksDrawTheFamilyFocusRingRatherThanTheDottedDefault() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            MarkdownAuthoringTests.Ready(window);
            var version = ((KillerFamily.Controls.FooterCorner)window.FindName("FooterCell")).VersionText;
            PumpUntil(() => version.IsLoaded);
            Assert.NotNull(version.FocusVisualStyle);
            Assert.NotSame(FrameworkElement.FocusVisualStyleProperty.GetMetadata(typeof(TextBlock)).DefaultValue, version.FocusVisualStyle);
        });

        [Fact]
        public void NewNoteInGroupRowsAreSpokenByTheirGroupPath() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            MarkdownAuthoringTests.Ready(window);
            NoteStore.AddGroup("Gigs");
            NoteStore.AddGroup("Gigs" + NoteStore.GroupSep + "Spring", "Gigs");
            typeof(MainWindow).GetMethod("BuildNewInGroupMenu", Any)!.Invoke(window, null);
            var menu = (MenuItem)typeof(MainWindow).GetField("NewInGroupMenu", Any)!.GetValue(window)!;
            Assert.Contains(menu.Items.OfType<MenuItem>(), item => UIElementAutomationPeer.CreatePeerForElement(item)!.GetName() == "Gigs / Spring");
        });

        // F4 drops the recent locations with the first one focused, the arrows walk them without
        // navigating, and Enter goes to the focused one.
        [Fact]
        public void TheFileDialogsRecentLocationsOpenAndWalkFromTheKeyboard() => CardColorBehaviorTests.WithShell((_, _) =>
        {
            string folder = Path.Combine(Path.GetTempPath(), "picker-recents-" + Guid.NewGuid().ToString("N"));
            string first = Directory.CreateDirectory(Path.Combine(folder, "First")).FullName;
            string second = Directory.CreateDirectory(Path.Combine(folder, "Second")).FullName;
            ThemeManager.SetSetting("FileDlgRecents", first + "|" + second);
            var dialog = new FileDialog { ShowInTaskbar = false };
            try
            {
                dialog.Show();
                var path = (TextBox)dialog.FindName("PathBox");
                var popup = (System.Windows.Controls.Primitives.Popup)dialog.FindName("RecentsPopup");
                var list = (ListBox)dialog.FindName("RecentsList");
                path.Focus();
                void Key(UIElement target, RoutedEvent routed, Key key) => target.RaiseEvent(
                    new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target), 0, key) { RoutedEvent = routed });

                Key(path, Keyboard.KeyDownEvent, System.Windows.Input.Key.F4);
                PumpUntil(() => popup.IsOpen && Keyboard.FocusedElement is ListBoxItem);
                Assert.True(popup.IsOpen, "F4 did not open the recent locations.");
                var focused = Assert.IsType<ListBoxItem>(Keyboard.FocusedElement);
                Assert.Equal(0, list.ItemContainerGenerator.IndexFromContainer(focused));

                Key(focused, Keyboard.PreviewKeyDownEvent, System.Windows.Input.Key.Down);
                focused = Assert.IsType<ListBoxItem>(Keyboard.FocusedElement);
                Assert.Equal(1, list.ItemContainerGenerator.IndexFromContainer(focused));
                Assert.True(popup.IsOpen, "An arrow key navigated instead of moving focus.");

                Key(focused, Keyboard.PreviewKeyDownEvent, System.Windows.Input.Key.Enter);
                Assert.False(popup.IsOpen);
                Assert.Equal(second, list.SelectedItem);
            }
            finally
            {
                dialog.Close();
                Directory.Delete(folder, true);
            }
        });
    }
}
