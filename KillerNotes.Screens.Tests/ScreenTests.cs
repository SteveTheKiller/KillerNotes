using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>The app as somebody with a phone in their hand meets it.</summary>
    public sealed class ScreenTests : WithDatabase
    {
        private static readonly Point Left = new(60, 600), Right = new(330, 600);

        public override void Dispose()
        {
            base.Dispose();
            EngineHost.GetSetting = _ => null;
            EngineHost.SetSetting = (_, _) => { };
            EngineHost.RemoveSetting = _ => { };
        }

        // Android counts the keyboard without the navigation bar under it, and both are in the way.
        [Theory]
        [InlineData(580, 287, 311)]
        [InlineData(604, 287, 287)]
        [InlineData(0, 0, 0)]
        public void NothingOfTheNoteIsBehindTheKeyboard(double top, double height, double covered) =>
            Assert.Equal(covered, AppView.Covered(891, new Rect(0, top, 411, height)));

        private static NoteNode Review()
        {
            var editor = new NoteEditor(Notes.From("<P>Two offices, 22 workstations, one imaging server and a NAS. Overall the quarter was quiet.</P><P>System status</P><P>Front desk PC replaced after the SSD failed</P><P>Two phishing emails reported by staff, both blocked</P><P>New operatory 4 drop terminated and labeled</P><P>Recommendations</P><P>The imaging server is five years old and is the only single point of failure left on site.</P>"));
            editor.MoveTo(new(5, 0)); editor.SetHeading(2);
            editor.Select(new(2, 0), new(4, 5)); editor.ToggleList("Disc");
            editor.MoveTo(new(1, 0)); editor.SetHeading(2);
            return editor.Note;
        }

        private static long Fill()
        {
            NoteStore.AddTag("On-site", "#50AEE8");
            NoteStore.AddTag("Reference", "#1EA54C");
            NoteStore.AddTag("Urgent", "#DD504B");
            NoteStore.AddGroup("Meadowbrook Vet"); NoteStore.SetGroupColor("Meadowbrook Vet", "#DD504B");
            NoteStore.AddGroup("Northwind Dental"); NoteStore.SetGroupColor("Northwind Dental", "#2AB5A0");
            void Note(string title, string group, string tags, string color = "", string text = "Escalation for the main office, in order:")
            {
                long id = Add(title, Notes.From("<P>" + text + "</P>"));
                NoteStore.SetNoteGroup(id, group);
                NoteStore.SetNoteTags(id, tags);
                NoteStore.SetTitleColor(id, color);
            }
            Note("Printer mapping", "Meadowbrook Vet", "Reference");
            Note("Outage review", "Meadowbrook Vet", "Urgent, On-site", "#DD504B");
            Note("Cutover checklist", "Meadowbrook Vet", "On-site");
            Note("Imaging server quirk", "Northwind Dental", "Reference", "#2AB5A0");
            Note("After-hours contacts", "Northwind Dental", "Reference");
            long id = Add("Northwind Dental - quarterly review", Review());
            NoteStore.SetNoteGroup(id, "Northwind Dental");
            NoteStore.SetNoteTags(id, "On-site, Reference");
            NoteStore.SetTitleColor(id, "#2AB5A0");
            return id;
        }

        private void Remember(long id)
        {
            var settings = new Settings(Path.Combine(Folder, "settings.json"));
            settings["LastNote"] = NoteStore.ActiveDbFile + "|" + id;
            settings["BlackAccent"] = "Green";
        }

        [Fact]
        public async Task TheLastNoteOpensAndASwipeBringsThePanelOut()
        {
            long id = Fill();
            Remember(id);
            await Phone.Run(Folder, phone =>
            {
                Assert.Equal(id, phone.App.Note.Current!.Id);
                Assert.False(phone.App.IsPanelOpen);
                phone.Picture("1-note");

                phone.Swipe(Left, Right);
                Assert.True(phone.App.IsPanelOpen);
                Assert.Equal("6 notes", phone.App.Side.Count);
                phone.Picture("2-panel");

                phone.Swipe(Right, Left);
                Assert.False(phone.App.IsPanelOpen);
                phone.Tap("Expand sidebar");
                Assert.True(phone.App.IsPanelOpen);
                Assert.True(phone.App.Back());
                Assert.False(phone.App.IsPanelOpen);
                Assert.False(phone.App.Back());   // now the system leaves the app
            });
        }

        [Fact]
        public async Task AGroupWithNoNotesOfItsOwnShowsNoNumberAsOnTheDesktop()
        {
            NoteStore.AddGroup("Client Sites");
            NoteStore.AddGroup(NoteStore.GroupPath("Client Sites", "Meadowbrook Vet"), "Client Sites");
            long id = Add("Printer mapping", Notes.From("<P>Front desk</P>"));
            NoteStore.SetNoteGroup(id, NoteStore.GroupPath("Client Sites", "Meadowbrook Vet"));
            Remember(id);
            await Phone.Run(Folder, phone =>
            {
                string[] Words(string name) => [.. phone.Find(name).GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text?.Length > 0).Select(t => t.Text!)];
                phone.Tap("Expand sidebar");
                phone.Picture("2-panel-parent-group");
                Assert.Contains("1", Words("Meadowbrook Vet, 1"));
                Assert.DoesNotContain("0", Words("Client Sites"));
            });
        }

        // Android before 11 goes on saying how tall its bars are when they are hidden.
        [Fact]
        public async Task FullScreenKeepsNoRoomForTheBars()
        {
            Remember(Fill());
            await Phone.Run(Folder, phone =>
            {
                phone.Host.Edges = new(0, 30, 0, 0);   // a camera in the screen is still there
                phone.App.ApplyFullScreen();
                Assert.Equal(default, phone.App.Safe);
                phone.App.Settings.Set("FullScreen", true);
                phone.App.ApplyFullScreen();
                phone.Settle();
                Assert.Equal(new Thickness(0, 30, 0, 0), phone.App.Safe);
                Assert.Equal(30, phone.App.Note.Margin.Top);
            });
        }

        [Theory]
        [InlineData("Black", "EnUS")]
        [InlineData("Dark", "EnUS")]
        [InlineData("TrashPolka", "EnUS")]
        [InlineData("98SE", "De")]
        [InlineData("Light", "HeIL")]
        [InlineData("Blood", "EnUS")]
        public async Task TheCopyrightIsOnTheOpeningScreensAndInAboutButNotUnderTheNote(string theme, string language)
        {
            const string copyright = "© 2026 Steve the Killer";
            Remember(Fill());
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["Theme"] = theme, ["Locale"] = language };
            await Phone.Run(Folder, async phone =>
            {
                Assert.False(phone.Shows(copyright));
                if (theme == "TrashPolka") await phone.Until(() => phone.ColorsIn(new(20, 420, 320, 250)) > 20);   // its ink
                phone.Picture($"50-{theme}-note");

                foreach (var (name, page) in new (string, Page)[] { ("welcome", new WelcomePage(phone.App)), ("unlock", new UnlockPage(phone.App)) })
                {
                    phone.App.Show(page);
                    phone.Settle();
                    var line = phone.Find(copyright);
                    Assert.InRange(phone.Middle(line).Y, 692, 720);
                    Assert.Equal(180, phone.Middle(line).X, 1.0);
                    phone.Picture($"50-{theme}-{name}");

                    phone.App.PlaceKeyboard(true, new(0, 420, 360, 300));
                    phone.Settle();
                    Assert.False(phone.Shows(copyright));
                    phone.App.PlaceKeyboard(false, default);
                    phone.App.CloseAll();
                }

                phone.App.Show(new AboutPage(phone.App));
                phone.Settle();
                Assert.Equal(180, phone.Reach(phone.Find(copyright)).X, 1.0);
                phone.Picture($"50-{theme}-about");
            }, 360, 720);
        }

        [Fact]
        public async Task OnItsSideTheOpeningScreensStillReachEveryButton()
        {
            Remember(Fill());
            await Phone.Run(Folder, phone =>
            {
                phone.App.Show(new WelcomePage(phone.App));
                phone.Settle();
                phone.Picture("51-side-welcome");
                // The icon and the name are one piece where they stand side by side, so no icon stands alone.
                Assert.DoesNotContain(phone.App.Front!.GetVisualDescendants().OfType<Image>(), i => i.IsEffectivelyVisible);
                Assert.Single(phone.App.Front!.GetVisualDescendants().OfType<AppName>(), n => n.IsEffectivelyVisible);
                double line = phone.Find("© 2026 Steve the Killer").TranslatePoint(default, phone.Window)!.Value.Y;
                Assert.InRange(phone.Reach(phone.Find("Open a copy from a computer")).Y, 0, line);
                phone.App.CloseAll();

                phone.Host.Edges = new(0, 24, 0, 0);
                phone.App.Settings.Set("FullScreen", true);
                phone.App.ApplyFullScreen();
                phone.App.Show(new UnlockPage(phone.App));
                phone.Settle();
                phone.Picture("51-side-unlock");
                // The password can be typed without scrolling to it first.
                double other = phone.Find("Use another database").TranslatePoint(default, phone.Window)!.Value.Y;
                var unlock = phone.Find("Unlock");
                Assert.InRange(unlock.TranslatePoint(new(0, unlock.Bounds.Height), phone.Window)!.Value.Y, 200, other);
            }, 720, 360);
        }

        // Nothing stands below the note any more, so its own end has to stay above the navigation buttons.
        [Fact]
        public async Task TheEndOfTheNoteIsClearOfTheNavigationButtons()
        {
            Remember(Fill());
            await Phone.Run(Folder, phone =>
            {
                phone.Host.Edges = new(0, 0, 0, 48);
                phone.App.Settings.Set("FullScreen", true);
                phone.App.ApplyFullScreen();
                phone.Settle();
                Assert.Equal(88, phone.App.Note.Surface!.Page.Bottom);

                phone.App.Note.ToggleCalculator();   // it is clear of them itself
                phone.Settle();
                Assert.Equal(40, phone.App.Note.Surface!.Page.Bottom);
                phone.App.Note.ToggleCalculator();

                phone.App.Note.Surface!.Focus();     // and so is the format bar
                phone.Settle();
                Assert.True(phone.App.Note.Bar!.IsVisible);
                Assert.Equal(40, phone.App.Note.Surface!.Page.Bottom);
            });
        }

        [Fact]
        public async Task LookingAtANoteIsNotAnEdit()
        {
            long id = Fill();
            Remember(id);
            await Phone.Run(Folder, phone =>
            {
                Assert.False(phone.App.Note.IsDirty);
                var other = NoteStore.List<NoteRecord>().Single(n => n.Title == "After-hours contacts");
                phone.App.ShowNote(other.Id);
                phone.Settle();
                Assert.False(phone.App.Note.IsDirty);
                phone.App.Restyle();
                phone.Settle();
                Assert.False(phone.App.Note.IsDirty);
            });
        }

        [Fact]
        public async Task PickingANoteOpensItAndHidesThePanel()
        {
            long id = Fill();
            Remember(id);
            await Phone.Run(Folder, phone =>
            {
                phone.App.OpenPanel();
                phone.Settle();
                var row = NoteStore.List<NoteRecord>().Single(n => n.Title == "After-hours contacts");
                phone.Tap($"After-hours contacts, Edited {SidePanel.Date(row)}");
                Assert.Equal(row.Id, phone.App.Note.Current!.Id);
                Assert.False(phone.App.IsPanelOpen);
            });
        }

        [Fact]
        public async Task WhatIsTypedIsSavedWhenTheAppGoesAway()
        {
            long id = Fill();
            Remember(id);
            await Phone.Run(Folder, phone =>
            {
                phone.App.Note.Surface!.Focus();
                phone.App.Note.Editor!.MoveTo(phone.App.Note.Editor.EndOfNote);
                phone.Keys(" Replace it.");
                phone.App.Note.Title!.Text = "Quarterly review";
                phone.Settle();
                Assert.True(phone.App.Note.Bar!.IsVisible);
                phone.Picture("3-typing");
                Assert.True(phone.App.Note.IsDirty);

                phone.App.Left();

                Assert.False(phone.App.Note.IsDirty);
                Assert.EndsWith("left on site. Replace it.", NoteStore.LoadPlain(id).Trim());
                Assert.Equal("Quarterly review", NoteStore.GetNote<NoteRecord>(id)!.Title);
                Assert.Empty(phone.Host.Problems);
            });
        }

        [Fact]
        public async Task TheFormatBarChangesTheNoteAndShowsWhereTheCaretIs()
        {
            long id = Add("Plan", Notes.From("<P>one two</P>"));
            Remember(id);
            await Phone.Run(Folder, phone =>
            {
                var note = phone.App.Note;
                note.Surface!.Focus();
                note.Editor!.Select(new(0, 4), new(0, 7));
                phone.Settle();
                phone.Tap("Bold");
                Assert.True(note.Bar!.IsLit("bold"));
                Assert.True(note.Surface.IsFocused);   // or the keyboard would go away
                note.Editor.MoveTo(new(0, 1));
                phone.Settle();
                Assert.False(note.Bar.IsLit("bold"));
                phone.Tap("Undo");
                Assert.False(note.Editor.CanUndo);
                note.Editor.Select(new(0, 4), new(0, 7));
                phone.Settle();
                Assert.Null(note.Editor.FormatAtStart("FontWeight"));
                Assert.False(note.Bar.IsLit("bold"));
            }, width: 900);
        }

        [Fact]
        public async Task HoldingANoteOpensItsMenuAndDeletingAsksFirst()
        {
            long id = Fill();
            Remember(id);
            await Phone.Run(Folder, async phone =>
            {
                phone.App.OpenPanel();
                phone.Settle();
                var row = NoteStore.GetNote<NoteRecord>(id)!;
                await phone.Hold($"{row.Title}, Edited {SidePanel.Date(row)}");
                Assert.True(phone.Shows("Duplicate"));
                Assert.True(phone.App.IsPanelOpen);   // lifting the finger is not a tap on the note
                phone.Picture("4-note-menu");

                phone.Tap("Delete note");
                phone.Picture("4b-delete");
                phone.Tap("Cancel");
                Assert.False(NoteStore.GetNote<NoteRecord>(id)!.IsDeleted);

                await phone.Hold($"{row.Title}, Edited {SidePanel.Date(row)}");
                phone.Tap("Delete note");
                phone.Tap("Delete");
                Assert.True(NoteStore.GetNote<NoteRecord>(id)!.IsDeleted);
                Assert.Null(phone.App.Note.Current);
            });
        }

        [Fact]
        public async Task TheMenuOfANoteDoesWhatItSays()
        {
            long id = Fill();
            Remember(id);
            await Phone.Run(Folder, async phone =>
            {
                long other = NoteStore.List<NoteRecord>().Single(n => n.Title == "Outage review").Id;
                NoteRecord Row(long note) => NoteStore.GetNote<NoteRecord>(note)!;
                async Task Menu(long note, string choice)
                {
                    phone.Settle();
                    await phone.Hold($"{Row(note).Title}, Edited {SidePanel.Date(Row(note))}");
                    if (choice.Length > 0) phone.Tap(choice);
                }
                phone.App.OpenPanel();

                await Menu(other, "");
                phone.Picture("12-held");
                phone.Tap("Pin");
                Assert.True(Row(other).Pinned);
                await Menu(other, "Unpin");
                Assert.False(Row(other).Pinned);

                await Menu(other, "Purple, 9A6AE8");
                Assert.Equal("#9A6AE8", Row(other).TitleColor);

                // The open note and one that is not open take different ways.
                foreach (long note in new[] { id, other })
                {
                    await Menu(note, "Rename");
                    phone.Picture("12-rename");
                    phone.Type("Rename", "Renamed " + note);
                    phone.Tap("Rename");
                    Assert.Equal("Renamed " + note, Row(note).Title);
                }
                Assert.Equal("Renamed " + id, phone.App.Note.Title!.Text);
                Assert.EndsWith("left on site.", NoteStore.LoadPlain(id).Trim());

                await Menu(other, "Tags");
                phone.Picture("12-tags");
                phone.Tap("Urgent, active");
                Assert.Equal("On-site", Row(other).Tags);
                await Menu(other, "Tags");
                phone.Tap("New tag");
                phone.Type("New tag", "Billing");
                phone.Tap("Add");
                Assert.Equal(["On-site", "Billing"], NoteStore.SplitTags(Row(other).Tags));

                await Menu(other, "Group");
                phone.Picture("12-group");
                phone.Tap("Northwind Dental");
                Assert.Equal("Northwind Dental", Row(other).Notebook);

                await Menu(other, "Share");
                phone.Tap("Share");
                phone.Picture("12-share");
                phone.Type("Password", "test-password-1");
                phone.Tap("Share");
                Assert.Empty(phone.Host.Shared);   // the second password is missing
                phone.Type("Confirm password", "test-password-1");
                phone.Tap("Share");
                string shared = Assert.Single(phone.Host.Shared);
                Assert.Equal(1, NoteStore.ImportNotes(shared, "test-password-1"));

                int before = NoteStore.List<NoteRecord>().Count;
                await Menu(id, "Duplicate");
                Assert.Equal(before + 1, NoteStore.List<NoteRecord>().Count);
                Assert.Equal($"Renamed {id} (copy)", phone.App.Note.Title!.Text);
                Assert.Equal(NoteStore.LoadPlain(id), NoteStore.LoadPlain(phone.App.Note.Current!.Id));

                phone.App.ClosePanel();
                Sheets.Outline(phone.App);
                phone.Picture("12-outline");
                phone.Tap("Recommendations");
                Assert.Equal(5, phone.App.Note.Editor!.Caret.Block);
                Sheets.Language(phone.App);
                phone.Picture("12-languages");
                Assert.Empty(phone.Host.Problems);
            });
        }

        [Fact]
        public async Task TheMenuOfAGroupAndTheTrashDoWhatTheySay()
        {
            long id = Fill();
            Remember(id);
            await Phone.Run(Folder, async phone =>
            {
                phone.App.OpenPanel();
                phone.Settle();
                await phone.Hold("Meadowbrook Vet, 3");
                phone.Picture("12-group-menu");
                phone.Tap("Rename group...");
                phone.Type("Rename this group", "Northwind Dental");
                phone.Tap("Rename");
                Assert.Contains("Meadowbrook Vet", NoteStore.ListGroupTree().Select(g => g.Path));   // that name is taken
                phone.Type("Rename this group", "Lakeside Vet");
                phone.Tap("Rename");
                Assert.Equal(3, NoteStore.List<NoteRecord>().Count(n => n.Notebook == "Lakeside Vet"));

                await phone.Hold("Lakeside Vet, 3");
                phone.Tap("Delete group");
                phone.Tap("Delete");
                Assert.DoesNotContain("Lakeside Vet", NoteStore.ListGroupTree().Select(g => g.Path));
                Assert.Equal(6, NoteStore.List<NoteRecord>().Count);   // the notes stay

                NoteStore.Trash(id);
                phone.App.NoteGone(id);
                phone.App.Side.Refresh();
                phone.Settle();
                phone.Tap("Trash, 1");
                var row = NoteStore.GetNote<NoteRecord>(id)!;
                phone.Tap($"{row.Title}, Edited {SidePanel.Date(row)}");
                Assert.True(phone.App.Note.Surface!.IsReadOnly);
                phone.Picture("12-in-trash");
                phone.App.OpenPanel();
                phone.Settle();
                await phone.Hold($"{row.Title}, Edited {SidePanel.Date(row)}");
                phone.Tap("Restore");
                Assert.False(NoteStore.GetNote<NoteRecord>(id)!.IsDeleted);
                Assert.False(phone.App.Note.Surface!.IsReadOnly);
                Assert.Empty(phone.Host.Problems);
            });
        }

        [Fact]
        public async Task SettingsAreKept()
        {
            Remember(Fill());
            await Phone.Run(Folder, phone =>
            {
                phone.App.OpenPanel();
                phone.Settle();
                phone.Tap("App Settings");
                phone.Picture("5-settings");
                phone.Tap("List density");
                phone.Picture("5b-choice");
                phone.Tap("Minimal");
                Assert.Equal("2", new Settings(Path.Combine(Folder, "settings.json"))["SidebarDensity"]);
                Assert.True(phone.App.Back());
                phone.Picture("5c-dense");
            });
        }

        [Fact]
        public async Task ALockedDatabaseTakesItsPasswordOnly()
        {
            long id = Fill();
            NoteStore.SetPassword("test-password-1");
            NoteStore.Close();
            Remember(id);
            await Phone.Run(Folder, async phone =>
            {
                Assert.False(NoteStore.IsOpen);
                phone.Type("Password", "wrong");
                phone.Tap("Unlock");
                await phone.Until(() => phone.Shows("Wrong password"));
                Assert.False(NoteStore.IsOpen);
                phone.Picture("6-unlock");

                phone.Type("Password", "test-password-1");
                phone.Tap("Unlock");
                await phone.Until(() => phone.App.Note.Current != null);
                Assert.Equal(id, phone.App.Note.Current!.Id);
                Assert.True(phone.Host.Hidden);

                phone.App.Left();
                phone.Now += TimeSpan.FromMinutes(4);
                phone.App.Returned();
                Assert.True(NoteStore.IsOpen);
                phone.App.Left();
                phone.Now += TimeSpan.FromMinutes(6);
                phone.App.Returned();
                Assert.False(NoteStore.IsOpen);
                Assert.Null(phone.App.Note.Surface);
                phone.Settle();
                Assert.False(phone.Shows("Northwind"));
            });
        }

        [Fact]
        public async Task AFingerprintOpensTheDatabaseAndAChangedPasswordForgetsIt()
        {
            long id = Fill();
            NoteStore.SetPassword("test-password-1");
            string file = NoteStore.ActiveDbFile;
            NoteStore.Close();
            Remember(id);
            var finger = new TestFinger();
            finger.Kept[file] = "test-password-1";
            await Phone.Run(Folder, async phone =>
            {
                await phone.Until(() => phone.App.Note.Current != null);
                phone.App.OpenPanel();
                phone.Settle();
                phone.Tap("Password protection");
                phone.Picture("7-password");
                phone.Type("Password", "another-password-2");
                phone.Type("Confirm password", "another-password-2");
                phone.Tap("Apply");
                await phone.Until(() => phone.Shows("Password changed"));
                Assert.Empty(finger.Kept);
                Assert.True(Databases.Opens(file, "another-password-2"));
                Assert.False(Databases.Opens(file, "test-password-1"));
            }, finger: finger);
        }

        [Fact]
        public async Task TheFingerprintIsAskedForWhenSomebodyIsThereToGiveIt()
        {
            long id = Fill();
            NoteStore.SetPassword("test-password-1");
            string file = NoteStore.ActiveDbFile;
            NoteStore.Close();
            Remember(id);
            var finger = new TestFinger();
            finger.Kept[file] = "test-password-1";
            await Phone.Run(Folder, async phone =>
            {
                await phone.Until(() => phone.App.Note.Current != null);
                Assert.Equal(1, finger.Asked);
                // The screen goes dark: first the broadcast, then the window goes.
                phone.App.ScreenLocked();
                phone.Settle();
                phone.App.Left();
                phone.Settle();
                Assert.Equal(1, finger.Asked);
                Assert.False(NoteStore.IsOpen);
                phone.App.Returned();
                await phone.Until(() => phone.App.Note.Current != null);
                Assert.Equal(2, finger.Asked);
            }, finger: finger);
        }

        [Fact]
        public async Task TheNotesOpenEvenWhenASettingCannotBeSaved()
        {
            Fill();
            NoteStore.SetPassword("test-password-1");
            NoteStore.Close();
            await Phone.Run(Folder, async phone =>
            {
                // A folder of that name stops the file on every system. A lock only does on Windows.
                File.Delete(Path.Combine(Folder, "settings.json"));
                Directory.CreateDirectory(Path.Combine(Folder, "settings.json"));
                phone.Find("Password").Focus();
                phone.Keys("test-password-1");
                phone.Tap("Unlock");
                await phone.Until(() => NoteStore.IsOpen && phone.App.Front == null, 5);
                Assert.Contains(phone.Host.Problems, p => p is IOException or UnauthorizedAccessException);
            });
        }

        [Fact]
        public async Task WhatGoesWrongAfterTheWorkIsNotLost()
        {
            Fill();
            await Phone.Run(Folder, async phone =>
            {
                var work = phone.App.Work(() => { }, () => throw new InvalidOperationException("afterwards"), _ => Assert.Fail("The work itself went well."));
                await phone.Until(() => work.IsCompleted);
                Assert.Null(phone.App.Front);
                Assert.Equal("afterwards", Assert.Single(phone.Host.Problems).Message);
                Assert.True(phone.Shows("afterwards"));
            });
        }

        private sealed class Screen : Avalonia.Controls.Decorator
        {
            private bool _off;
            internal bool IsOff { set { _off = value; InvalidateMeasure(); } }
            protected override Size MeasureOverride(Size available)
            {
                Child?.Measure(_off ? available.WithWidth(0.4) : available);
                return available;
            }
        }

        // With the screen off, Android leaves the app a surface one pixel wide to measure for, and still
        // places it on the whole screen. The right width comes back with the screen.
        [Fact]
        public async Task TheUnlockPageIsWholeAfterTheScreenWasOff()
        {
            Fill();
            NoteStore.SetPassword("test-password-1");
            NoteStore.Close();
            await Phone.Run(Folder, async phone =>
            {
                Rect Place(string name) => new(phone.Middle(phone.Find(name)), phone.Find(name).Bounds.Size);
                var screen = new Screen();
                phone.Window.Content = screen;
                screen.Child = phone.App;
                phone.Settle();
                const string other = "Use another database";
                var expected = Place(other);
                Assert.True(expected.Width > 100);
                phone.Find("Password").Focus();
                phone.Keys("test-password-1");
                phone.Tap("Unlock");
                await phone.Until(() => NoteStore.IsOpen && phone.App.Front is not UnlockPage);

                phone.App.ScreenLocked();
                screen.IsOff = true;
                phone.Settle();
                screen.IsOff = false;
                phone.Settle();
                Assert.Equal(expected, Place(other));
            });
        }

        [Fact]
        public async Task AFingerThePhoneTurnsDownLeavesThePasswordField()
        {
            long id = Fill();
            NoteStore.SetPassword("test-password-1");
            string file = NoteStore.ActiveDbFile;
            NoteStore.Close();
            Remember(id);
            var finger = new TestFinger { Refuses = true };
            finger.Kept[file] = "test-password-1";
            await Phone.Run(Folder, async phone =>
            {
                Assert.False(NoteStore.IsOpen);
                phone.Picture("6b-fingerprint");
                phone.Type("Password", "test-password-1");
                phone.Tap("Unlock");
                await phone.Until(() => phone.App.Note.Current != null);
                phone.App.Show(new SettingsPage(phone.App));
                phone.Picture("5d-fingerprint");
            }, finger: finger);
        }

        [Theory]
        [InlineData(true)]    // the phone gave the password up
        [InlineData(false)]   // the password was changed on another device
        public async Task AFingerprintThatNoLongerWorksIsNotOfferedAgain(bool drops)
        {
            Remember(Fill());
            NoteStore.SetPassword("test-password-1");
            string file = NoteStore.ActiveDbFile;
            NoteStore.Close();
            var finger = new TestFinger { Drops = drops };
            finger.Kept[file] = "another-password";
            await Phone.Run(Folder, async phone =>
            {
                await phone.Until(() => !finger.Holds(file) && phone.Texts().Any(t => t.StartsWith(drops ? "The fingerprints on this phone" : "Wrong password")));
                phone.Settle();
                Assert.DoesNotContain("Use fingerprint", phone.Texts());
                phone.Type("Password", "test-password-1");
                phone.Tap("Unlock");
                await phone.Until(() => phone.App.Note.Current != null);
            }, finger: finger);
        }

        [Fact]
        public async Task TheFirstRunMakesADatabase()
        {
            NoteStore.Close();
            foreach (string file in Directory.GetFiles(Folder)) File.Delete(file);
            await Phone.Run(Folder, async phone =>
            {
                phone.Picture("8-welcome");
                phone.Tap("Start a new database");
                phone.Picture("8b-new-database");
                phone.Type("Password (optional)", "test-password-1");
                phone.Type("Confirm password", "test-password-1");
                phone.Tap("Create");
                await phone.Until(() => NoteStore.IsOpen && phone.App.Front == null);
                Assert.True(NoteStore.HasPassword);
                Assert.True(NoteStore.IsEncrypted());
                var first = Assert.Single(NoteStore.List<NoteRecord>());
                Assert.Equal(first.Id, phone.App.Note.Current?.Id);
                Assert.False(phone.App.IsPanelOpen);
                phone.Picture("8c-first-note");

                phone.App.OpenPanel();
                phone.Tap("New note");
                phone.Keys("Second");
                phone.App.Left();
                Assert.Equal(["", "Second"], NoteStore.List<NoteRecord>().Select(n => n.Title).Order());
            });
        }

        /// <summary>The list is measured while the panel is still beside the screen, and the slide alone doesn't measure it again.</summary>
        [Fact]
        public async Task ThePanelSlidesInWithAllOfItsNotes()
        {
            long id = Add("Note 0", Notes.From("<P>text</P>"));
            for (int i = 1; i < 4; i++) Add("Note " + i, Notes.From("<P>text</P>"));
            Remember(id);
            await Phone.Run(Folder, async phone =>
            {
                AppView.Moves = true;
                async Task Slides(Action how)
                {
                    how();
                    for (int i = 0; i < 25; i++) { await Task.Delay(20); Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                }
                int Rows() => phone.App.Side.GetVisualDescendants().OfType<VirtualizingStackPanel>().SelectMany(p => p.Children).Count(row => row.IsVisible);

                await Slides(phone.App.OpenPanel);
                Assert.Equal(4, Rows());
                await Slides(() => phone.App.ClosePanel());
                for (int i = 4; i < 7; i++) Add("Note " + i, Notes.From("<P>text</P>"));   // as when some arrive
                phone.App.Side.Refresh();
                await Slides(phone.App.OpenPanel);
                Assert.Equal(7, Rows());
            });
        }

        [Fact]
        public async Task AnEmptyDatabaseOpensOnOneUntitledNote()
        {
            for (int i = 0; i < 2; i++)
                await Phone.Run(Folder, phone =>
                {
                    Assert.Equal(Assert.Single(NoteStore.List<NoteRecord>()).Id, phone.App.Note.Current?.Id);
                    Assert.Equal("", phone.App.Note.Current!.Title);
                    Assert.False(phone.App.IsPanelOpen);
                });
        }

        [Theory]
        [InlineData(false, "Black")]
        [InlineData(false, "TrashPolka")]
        [InlineData(true, "Black")]
        public async Task TheLogoFadesIntoTheFirstNoteOrGoesAtATouch(bool touched, string theme)
        {
            NoteStore.Close();
            foreach (string file in Directory.GetFiles(Folder)) File.Delete(file);
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["Theme"] = theme };
            await Phone.Run(Folder, async phone =>
            {
                AppView.Moves = true;
                phone.Tap("Start a new database");
                phone.Tap("Create");
                await phone.Until(() => phone.App.Note.Current != null);
                Assert.True(phone.App.Note.ShowsLogo);
                phone.Picture("8d-logo-" + theme);
                if (touched) phone.Tap(phone.Middle(phone.App.Note));
                else
                {
                    await Task.Delay(1250);
                    phone.Picture("8e-fading-" + theme);
                    await phone.Until(() => !phone.App.Note.ShowsLogo, 5);
                    phone.Picture("8f-note-" + theme);
                }
                Assert.False(phone.App.Note.ShowsLogo);
                Assert.Equal(1, phone.App.Note.Surface!.FindAncestorOfType<ScrollViewer>()!.Opacity);
                Assert.Equal("", Assert.Single(NoteStore.List<NoteRecord>()).Title);
            });
        }

        [Fact]
        public async Task ADatabaseWithNotesGetsNoneOfItsOwn()
        {
            Fill();   // and none of them was open before
            await Phone.Run(Folder, phone =>
            {
                Assert.Null(phone.App.Note.Current);
                Assert.True(phone.App.IsPanelOpen);
                Assert.Equal(6, NoteStore.List<NoteRecord>().Count);
            });
        }

        [Fact]
        public async Task OnATabletThePanelStaysBesideTheNote()
        {
            long id = Fill();
            Remember(id);
            await Phone.Run(Folder, phone =>
            {
                Assert.True(phone.App.IsWide);
                Assert.True(phone.App.IsPanelOpen);
                phone.Picture("9-tablet");
                var row = NoteStore.List<NoteRecord>().Single(n => n.Title == "After-hours contacts");
                phone.Tap($"After-hours contacts, Edited {SidePanel.Date(row)}");
                Assert.True(phone.App.IsPanelOpen);
                phone.Tap("Collapse sidebar");
                Assert.False(phone.App.IsPanelOpen);
                Assert.True(phone.App.Note.Bounds.Width > 1200);
            }, width: 1280, height: 800);
        }

        [Fact]
        public async Task SearchFindsAndTheOpenNoteCanBeSearchedToo()
        {
            long id = Fill();
            Remember(id);
            await Phone.Run(Folder, phone =>
            {
                phone.App.OpenPanel();
                phone.App.Side.Find("tag:Urgent");
                phone.Settle();
                Assert.Equal("1 note", phone.App.Side.Count);
                phone.App.Side.Find("");
                phone.App.ClosePanel();
                phone.App.Note.OpenFind();
                phone.Settle();
                phone.App.Note.Find!.Look("imaging");
                Assert.Equal("1 of 2", phone.App.Note.Find.Count);
                phone.Picture("10-find");
            });
        }

        // The database may be in the hands of another thread by then, which is about to give it a password.
        [Theory]
        [InlineData("")]
        [InlineData("tag:Urgent")]
        public async Task TheListIsNotReadAgainByItselfAfterItWasPutAway(string search)
        {
            Remember(Fill());
            await Phone.Run(Folder, async phone =>
            {
                phone.App.OpenPanel();
                phone.App.Side.Find(search);
                Assert.NotEqual("", phone.App.Side.Count);
                Assert.True(phone.App.PutAway());
                for (int i = 0; i < 25; i++) { await Task.Delay(20); phone.Settle(); }
                Assert.Equal("", phone.App.Side.Count);
            });
        }

        [Fact]
        public async Task TypingInTheSearchBoxSearchesAMomentLater()
        {
            Remember(Fill());
            await Phone.Run(Folder, async phone =>
            {
                phone.App.OpenPanel();
                phone.Type("Search all notes", "tag:Urgent");
                await phone.Until(() => phone.App.Side.Count == "1 note", 5);
            });
        }

        [Fact]
        public async Task ANoteWrittenInARightToLeftAppStartsOnTheRight()
        {
            Remember(Fill());
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["Theme"] = "Dark", ["Locale"] = "HeIL" };
            await Phone.Run(Folder, phone =>
            {
                var note = phone.App.Note;
                phone.Picture("12-english-note");
                Assert.InRange(note.Surface!.CaretRect(default).X, 0, 60);
                phone.App.OpenPanel();
                phone.Settle();
                phone.Tap("הערה חדשה");
                note.Surface!.Focus();
                phone.Keys("רשימת קניות");
                phone.Settle();
                Assert.InRange(note.Surface.CaretRect(default).X, 352, 412);
                phone.Picture("12-hebrew-note");
                Assert.Empty(phone.Host.Problems);
            });
        }

        // Like every line of the note, and never under the button that brings the panel out.
        [Theory]
        [InlineData("EnUS")]
        [InlineData("HeIL")]
        public async Task TheTitleReadsTheWayOfItsFirstLetter(string language)
        {
            Remember(Fill());
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["Theme"] = "Dark", ["Locale"] = language };
            await Phone.Run(Folder, phone =>
            {
                var title = phone.App.Note.Title!;
                foreach (var (text, leftward) in new[] { ("Friday only", false), ("שלום", true), ("12", language == "HeIL"), ("Friday again", false) })
                {
                    title.Text = text;
                    phone.Settle();
                    var (start, end) = Ends(title, phone.Window);
                    if (text != "12") Assert.Equal(leftward, start > end);   // numbers run left to right on either side
                    if (leftward) Assert.InRange(start, 300, 412); else Assert.InRange(start, 0, 112);
                }
                foreach (string text in new[] { string.Concat(Enumerable.Repeat("Friday only ", 8)), string.Concat(Enumerable.Repeat("שלום עולם ", 8)) })
                {
                    title.Text = text;
                    phone.Settle();
                    phone.Picture("13-title-" + language + (text[0] == 'F' ? "-english" : "-hebrew"));
                    var layout = title.GetVisualDescendants().OfType<TextPresenter>().Single();
                    double left = layout.TranslatePoint(new(0, 0), phone.Window)!.Value.X, right = layout.TranslatePoint(new(layout.Bounds.Width, 0), phone.Window)!.Value.X;
                    // The button of the panel is on the panel's side.
                    if (language == "HeIL") Assert.True(Math.Max(left, right) <= 412 - 50); else Assert.True(Math.Min(left, right) >= 50);
                    // In a full line that reads right to left, the space it was wrapped at pushes the first
                    // letter out of the box by that much. It must not be cut off.
                    if (text[0] == 'F') continue;
                    bool IsPushed() => layout.TextLayout.TextLines.Max(l => l.Start + l.WidthIncludingTrailingWhitespace) > layout.Bounds.Width + 1;
                    for (int more = 1; more < 40 && !IsPushed(); more++) { title.Text = new string('ו', more) + " " + text; phone.Settle(); }
                    Assert.True(IsPushed());
                    Assert.DoesNotContain(layout.GetVisualAncestors().TakeWhile(a => a != phone.App.Note.Surface), a => a.ClipToBounds);
                }
            });
        }

        // Where the text of a box starts and ends, in the window.
        private static (double Start, double End) Ends(TextBox box, Visual window)
        {
            var presenter = box.GetVisualDescendants().OfType<TextPresenter>().Single();
            double At(int letter) => presenter.TranslatePoint(presenter.TextLayout.HitTestTextPosition(letter).TopLeft, window)!.Value.X;
            return (At(0), At(box.Text!.Length));
        }

        [Theory]
        [InlineData("TrashPolka", "#D7263D", "#FFFFFF")]
        [InlineData("Mourning", "#FFB199", "#1E1F22")]
        public async Task TheOpenNoteIsFilledInTheListAsInTheWindowsApp(string theme, string fill, string text)
        {
            Remember(Fill());
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["Theme"] = theme };
            await Phone.Run(Folder, phone =>
            {
                phone.App.OpenPanel();
                phone.Picture($"16-{theme}-open-note");
                var row = phone.App.Side.GetVisualDescendants().OfType<Tap>().Single(t => t.Background is ILinearGradientBrush { Opacity: 1 } ground && ground.GradientStops[0].Color == Color.Parse(fill)
                    && t.GetVisualDescendants().OfType<TextBlock>().Any(b => b.Text!.StartsWith("Northwind Dental -")));
                var snippet = row.GetVisualDescendants().OfType<TextBlock>().Single(b => b.Text!.StartsWith("Two offices"));
                Assert.Equal(Color.Parse(text), ((ISolidColorBrush)snippet.Foreground!).Color);
            }, SmallWidth, SmallHeight);
        }

        // The size of a Redmi 6, the smallest phone this is tried on.
        private const double SmallWidth = 360, SmallHeight = 720;

        [Theory]
        [InlineData("Black")]
        [InlineData("TrashPolka")]   // the last in the list
        public async Task TheColorsOfAThemeStandBelowEachOtherAndAllShow(string theme)
        {
            Remember(Fill());
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["Theme"] = theme };
            await Phone.Run(Folder, phone =>
            {
                Dialogs.Theme(phone.App);
                phone.Picture($"14-{theme}-colors");
                var places = Palette.Accents.Select(a => phone.Middle(phone.Find(a == phone.App.Kit.P.Accent ? phone.App.Kit.Chosen(a) : a))).ToList();
                Assert.All(places, p => Assert.Equal(places[0].X, p.X, 1));
                Assert.All(places, p => Assert.InRange(p.Y, 24, SmallHeight - 24));
                for (int i = 1; i < places.Count; i++) Assert.True(places[i].Y - places[i - 1].Y >= 40, "too close for a finger");
                phone.Tap("Teal");
                Assert.Equal("Teal", phone.App.Kit.P.Accent);
                Assert.Equal(theme, phone.App.Kit.P.Theme);
            }, SmallWidth, SmallHeight);
        }

        [Fact]
        public async Task TheNameOfTheAppFitsTheSmallestPanel()
        {
            Remember(Fill());
            await Phone.Run(Folder, phone =>
            {
                phone.App.OpenPanel();
                phone.Picture("14-small-panel");
                var end = phone.App.Side.GetVisualDescendants().OfType<TextBlock>().First(t => t.Inlines?.OfType<Avalonia.Controls.Documents.Run>().Any(r => r.Text == "Notes") == true && t.IsEffectivelyVisible);
                double right = end.TranslatePoint(new(end.Bounds.Width, 0), phone.Window)!.Value.X;
                var button = phone.Find("About KillerNotes");
                Assert.True(right <= button.TranslatePoint(new(button.Bounds.Width, 0), phone.Window)!.Value.X + 0.5, $"it ends at {right}");
            }, SmallWidth, SmallHeight);
        }

        [Fact]
        public async Task TrashPolkaHasItsInkAndOtherThemesHaveNone()
        {
            Remember(Fill());
            // The film grain has tests of its own (ColorTests.cs) and would be counted here too.
            var settings = new Settings(Path.Combine(Folder, "settings.json")) { ["Theme"] = "Dark", ["FilmGrain"] = "0" };
            await Phone.Run(Folder, async phone =>
            {
                // A strip below the last line of the note, where nothing but the page is.
                int Colors() => phone.ColorsIn(new(20, 600, 300, 80));
                Assert.Equal(1, Colors());
                phone.App.Settings["Theme"] = "TrashPolka";
                phone.App.Restyle();
                await phone.Until(() => Colors() > 20);
                phone.Picture("15-ink-note");
                phone.App.OpenPanel();
                phone.Picture("15-ink-panel");
                phone.App.ClosePanel();
                phone.App.Show(new AboutPage(phone.App));
                phone.Picture("15-ink-page");
                phone.App.CloseAll();
                phone.App.Settings["Theme"] = "Dark";
                phone.App.Restyle();
                await phone.Until(() => Colors() == 1);
            }, SmallWidth, SmallHeight);
        }

        [Theory]
        [InlineData("Dark", "EnUS")]
        [InlineData("Light", "EnUS")]
        [InlineData("TrashPolka", "De")]
        [InlineData("98SE", "JaJP")]
        [InlineData("Blood", "HeIL")]
        public async Task EveryPageIsDrawnInOtherThemesAndLanguages(string theme, string language)
        {
            long id = Fill();
            Remember(id);
            var settings = new Settings(Path.Combine(Folder, "settings.json")) { ["Theme"] = theme, ["Locale"] = language };
            await Phone.Run(Folder, phone =>
            {
                phone.App.OpenPanel();
                phone.Picture($"11-{theme}-panel");
                phone.App.Show(new SettingsPage(phone.App));
                phone.Picture($"11-{theme}-settings");
                phone.App.CloseAll();
                phone.App.Show(new DatabasesPage(phone.App));
                phone.Picture($"11-{theme}-databases");
                phone.App.CloseAll();
                phone.App.Show(new AboutPage(phone.App));
                phone.Picture($"11-{theme}-about");
                phone.App.CloseAll();
                Dialogs.Theme(phone.App);
                phone.Picture($"11-{theme}-themes");
                Assert.Empty(phone.Host.Problems);
            });
        }
    }
}
