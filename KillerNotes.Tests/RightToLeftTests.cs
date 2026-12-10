using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    // Arabic, Hebrew, Persian and Urdu turn the interface around (Services/LayoutDirection.cs). What
    // the user wrote is not the interface: each line of a note, and each title, reads in the
    // direction of its own first letter (Services/TextDirection.cs), whatever language the menus use.
    public sealed class RightToLeftTests
    {
        private const FlowDirection Ltr = FlowDirection.LeftToRight, Rtl = FlowDirection.RightToLeft;

        [Theory]
        [InlineData("ar", true)]
        [InlineData("he-IL", true)]
        [InlineData("fa-IR", true)]
        [InlineData("ur-PK", true)]
        [InlineData("en-US", false)]
        [InlineData("de-DE", false)]
        [InlineData("ja-JP", false)]
        [InlineData("hi-IN", false)]
        [InlineData("id-ID", false)]
        public void InterfaceDirectionFollowsTheLanguage(string culture, bool rightToLeft)
            => Assert.Equal(rightToLeft ? Rtl : Ltr, LayoutDirection.For(new CultureInfo(culture)));

        [Theory]
        [InlineData("ar", "Ar")]
        [InlineData("he-IL", "HeIL")]
        [InlineData("fa-IR", "FaIR")]
        [InlineData("ur-PK", "UrPK")]
        public void EachRightToLeftLanguageHasItsFileCultureAndWindowsMatch(string code, string name)
        {
            var locale = (Locale)Enum.Parse(typeof(Locale), name);
            Assert.Equal(code, LocaleManager.FileFor(locale));
            Assert.True(LocaleManager.CultureFor(locale).TextInfo.IsRightToLeft);
            Assert.Equal(locale, LocaleManager.LocaleForCulture(new CultureInfo(code)));
            Assert.True(File.Exists(Path.Combine(Root(), "Strings", code + ".xaml")), $"Strings/{code}.xaml is missing.");
        }

        [Fact]
        public void HebrewKeepsItsOldIsoCode() => Assert.Equal(Locale.HeIL, LocaleManager.LocaleForCulture(new CultureInfo("he")));

        [Theory]
        [InlineData("Shopping list", Ltr)]
        [InlineData("قائمة التسوق", Rtl)]
        [InlineData("רשימת קניות", Rtl)]
        [InlineData("فهرست خرید", Rtl)]
        [InlineData("خریداری کی فہرست", Rtl)]
        // Digits, punctuation and Markdown markers say nothing; the first letter decides.
        [InlineData("12. قائمة", Rtl)]
        [InlineData("# عنوان", Rtl)]
        [InlineData("- [ ] item", Ltr)]
        [InlineData("> שלום", Rtl)]
        [InlineData("٣ تفاح", Rtl)]
        // A line that opens with a link reads left to right, as the Unicode first-strong rule says.
        [InlineData("https://example.com عربي", Ltr)]
        [InlineData("Windows يعمل", Ltr)]
        [InlineData("日本語", Ltr)]
        public void ALineReadsInTheDirectionOfItsFirstLetter(string text, FlowDirection expected)
            => Assert.Equal(expected, TextDirection.Of(text));

        [Theory]
        [InlineData("")]
        [InlineData(null)]
        [InlineData("   ")]
        [InlineData("2026-12-07 14:30")]
        [InlineData("--- * ** ###")]
        [InlineData("٣٤٥")]
        public void ALineWithNoLetterHasNoDirectionOfItsOwn(string? text) => Assert.Null(TextDirection.Of(text));

        [Fact]
        public void ALineWithNoLetterFollowsTheLineAboveIt()
        {
            var lines = new[] { "", "שלום", "", "123", "Hello", "", "---" };
            Assert.Equal(new[] { Ltr, Rtl, Rtl, Rtl, Ltr, Ltr, Ltr }, TextDirection.Resolve(lines, Ltr));
        }

        [Fact]
        public void LinesWithNoLetterAboveThemTakeTheInterfaceDirection()
        {
            // A fresh note in an Arabic interface starts its caret on the right; the first English
            // letter turns the line around.
            Assert.Equal(new[] { Rtl, Rtl, Ltr }, TextDirection.Resolve(new[] { "", "42", "Hello" }, Rtl));
            Assert.Equal(new[] { Ltr }, TextDirection.Resolve(new[] { "" }, Ltr));
        }

        [Fact]
        public void MarkdownFencesAndWhatTheyHoldAreMarked()
        {
            var lines = new[] { "مرحبا", "```", "x = 1", "```", "", "  ~~~js", "שלום", "~~~", "Hello" };
            Assert.Equal(new[] { false, true, true, true, false, true, true, true, false }, TextDirection.MarkdownFences(lines));
            // An unclosed fence runs to the end, as Markdown renders it.
            Assert.Equal(new[] { false, true, true }, TextDirection.MarkdownFences(new[] { "a", "```", "b" }));
        }

        [Fact]
        public void PinnedLinesReadLeftToRightAndLeaveTheCarryAlone()
        {
            var lines = new[] { "مرحبا", "x = 1", "", "Hello" };
            Assert.Equal(new[] { Rtl, Ltr, Rtl, Ltr }, TextDirection.Resolve(lines, new[] { false, true, false, false }, Ltr));
        }

        [Fact]
        public void EachParagraphOfANoteReadsItsOwnWay() => Sta.Run(() =>
        {
            var english = new Paragraph(new Run("Hello"));
            var arabic = new Paragraph(new Bold(new Run("  مرحبا")));
            var empty = new Paragraph();
            var code = new Paragraph(new Run("x = 1") { FontFamily = new System.Windows.Media.FontFamily("Consolas") });
            var picture = new System.Windows.Controls.Image();
            var withPicture = new Paragraph(new InlineUIContainer(picture));
            var hebrewItem = new Paragraph(new Run("שלום"));
            var list = new List(new ListItem(hebrewItem));
            var doc = new FlowDocument();
            foreach (var block in new Block[] { english, arabic, empty, code, withPicture, list }) doc.Blocks.Add(block);

            Assert.True(NoteTextDirection.Apply(doc, markdown: false, Ltr));
            Assert.Equal(Ltr, english.FlowDirection);
            Assert.Equal(Rtl, arabic.FlowDirection);
            Assert.Equal(Rtl, empty.FlowDirection);        // follows the line above
            Assert.Equal(Ltr, code.FlowDirection);         // code reads left to right in any note
            Assert.Equal(Rtl, withPicture.FlowDirection);  // code does not carry; the empty line above does
            Assert.Equal(Rtl, hebrewItem.FlowDirection);
            Assert.Equal(Rtl, list.FlowDirection);         // the bullets sit on the side the items start
            // A second pass changes nothing, so an edit never leaves an extra undo step behind.
            Assert.False(NoteTextDirection.Apply(doc, markdown: false, Ltr));
        });

        [Fact]
        public void AMarkdownNoteKeepsItsFencesLeftToRight() => Sta.Run(() =>
        {
            var doc = new FlowDocument();
            MarkdownBlob.Fill(doc, "مرحبا\n```\nمتغير = 1\n```\n");
            NoteTextDirection.Apply(doc, markdown: true, Ltr);
            Assert.Equal(new[] { Rtl, Ltr, Ltr, Ltr, Rtl },
                System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(doc.Blocks, b => b.FlowDirection)));
        });

        [Fact]
        public void AnEmptyNoteStartsOnTheInterfacesSide() => Sta.Run(() =>
        {
            var doc = new FlowDocument(new Paragraph());
            NoteTextDirection.Apply(doc, markdown: false, Rtl);
            Assert.Equal(Rtl, doc.Blocks.FirstBlock.FlowDirection);
        });

        [Fact]
        public void TheFirstLetterTypedIntoAnEmptyLineTurnsIt() => Sta.Run(() =>
        {
            var line = new Paragraph { FlowDirection = Ltr };
            var doc = new FlowDocument(line);
            Assert.Equal(Rtl, NoteTextDirection.ForTyping(line, "م", markdown: false));
            Assert.Null(NoteTextDirection.ForTyping(line, "1", markdown: false));    // a digit says nothing
            line.Inlines.Add(new Run("Hi "));
            Assert.Null(NoteTextDirection.ForTyping(line, "م", markdown: false));    // the first letter already decided
            var code = new Paragraph(new Run(" ") { FontFamily = new System.Windows.Media.FontFamily("Consolas") });
            doc.Blocks.Add(code);
            Assert.Null(NoteTextDirection.ForTyping(code, "م", markdown: false));    // code stays left to right
        });

        [Fact]
        public void EveryPlaceANotesTextShowsReadsItsOwnWay()
        {
            var load = Read("Shell", "Notes.Document.cs");
            Assert.True(load.IndexOf("ApplyNoteTextDirection(", StringComparison.Ordinal) < load.IndexOf("finally { _loadingNote = false; }", StringComparison.Ordinal),
                "The direction pass must run inside the load, so opening a note is never an edit or an undo step.");
            var editor = Read("Shell", "NoteTextDirection.cs");
            Assert.Contains("UndoAction.Undo", editor);   // undo and redo are left alone, or redo would be wiped
            Assert.Contains("PreviewTextInput", editor);
            Assert.Contains("NoteTextDirection.Apply(doc", Read("Shell", "Preview.cs"));
            Assert.Contains("NoteTextDirection.Apply(doc", Read("Controls", "HistoryDialog.xaml.cs"));
            Assert.Contains("TextDirection.Of(NoteBox.Text)", Read("Controls", "QuickNoteWindow.xaml.cs"));
            Assert.Contains("TextDirection.Of(TitleBox.Text)", editor);
        }

        [Fact]
        public void IsolatedTextKeepsItsOwnOrderInsideALineOfTheOtherDirection()
        {
            // Explicit embeddings: an Arabic title in an English row, and an English one in an
            // Arabic row, each read in their own order and only the row decides the alignment.
            Assert.Equal("‫قائمة.‬", TextDirection.Isolate("قائمة.", Ltr));
            Assert.Equal("‪List.‬", TextDirection.Isolate("List.", Rtl));
            // Text that already reads the line's way is left exactly as it is.
            Assert.Equal("List.", TextDirection.Isolate("List.", Ltr));
            Assert.Equal("قائمة.", TextDirection.Isolate("قائمة.", Rtl));
            Assert.Equal("", TextDirection.Isolate("", Rtl));
            Assert.Equal("", TextDirection.Isolate(null, Rtl));
            Assert.Equal("123", TextDirection.Isolate("123", Rtl));
        }

        [Fact]
        public void EveryWindowAndPopupTakesTheLanguagesDirectionFromStartup()
        {
            string app = Read("App.xaml.cs");
            int install = app.IndexOf("Services.LayoutDirection.Install();", StringComparison.Ordinal);
            Assert.True(install > 0, "App.OnStartup must install the language direction.");
            // Before the uninstall prompts and the first window, which are the first things to show.
            Assert.True(install < app.IndexOf("Uninstall(silent", StringComparison.Ordinal));
            Assert.True(install < app.IndexOf("base.OnStartup(e);", StringComparison.Ordinal));
            string wiring = Read("Services", "LayoutDirection.Wiring.cs");
            Assert.Contains("typeof(Window), FrameworkElement.LoadedEvent", wiring);
            Assert.Contains("typeof(ContextMenu), ContextMenu.OpenedEvent", wiring);
            Assert.Contains("typeof(ToolTip), ToolTip.OpenedEvent", wiring);
            Assert.Contains("LocaleManager.LocaleChanged += ApplyToOpenWindows;", wiring);
        }

        [Fact]
        public void TheLanguageMenuListsTheFourAndEachNameReadsItsOwnWay()
        {
            string menu = Read("Controls", "LanguageMenu.cs");
            foreach (string row in new[]
            {
                "(Locale.Ar,   \"\\x0627\\x0644\\x0639\\x0631\\x0628\\x064A\\x0629\", \"ar\")",
                "(Locale.HeIL, \"\\u05E2\\u05D1\\u05E8\\u05D9\\u05EA\", \"he-IL\")",
                "(Locale.FaIR, \"\\u0641\\u0627\\u0631\\u0633\\u06CC\", \"fa-IR\")",
                "(Locale.UrPK, \"\\u0627\\u0631\\u062F\\u0648\", \"ur-PK\")",
            })
                Assert.Contains(row, menu);
            Assert.DoesNotContain(menu, c => c > 0x7F);   // the kit keeps this file pure ASCII
            Assert.Contains("nameBlock.FlowDirection = LayoutDirection.For(new System.Globalization.CultureInfo(code));", menu);
            Assert.Contains("ShippedLanguages.Ships(LocaleManager.FileFor(l.Loc))", menu);
        }

        [Theory]
        // English: a left sidebar is plain, a right one mirrored. Right to left, the default
        // (start) sidebar shows on the window's right, so it is the mirrored one.
        [InlineData(false, FlowDirection.LeftToRight, FlowDirection.LeftToRight)]
        [InlineData(true, FlowDirection.LeftToRight, FlowDirection.RightToLeft)]
        [InlineData(false, FlowDirection.RightToLeft, FlowDirection.RightToLeft)]
        [InlineData(true, FlowDirection.RightToLeft, FlowDirection.LeftToRight)]
        public void SidebarRowsMirrorWhenTheyShowOnTheWindowsRight(bool sidebarRight, FlowDirection ui, FlowDirection row)
            => Assert.Equal(row, KillerNotes.Shell.MainWindow.RowFlow(sidebarRight, ui));

        [Theory]
        [InlineData("", FlowDirection.RightToLeft, "")]
        [InlineData("", FlowDirection.LeftToRight, "")]
        [InlineData("", FlowDirection.RightToLeft, "")]
        public void CollapsedChevronsPointAlongTheReadingDirection(string glyph, FlowDirection flow, string shown)
            => Assert.Equal(shown, KillerNotes.Controls.ReadingChevronConverter.For(glyph, flow));

        [Theory]
        [InlineData(System.Windows.Input.Key.Left, FlowDirection.RightToLeft, System.Windows.Input.Key.Right)]
        [InlineData(System.Windows.Input.Key.Right, FlowDirection.RightToLeft, System.Windows.Input.Key.Left)]
        [InlineData(System.Windows.Input.Key.Left, FlowDirection.LeftToRight, System.Windows.Input.Key.Left)]
        [InlineData(System.Windows.Input.Key.Up, FlowDirection.RightToLeft, System.Windows.Input.Key.Up)]
        public void SidebarArrowsGoTheWayTheyPointOnScreen(System.Windows.Input.Key pressed, FlowDirection flow, System.Windows.Input.Key meant)
        {
            Assert.Equal(meant, MirroredKeys.Logical(pressed, flow));
            Assert.Contains("MirroredKeys.Logical(e.SystemKey, FlowDirection) == Key.Right", Read("Shell", "Shortcuts.cs"));
        }

        [Fact]
        public void AFlyoutBesideARightToLeftTargetOpensOnTheWindow() => Sta.Run(() =>
        {
            // WPF anchors a custom popup at a right-to-left target's visual top-right and still adds
            // the offset to the right, so every rail menu hung off the window's right edge.
            var mirrored = new System.Windows.Controls.Border { FlowDirection = Rtl };
            Assert.Equal(-48.0, KillerNotes.Controls.FlyoutPlacement.ScreenX(8, 40, mirrored));
            Assert.Equal(8.0, KillerNotes.Controls.FlyoutPlacement.ScreenX(8, 40, new System.Windows.Controls.Border()));
            Assert.Equal(8.0, KillerNotes.Controls.FlyoutPlacement.ScreenX(8, 40, null));
        });

        [Fact]
        public void AFormatDropdownHangsFromItsButtonsStartEdge() => Sta.Run(() =>
        {
            // The point is the popup's visual top-left measured from the button's screen origin, which
            // is the visual top-right of a right-to-left button. The card's start edge meets the button's.
            var button = new Size(40, 20);
            var halo = new Point(22, 18);
            var card = new Size(200, 100);
            var ltr = KillerNotes.Shell.DropdownPlacement.Place(new System.Windows.Controls.Border(), button, halo, card)[0].Point;
            Assert.Equal(-22.0, ltr.X);
            var rtl = KillerNotes.Shell.DropdownPlacement.Place(new System.Windows.Controls.Border { FlowDirection = Rtl }, button, halo, card)[0].Point;
            Assert.Equal(-200.0 - 22, rtl.X);
            Assert.Equal(ltr.Y, rtl.Y);
            // The sort card's keep-inside-the-sidebar clamp mirrors with it.
            Assert.Contains("SortBtn.FlowDirection == FlowDirection.RightToLeft", Read("Shell", "Notes.Sort.cs"));
        });

        [Fact]
        public void ARightClickMenuOpensTowardTheReadingStart()
        {
            // The popup's offset in screen units. Left to right the card's top-left sits the family
            // 5px gap right of the cursor; right to left its top-right sits 5px left of it. WPF already
            // anchors a right-to-left popup by its right edge, so only the halo and the gap move the
            // offset. MenuPlacementWindowTests checks the real popup.
            var halo = new Thickness(22, 18, 22, 26);
            Assert.Equal(500.0 - 22 + 5, KillerNotes.Shell.MainWindow.MenuLeft(500, halo, rightToLeft: false));
            Assert.Equal(500.0 + 22 - 5, KillerNotes.Shell.MainWindow.MenuLeft(500, halo, rightToLeft: true));
        }

        [Theory]
        // English text whose order is fixed: the copyright line and paths.
        [InlineData("Shell/MainWindow.xaml", "FooterCopyright")]
        [InlineData("Controls/BackupDialog.xaml", "FolderBox")]
        // A keyboard's layout and a calculator's keypad and readout are physical, not reading order.
        [InlineData("Shell/MainWindow.xaml", "ShortcutKeyboardHost")]
        [InlineData("Shell/MainWindow.xaml", "KalcKeys")]
        [InlineData("Shell/MainWindow.xaml", "KalcDisplay")]
        public void FixedOrderSurfacesStayLeftToRight(string file, string name)
        {
            System.Xml.Linq.XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            var element = System.Linq.Enumerable.FirstOrDefault(
                System.Xml.Linq.XDocument.Load(Path.Combine(Root(), file)).Descendants(),
                e => (string?)e.Attribute(x + "Name") == name);
            Assert.True(element != null, $"{file} names no {name}.");
            Assert.Equal("LeftToRight", (string?)element!.Attribute("FlowDirection"));
        }

        private static string Read(params string[] parts) => File.ReadAllText(Path.Combine(Root(), Path.Combine(parts)));

        private static string Root()
        {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
                if (File.Exists(Path.Combine(directory.FullName, "KillerNotes.csproj"))) return directory.FullName;
            throw new InvalidOperationException("Cannot locate application sources.");
        }
    }
}
