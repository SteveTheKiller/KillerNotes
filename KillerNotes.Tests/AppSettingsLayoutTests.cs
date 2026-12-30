using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace KillerNotes.Tests
{
    // 1.8.0: the app-wide settings left the About card for an App Settings window, opened from the
    // gear under Theme on the rail and with Ctrl and the comma key. These read the sources only;
    // nothing here opens a window.
    public sealed class AppSettingsLayoutTests
    {
        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

        private static readonly string[] Moved =
        {
            "AboutStartWithWindows", "AboutStartupUpdateCheck", "AboutCloseToTray", "AboutKeepTrayIcon",
            "AboutQuickHotkeyCombo", "AboutQuickHotkeyNote", "AboutShowHotkeyCombo", "AboutShowHotkeyNote",
            "AboutShowShortcutsInMenus", "AboutShowTips", "AboutWhatsNewCheck", "AboutDetectMarkdown",
            "AboutLockWithWindows", "AboutIdleLockCombo", "AboutOptionsGrid",
        };

        private static string Root()
        {
            for (var directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); directory != null; directory = directory.Parent)
                if (File.Exists(Path.Combine(directory.FullName, "KillerNotes.csproj"))) return directory.FullName;
            throw new InvalidOperationException("Cannot locate the application sources");
        }

        private static string Source(params string[] parts) => File.ReadAllText(Path.Combine(Root(), Path.Combine(parts)));

        private static XDocument Load(params string[] parts) => XDocument.Load(Path.Combine(Root(), Path.Combine(parts)));

        private static XElement Named(XDocument xaml, string name) =>
            xaml.Descendants().Single(e => (string?)e.Attribute(X + "Name") == name);

        [Fact]
        public void TheAboutCardKeepsNoneOfTheSettings()
        {
            XDocument window = Load("Shell", "MainWindow.xaml");
            var names = window.Descendants().Select(e => (string?)e.Attribute(X + "Name")).OfType<string>().ToHashSet();
            foreach (string name in Moved)
                Assert.DoesNotContain(name, names);
            // What the app is stays: version, publisher, thumbprint, SHA-256 and the update button.
            foreach (string name in new[] { "AboutVersionBlock", "AboutReleaseDateBlock", "AboutThumbprintBlock", "AboutSha256Block", "AboutUpdateButton" })
                Assert.Contains(name, names);
        }

        [Fact]
        public void TheGearIsTheBottomRailButtonUnderTheme()
        {
            XDocument window = Load("Shell", "MainWindow.xaml");
            XElement theme = Named(window, "ThemeButton");
            XElement gear = Named(window, "SettingsButton");
            Assert.Same(theme.ElementsAfterSelf().First(), gear);
            Assert.Empty(gear.ElementsAfterSelf());
            Assert.Equal("RailStack", (string?)gear.Parent!.Attribute(X + "Name"));
            Assert.Equal((string?)theme.Attribute("Style"), (string?)gear.Attribute("Style"));
            Assert.Equal("", (string?)gear.Attribute("Content"));
            Assert.Equal("SettingsButton_Click", (string?)gear.Attribute("Click"));
            // Theme takes the rail gap the other buttons carry, so the gear sits as far below it.
            Assert.Equal("0,0,0,10", (string?)theme.Attribute("Margin"));
            Assert.Null(gear.Attribute("Margin"));
        }

        [Fact]
        public void TheGearIsTheOutermostEdgeButtonAndNeverMoves()
        {
            string dock = Source("Shell", "SidebarDock.cs");
            Assert.Contains("new FrameworkElement[] { SettingsButton, ThemeButton, LangButton, ShortcutsRailBtn }", dock);
            string movable = dock.Substring(dock.IndexOf("ShortcutsRailBtn }", StringComparison.Ordinal));
            movable = movable.Substring(0, movable.IndexOf("App.GetSetting(\"RailOrder\")", StringComparison.Ordinal));
            Assert.DoesNotContain("SettingsButton", movable);
        }

        [Fact]
        public void CtrlCommaOpensAppSettingsAndIsListed()
        {
            string keys = Source("Shell", "Shortcuts.cs");
            Assert.Matches(new Regex(@"case Key\.OemComma when ctrl && !shift:\s*if \(!e\.IsRepeat\) ShowAppSettings\(\);"), keys);
            // The locked notepad swallows every key before the switch, so Ctrl+, does nothing then.
            Assert.True(keys.IndexOf("if (HandleLockedKey(e)) return;", StringComparison.Ordinal)
                        < keys.IndexOf("case Key.OemComma when ctrl && !shift:", StringComparison.Ordinal));
            // The font size pair stays on Ctrl+Shift+, and Ctrl+Shift+.
            Assert.Contains("case Key.OemComma:  EditingCommands.DecreaseFontSize", keys);

            string table = Source("Shell", "ShortcutsTable.cs");
            int about = table.IndexOf("new(\"F12\", \"Str_KS_About\", \"Help\"", StringComparison.Ordinal);
            int row = table.IndexOf("new(\"Ctrl+,\", \"Str_Settings_Title\", \"Help\", [(KbLayer.Ctrl, \"Comma\", \"Str_Settings_Title\")])", StringComparison.Ordinal);
            Assert.True(about >= 0 && row > about && row - about < 200, "Ctrl+, sits in the Help rows beside About");
            Assert.Contains("(\"SettingsButton\", \"Str_Settings_Title\")", Source("Shell", "ActionShortcuts.cs"));
        }

        [Fact]
        public void NoGlobalHotkeyChoiceIsCtrlComma()
        {
            string capture = Source("Services", "QuickCapture.cs");
            var lists = Regex.Matches(capture, @"Choices\s*=\s*\[([^;]*);");
            Assert.Equal(2, lists.Count);   // the quick note and the show window shortcut
            foreach (Match choices in lists)
                foreach (Match key in Regex.Matches(choices.Groups[1].Value, "\"([^\"]+)\""))
                    Assert.StartsWith("Win+Alt+", key.Groups[1].Value);
        }

        [Fact]
        public void NothingOpensWhileLocked()
        {
            string src = Source("Shell", "AppSettings.cs");
            int show = src.IndexOf("internal void ShowAppSettings()", StringComparison.Ordinal);
            int locked = src.IndexOf("if (_security.IsLocked) return;", show, StringComparison.Ordinal);
            int dialog = src.IndexOf("new AppSettingsDialog", show, StringComparison.Ordinal);
            Assert.True(show >= 0 && locked > show && locked < dialog);
        }

        [Theory]
        [InlineData("StartWithWindowsBox", "AboutStartWithWindows", "AboutStartWithWindows_Click")]
        [InlineData("StartupUpdateBox", "AboutStartupUpdateCheck", "AboutStartupUpdateCheck_Click")]
        [InlineData("WhatsNewBox", "AboutWhatsNewCheck", "AboutWhatsNewCheck_Click")]
        [InlineData("ShowTipsBox", "AboutShowTips", "AboutShowTips_Click")]
        [InlineData("DetectMarkdownBox", "AboutDetectMarkdown", "AboutDetectMarkdown_Click")]
        [InlineData("CloseToTrayBox", "AboutCloseToTray", "AboutCloseToTray_Click")]
        [InlineData("KeepTrayIconBox", "AboutKeepTrayIcon", "AboutKeepTrayIcon_Click")]
        [InlineData("LockWithWindowsBox", "AboutLockWithWindows", "AboutLockWithWindows_Click")]
        public void EachBoxRunsTheHandlerItAlwaysHad(string box, string state, string handler)
        {
            Assert.NotNull(Named(Load("Controls", "AppSettingsDialog.xaml"), box));
            Assert.Contains($"Bind(dialog.{box}, {state}, {handler});", Source("Shell", "AppSettings.cs"));
        }

        [Theory]
        [InlineData("IdleLockCombo", "AboutIdleLockCombo", "AboutIdleLock_Changed")]
        [InlineData("QuickHotkeyCombo", "AboutQuickHotkeyCombo", "AboutQuickHotkey_Changed")]
        [InlineData("ShowHotkeyCombo", "AboutShowHotkeyCombo", "AboutShowHotkey_Changed")]
        public void EachListSavesThroughTheHandlerItAlwaysHad(string combo, string state, string handler)
        {
            Assert.NotNull(Named(Load("Controls", "AppSettingsDialog.xaml"), combo));
            string src = Source("Shell", "AppSettings.cs");
            Assert.Contains($"Mirror(dialog.{combo}, {state});", src);
            Assert.Contains($"{state}.SelectionChanged += {handler};", src);
        }

        [Fact]
        public void TheShortcutsInMenusBoxBindsTheSharedSwitch()
        {
            XElement box = Named(Load("Controls", "AppSettingsDialog.xaml"), "ShortcutsInMenusBox");
            Assert.Equal("{Binding Source={x:Static kl:ShortcutHints.Current}, Path=Enabled, Mode=TwoWay}", (string?)box.Attribute("IsChecked"));
        }

        // A plain window (1.8.2): 8px from the window's sides, two columns 16px apart that each stack their
        // own sections, headings above their settings with no boxes, every option a row that lights up
        // under the pointer and every list a SettingsCombo. AppSettingsWindowLayoutTests measures it.
        [Fact]
        public void SettingsSitInAPlainWindow()
        {
            XDocument dialog = Load("Controls", "AppSettingsDialog.xaml");
            XElement body = Named(dialog, "SettingsBody");
            Assert.Equal("8,8,8,8", (string?)body.Attribute("Margin"));
            Assert.Equal("8,0,8,8", (string?)Named(dialog, "CloseBtn").Parent!.Attribute("Margin"));
            Assert.Equal(new[] { "*", "16", "*" },
                body.Descendants().Where(e => e.Name.LocalName == "ColumnDefinition").Select(c => (string?)c.Attribute("Width")));
            Assert.DoesNotContain(body.Elements(), e => e.Name.LocalName == "Grid.RowDefinitions");

            string[] Headings(string column) => Named(dialog, column).Elements().Where(e => e.Name.LocalName == "StackPanel")
                .Select(s => (string?)s.Elements().First().Attribute("Text") ?? "").ToArray();
            Assert.Equal(new[] { "{DynamicResource Str_Settings_Behavior}", "{DynamicResource Str_Settings_Tray}", "{DynamicResource Str_Settings_Lock}" }, Headings("LeftColumn"));
            Assert.Equal(new[] { "{DynamicResource Str_Settings_Startup}", "{DynamicResource Str_Settings_Hotkeys}", "{DynamicResource Str_Trash}", "{DynamicResource Str_Voice_Title}" }, Headings("RightColumn"));

            Assert.DoesNotContain(dialog.Descendants(), e => e.Name.LocalName == "Style" && (string?)e.Attribute(X + "Key") == "SettingsBox");
            Assert.DoesNotContain(body.Descendants(), e => e.Name.LocalName == "ContentControl");
            XElement check = dialog.Descendants().Single(e => e.Name.LocalName == "Style" && (string?)e.Attribute(X + "Key") == "SettingsCheck");
            Assert.Equal("{StaticResource ThemeCheck}", (string?)check.Attribute("BasedOn"));
            Assert.All(body.Descendants().Where(e => e.Name.LocalName == "CheckBox"), box =>
            {
                Assert.Equal("{StaticResource SettingsCheck}", (string?)box.Attribute("Style"));
                Assert.Null(box.Attribute("Margin"));
            });
            Assert.All(body.Descendants().Where(e => e.Name.LocalName == "ComboBox"), list =>
            {
                Assert.Equal("{StaticResource SettingsCombo}", (string?)list.Attribute("Style"));
                Assert.Null(list.Attribute("Margin"));
                Assert.Null(list.Attribute("MinWidth"));
                Assert.Null(list.Attribute("Width"));
            });
        }

        [Fact]
        public void TheWindowIsTitledWithAHyphenAndClosesOnEscAndCtrlComma()
        {
            string src = Source("Controls", "AppSettingsDialog.xaml.cs");
            Assert.Contains("Title = \"KillerNotes - \" + ", src);
            Assert.Contains("Key.Escape, ModifierKeys.None, Close", src);
            Assert.Contains("Key.OemComma, ModifierKeys.Control, Close", src);
            Assert.Equal("{DynamicResource Str_Settings_Title}", (string?)Named(Load("Controls", "AppSettingsDialog.xaml"), "TitleBar").Attribute("Subtitle"));
        }

        [Fact]
        public void EveryLanguageHasTheNewKeys()
        {
            string[] keys = { "Str_Settings_Title", "Str_Settings_Startup", "Str_Settings_Behavior", "Str_Settings_Tray", "Str_Settings_Lock", "Str_Settings_Hotkeys",
                "Str_Settings_TabbedView", "Str_Settings_TabbedViewHint" };
            var files = Directory.GetFiles(Path.Combine(Root(), "Strings"), "*.xaml");
            Assert.Equal(30, files.Length);
            foreach (string file in files)
            {
                string text = File.ReadAllText(file);
                foreach (string key in keys)
                {
                    var value = Regex.Match(text, $"x:Key=\"{key}\">([^<]+)<");
                    Assert.True(value.Success, $"{Path.GetFileName(file)} lacks {key}");
                }
            }
        }
    }
}
