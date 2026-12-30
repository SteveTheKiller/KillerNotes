using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerFamily.Sync;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>
    /// Somebody turns sync on and off on the phone, and a second device comes in or lets it in. Everything on the phone is done
    /// with a finger, and the two meet in a real folder.
    /// </summary>
    public sealed partial class SyncPageTests : WithDatabase
    {
        private const int BySelf = 20;   // seconds
        private const string Pc = "Kitchen-PC";

        public override void Dispose()
        {
            EngineHost.SyncMeans = null;
            base.Dispose();
        }

        private static long Add(string title, string text) => Add(title, Notes.From($"<P>{text}</P>"));
        private static IEnumerable<string> Everything() => NoteStore.List<NoteRecord>().Select(n => n.Title + ": " + NoteStore.LoadPlain(n.Id).Trim()).OrderBy(t => t, StringComparer.Ordinal);

        /// <summary>The phone's database doesn't sync yet, and there is a way to sync it.</summary>
        private Task Run(Func<Phone, SecondDevice, Task> test, double width = 360, double height = 720)
        {
            if (NoteStore.List<NoteRecord>() is [var first, ..]) new Settings(Path.Combine(Folder, "settings.json"))["LastNote"] = NoteStore.ActiveDbFile + "|" + first.Id;
            SyncingPage.Beat = TimeSpan.FromSeconds(0.2);
            return Phone.Run(Folder, async phone =>
            {
                using var second = new SecondDevice();
                second.Desk.Device = Pc;
                EngineHost.SyncMeans = second.Here;
                phone.App.Sync.Made = SecondDevice.Fast;
                phone.App.StartSync();
                await phone.Until(() => phone.App.Sync.Host?.IsOff == true);
                await test(phone, second);
                Assert.Empty(phone.Host.Problems);
                Assert.Null(phone.App.Sync.Problem);
            }, width, height);
        }

        private static void Open(Phone phone)
        {
            phone.App.OpenPanel();
            phone.Settle();
            phone.Tap("App Settings");
            phone.Tap("Sync is off.");
        }

        /// <summary>Waits for a page by its heading. Nothing on it may be a key that has no text.</summary>
        private static async Task See(Phone phone, string text)
        {
            // The settings behind it say how it stands too, and a page that's busy has nothing that works.
            await phone.Until(() => Page(phone)?.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.IsEffectivelyEnabled && t.Text?.Contains(text, StringComparison.Ordinal) == true) == true
                && !phone.Shows("One moment"), BySelf);
            Assert.DoesNotContain(phone.Texts(), t => t.Contains("Sync_", StringComparison.Ordinal) || t.Contains("{0}", StringComparison.Ordinal));
        }
        private static SyncingPage? Page(Phone phone) => phone.App.GetVisualDescendants().OfType<SyncingPage>().SingleOrDefault();

        [GeneratedRegex("^([0-9A-Z]{4}-){6}[0-9A-Z]{4}$")]
        private static partial Regex AnyCode();
        private static string Code(Phone phone) => Assert.Single(phone.Texts(), t => AnyCode().IsMatch(t));

        private static async Task TurnOn(Phone phone)
        {
            Open(phone);
            await See(phone, "The same on all your devices");
            phone.Tap("Turn on");
            await See(phone, "Works once, until");
        }

        /// <summary>The PC comes in with the code that the phone shows, and somebody says yes on the phone.</summary>
        private static async Task LetIn(Phone phone, SecondDevice second)
        {
            await second.Desk.Enter(Code(phone));
            Assert.Equal(SyncPage.Card, second.Desk.Page);
            Assert.Equal("Pixel 8a", second.Desk.Card!.Device);
            await second.Desk.Join();
            await See(phone, "Add " + Pc + "?");
            phone.Tap("Add");
        }

        private static async Task SaveCode(Phone phone)
        {
            await See(phone, "Save your recovery code");
            phone.Tap("I've saved it");
            await See(phone, "Up to date.");
        }

        /// <summary>The lines under a heading have no periods, so each one is a point of its own, as in the sync window on a computer.
        /// Without that a line that wraps runs into the next one.</summary>
        [Fact]
        public Task EachLineUnderAHeadingIsAPointOfItsOwn()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                Open(phone);
                await See(phone, "The same on all your devices");
                string[] says = phone.App.Kit.W["Sync_OffText"].Split('\n');
                Assert.Equal(3, says.Length);
                var points = Page(phone)!.GetVisualDescendants().OfType<TextBlock>().Where(t => says.Contains(t.Text)).ToArray();
                Assert.Equal(says, points.Select(t => t.Text));
                var dots = Page(phone)!.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text == "\u2022").ToArray();
                Assert.Equal(3, dots.Length);
                foreach (var (dot, point) in dots.Zip(points))
                {
                    var (a, b) = (dot.TranslatePoint(default, phone.App)!.Value, point.TranslatePoint(default, phone.App)!.Value);
                    Assert.True(Math.Abs(a.Y - b.Y) < 0.5 && a.X + dot.Bounds.Width <= b.X, $"The dot is at {a} and its line at {b}.");
                }
                phone.Picture("sync-points");
            });
        }

        /// <summary>As long as nobody turns it on, the app looks for no way to anywhere, also not in the background. The answers on
        /// Google Play say so.</summary>
        [Fact]
        public Task NothingLeavesThePhoneBeforeSomebodyTurnsItOn()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                Open(phone);
                await See(phone, "The same on all your devices");
                phone.App.CloseAll();
                Add("School", "two");
                phone.App.Left();
                await Check(phone);
                phone.App.Returned();
                phone.Gone();
                await Check(phone);
                phone.Back();
                await phone.Until(() => NoteStore.IsOpen && phone.App.Sync.Host?.IsOff == true);
                await Task.Delay(500);
                phone.Settle();
                Assert.Equal(0, second.Asked);
                Assert.Null(Sign(phone));

                await TurnOn(phone);   // and then it does
                Assert.NotEqual(0, second.Asked);
            });
        }

        /// <summary>The page to keep is written into the file that somebody picks and nowhere else, and it doesn't count as "I've saved it".</summary>
        [Fact]
        public Task TheRecoveryCodeGoesIntoAFile()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                await TurnOn(phone);
                await LetIn(phone, second);
                await See(phone, "Save your recovery code");
                string code = Code(phone);

                phone.Tap("Save");   // and nobody picks a place
                Assert.False(phone.Shows("Saved."));
                var file = new MemoryStream();
                string name = "";
                phone.Host.Picks = n => { name = n; return file; };
                phone.Tap("Save");
                await See(phone, "Saved.");
                Assert.Equal("KillerNotes, Sync recovery code.html", name);
                string page = System.Text.Encoding.UTF8.GetString(file.ToArray());
                foreach (string part in new[] { "lang=\"en-US\"", ">Sync recovery code<", "KillerNotes, notes, ", ">" + code + "<", "Keep this page like a house key." }) Assert.Contains(part, page);
                Assert.True(phone.Shows("Save your recovery code"));
                Assert.DoesNotContain(Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories), f => Path.GetExtension(f) == ".html");

                phone.Host.Picks = _ => throw new IOException("The disk is full.");
                phone.Tap("Save");
                await See(phone, "That didn't work. The disk is full.");
                phone.Host.Problems.Clear();
                phone.Tap("Not now");
                await See(phone, "The recovery code isn't saved yet.");
            });
        }

        [Fact]
        public Task FromTheSettingsToASecondDeviceAndTheRecoveryCode()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                await TurnOn(phone);
                Assert.True(phone.Host.IsAwake);   // a phone that turns itself off would lock, and the code would be gone
                phone.Picture("sync-invite");
                Assert.Single(Page(phone)!.GetVisualDescendants().OfType<Image>(), i => i.Width == 53);   // the app's icon in the code
                await LetIn(phone, second);
                await See(phone, Pc + " was added.");
                phone.Picture("sync-code");
                Assert.Matches(AnyCode(), Code(phone));
                Assert.False(phone.Host.IsAwake);
                await SaveCode(phone);
                await phone.Until(() => phone.Shows("Pixel 8a") && phone.Shows(Pc) && phone.Shows("This device"), BySelf);
                await phone.Until(() => second.Notes.SequenceEqual(["Rack: one"]), BySelf);

                // What arrives is shown behind the page. It doesn't wait until somebody closes it.
                second.Add("From the PC", "two");
                second.Write(OtherDevice.NameOf(phone.App.Note.Current!.Id), "Rack", "one more");
                await phone.Until(() => Everything().SequenceEqual(["From the PC: two", "Rack: one more"]), BySelf);
                Assert.True(phone.App.Back());   // the page
                Assert.IsType<SettingsPage>(phone.App.Front);
                await phone.Until(() => phone.Shows("Up to date."), BySelf);
                second.Pull(isOut: true);
                phone.App.Sync.Hurry();
                await phone.Until(() => phone.Shows("The sync folder can't be reached."), BySelf);   // the settings say it while they're open
                second.Pull(isOut: false);
            });
        }

        /// <summary>Both devices have the note, and both have been there. Until then lines come in above the devices, and a test taps where something was.</summary>
        private static Task Settled(Phone phone, SecondDevice second) =>
            phone.Until(() => phone.Shows(Pc) && second.Notes.Count == 1 && !phone.Shows("Not synced yet.") && phone.Texts().Count(t => t.StartsWith("Last synced: ", StringComparison.Ordinal)) == 2, BySelf);

        /// <summary>How it stands can change while a finger is on the screen. The finger still gets what it came down on.</summary>
        [Fact]
        public Task WhatAFingerIsOnStaysUntilItIsUp()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                await TurnOn(phone);
                await LetIn(phone, second);
                await SaveCode(phone);
                await Settled(phone, second);
                var at =phone.Reach(phone.Find("Remove, " + Pc));
                var finger = phone.Window.TouchBegin(at);
                second.Pull(isOut: true);
                phone.App.Sync.Hurry();
                await phone.Until(() => phone.Shows("The sync folder can't be reached."), BySelf);   // the settings behind it say so
                phone.Window.TouchEnd(finger, at);
                await See(phone, "Lock out " + Pc + "?");
                Assert.True(phone.App.Back());
                await See(phone, "Devices");

                // One that moves away gets nothing, and what it held back is shown.
                finger = phone.Window.TouchBegin(phone.Reach(phone.Find("Remove, " + Pc)));
                second.Pull(isOut: false);
                phone.App.Sync.Hurry();
                await phone.Until(() => phone.Shows("Up to date."), BySelf);
                Assert.True(phone.Shows("The sync folder can't be reached."));
                phone.Window.TouchEnd(finger, new(5, 5));
                phone.Settle();
                Assert.False(phone.Shows("The sync folder can't be reached."));
                Assert.True(phone.Shows("Devices"));
            });
        }

        /// <summary>
        /// The time and the last sign of a sentence stand where somebody reads them. An Arabic or Hebrew text goes from right to left,
        /// and a time or a name with English letters in it from left to right.
        /// </summary>
        [Theory]
        [InlineData("HeIL", "en-US")]
        [InlineData("HeIL", "de-DE")]
        [InlineData("Ar", "en-US")]
        [InlineData("EnUS", "en-US")]
        public Task TimesAndLastSignsStandInOrder(string language, string region)
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                second.Desk.Device = "Laptop (2)";
                await TurnOn(phone);
                await second.Desk.Enter(Code(phone));
                await second.Desk.Join();
                await See(phone, "Add Laptop (2)?");
                phone.Tap("Add");
                await SaveCode(phone);
                await phone.Until(() => phone.Texts().Count(t => t.StartsWith("Last synced: ", StringComparison.Ordinal)) == 2, BySelf);
                var before = CultureInfo.CurrentCulture;
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(region);
                try
                {
                    bool turned = language != "EnUS";
                    phone.App.CloseAll();
                    phone.App.Settings["Locale"] = language;
                    phone.App.Restyle();
                    phone.App.OpenPanel();
                    phone.Settle();
                    phone.Picture($"sync-order-{language}-{region}-list");
                    Assert.True(Left(phone.App.Side, t => Clock().IsMatch(t), "20") < Left(phone.App.Side, t => Clock().IsMatch(t), ":"), "the note's time in the list");
                    phone.App.CloseAll();
                    SyncingPage.Show(phone.App);
                    phone.Settle();
                    await phone.Until(() => phone.Shows("Laptop (2)"), BySelf);
                    phone.Picture($"sync-order-{language}-{region}");
                    bool Last(string t) => Year().IsMatch(t);
                    Assert.True(Left(Page(phone)!, Last, "20") < Left(Page(phone)!, Last, region == "en-US" ? "M" : ":"), "the time comes after the date");
                    phone.Tap(phone.App.Kit.W["Sync_RemoveDevice"] + ", Laptop (2)");
                    phone.Settle();
                    phone.Picture($"sync-order-{language}-{region}-lock");
                    bool Asks(string t) => t.Contains("Laptop (2)", StringComparison.Ordinal);
                    string sign = language == "Ar" ? "؟" : "?";
                    double name = Left(Page(phone)!, Asks, "L"), end = Left(Page(phone)!, Asks, sign);
                    Assert.True(turned ? end <= name : end > name, $"the question mark is at {end} and the name at {name}");
                }
                finally { CultureInfo.CurrentCulture = before; }
            });

            static double Left(Visual inside, Func<string, bool> which, string part)
            {
                var text = inside.GetVisualDescendants().OfType<TextBlock>().First(t => t.IsEffectivelyVisible && t.Text != null && which(t.Text));
                return text.TextLayout.HitTestTextPosition(text.Text!.LastIndexOf(part, StringComparison.Ordinal)).X;
            }
        }
        [GeneratedRegex("20[0-9]{2}-[0-9]{2}-[0-9]{2} [0-9]{2}:[0-9]{2}")]
        private static partial Regex Clock();
        [GeneratedRegex("20[0-9]{2}.* .*[0-9]{1,2}:[0-9]{2}")]
        private static partial Regex Year();

        [Fact]
        public Task ADeviceIsLockedOutAndSyncIsTurnedOff()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                await TurnOn(phone);
                await LetIn(phone, second);
                await SaveCode(phone);
                await Settled(phone, second);
                phone.Tap("Remove, " + Pc);
                await See(phone, "Lock out " + Pc + "?");
                Assert.True(phone.App.Back());   // not this time
                await See(phone, "Devices");
                phone.Tap("Remove, " + Pc);
                phone.Tap("Lock out");
                await See(phone, "Devices");
                await phone.Until(() => !phone.Shows(Pc), BySelf);
                Assert.Equal(["Pixel 8a"], phone.App.Sync.Loop!.Status!.Devices.Select(d => d.Name));

                phone.Tap("Turn off");
                await See(phone, "Turn off sync here?");
                Assert.False(phone.Shows("With the recovery code, it's deleted right away"));
                phone.Tap("Turn off");
                await See(phone, "The same on all your devices");
                Assert.Equal(["Rack: one"], Everything());
                Assert.Null(phone.App.Sync.Loop);
            });
        }

        [Fact]
        public Task AnotherDevicesCodeIsTypedAndTheNotesOfBothAreJoined()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                second.Add("From the PC", "two");
                await second.Desk.TurnOn();
                await phone.Until(() => second.Desk.Invitation != null, BySelf);

                Open(phone);
                phone.Tap("Enter a code");
                phone.Type("Code", "not a code");
                phone.Tap("Next");
                await See(phone, "That isn't a complete code.");
                // As the camera or a message gives it.
                phone.Type("Code", second.Desk.LinkOf(second.Desk.Invitation!.Code));
                phone.Tap("Next");
                await See(phone, "Join " + Pc + "?");
                Assert.True(phone.Shows("Pocket, notes: "));

                // The phone's own database has no password, and gets one here without losing the way.
                phone.Tap("Set a password");
                phone.Type("Password", "kitchen sink");
                phone.Type("Confirm password", "kitchen sink");
                phone.Tap("Encrypt");
                await phone.Until(() => NoteStore.HasPassword && phone.App.Front is SyncingPage, BySelf);
                await See(phone, "Join " + Pc + "?");
                Assert.False(phone.Shows("no password"));

                phone.Tap("Join");
                await See(phone, "Waiting for a yes on the other device.");
                await phone.Until(() => Poll(second.Desk) && second.Desk.Page == SyncPage.Guest, BySelf);
                Assert.Equal("Pixel 8a", second.Desk.Guest);
                await second.Desk.LetIn();

                await See(phone, "Join them?");
                await phone.Until(() => phone.Shows("Only here: 1") && phone.Shows("Only on the others: 1"), BySelf);
                Assert.Equal(["Rack: one"], Everything());
                Assert.Empty(SyncBackup.Of(NoteStore.ActiveDbFile));
                phone.Tap("Join them");
                await See(phone, "Up to date.");
                await phone.Until(() => Everything().SequenceEqual(["From the PC: two", "Rack: one"]) && second.Notes.SequenceEqual(["From the PC: two", "Rack: one"]), BySelf);

                // What was here before is in the app, and in the list for restoring without a folder of its own.
                string backup = Path.GetFileName(Assert.Single(SyncBackup.Of(NoteStore.ActiveDbFile)));
                phone.Tap("Backups");
                phone.Tap("Restore as new database");
                await phone.Until(() => phone.Shows(backup), BySelf);
                phone.Tap(backup);
                await phone.Until(() => Databases.All().Count == 2, BySelf);
                Assert.True(Databases.Opens(Databases.All().Single(d => !d.IsActive).File, "kitchen sink"));
            });
        }

        /// <summary>All of the words are on the screen, and not above or below what's scrolled.</summary>
        private static bool InSight(Phone phone, string text)
        {
            phone.Settle();
            var words = Page(phone)!.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible && t.Text?.StartsWith(text, StringComparison.Ordinal) == true);
            var around = words.FindAncestorOfType<ScrollViewer>()!;
            return new Rect(around.Bounds.Size).Contains(new Rect(words.Bounds.Size).TransformToAABB(words.TransformToVisual(around)!.Value));
        }

        /// <summary>On a phone on its side the button is so far down that the top is off the screen, and with it what the tap came to.</summary>
        [Fact]
        public Task WhatATapCameToIsInSight()
        {
            Add("Rack", "one");
            return Run(async (phone, _) =>
            {
                Open(phone);
                phone.Tap("Enter a code");
                await See(phone, "To get a code, choose \"Add a device\" on another device");
                Assert.True(InSight(phone, "Enter a code"), "a new page begins at its top");
                phone.Type("Code", "3KF7-77");
                foreach (int time in Enumerable.Range(1, 2))
                {
                    phone.Tap("Next");
                    await See(phone, "That isn't a complete code.");
                    Assert.True(InSight(phone, "That isn't a complete code."), "after tap " + time);
                }
            }, 780, 360);
        }

        /// <summary>It opens with an empty note, and that's nothing to ask about.</summary>
        [Fact]
        public Task ANewNotepadJoinsWithoutAQuestion() => Run(async (phone, second) =>
        {
            Assert.Equal("", Assert.Single(NoteStore.List<NoteRecord>()).Title);
            second.Add("From the PC", "two");
            await second.Desk.TurnOn();
            await phone.Until(() => second.Desk.Invitation != null, BySelf);
            Open(phone);
            phone.Tap("Enter a code");
            phone.Type("Code", second.Desk.Invitation!.Code.ToString());
            phone.Tap("Next");
            await See(phone, "Join " + Pc + "?");
            phone.Tap("Join");
            await phone.Until(() => Poll(second.Desk) && second.Desk.Page == SyncPage.Guest, BySelf);
            await second.Desk.LetIn();
            await See(phone, "Up to date.");
            await phone.Until(() => Everything().SequenceEqual([": ", "From the PC: two"]), BySelf);
            Assert.False(phone.Shows("Join them?"));
            Assert.Equal(["From the PC: two"], second.Notes);
        });

        private static bool Poll(SyncDesk desk)
        {
            _ = desk.Tick();
            return true;
        }

        [Fact]
        public Task WhoeverIsRefusedCanTryAgain()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                await second.Desk.TurnOn();
                await phone.Until(() => second.Desk.Invitation != null, BySelf);
                Open(phone);
                phone.Tap("Enter a code");
                phone.Type("Code", second.Desk.Invitation!.Code.ToString());
                phone.Tap("Next");
                await See(phone, "Join " + Pc + "?");
                phone.Tap("Join");
                await See(phone, "Waiting for a yes on the other device.");

                // Nobody has to wait in front of it.
                Assert.True(phone.App.Back());
                await phone.Until(() => Page(phone) == null && phone.Shows("Waiting for a yes on the other device."), BySelf);   // the line in the settings
                await phone.Until(() => Poll(second.Desk) && second.Desk.Page == SyncPage.Guest, BySelf);
                phone.Tap("Waiting for a yes on the other device.");
                await See(phone, "Waiting for a yes on the other device.");
                await second.Desk.SayNo();
                await See(phone, "The other device said no.");
                Assert.True(phone.Shows("Enter a code"));
            });
        }

        [Fact]
        public Task ALockedPhoneShowsTheRecoveryCodeAgain()
        {
            Add("Rack", "one");
            NoteStore.SetPassword("kitchen sink");
            return Run(async (phone, second) =>
            {
                Assert.Null(await phone.App.Unlock("kitchen sink"));
                await phone.Until(() => phone.App.Sync.Host is { IsOpen: true, IsOff: true }, BySelf);
                await TurnOn(phone);
                phone.App.Lock();
                Assert.IsType<UnlockPage>(phone.App.Front);
                Assert.Null(Page(phone));
                Assert.False(phone.Host.IsAwake);
                Assert.Null(await phone.App.Unlock("kitchen sink"));
                await phone.Until(() => phone.App.Sync.Loop != null, BySelf);
                phone.App.OpenPanel();
                phone.Settle();
                await phone.Until(() => Sign(phone) != null, BySelf);
                phone.Tap(AutomationProperties.GetName(Sign(phone)!)!);
                await SaveCode(phone);
                Assert.True(phone.App.Back());
                Assert.Null(phone.App.Front);
            });
        }

        [Fact]
        public Task TheCodeIsCopiedAndTheNextOneNeedsNoOldOne()
        {
            Add("Rack", "one");
            return Run(async (phone, _) =>
            {
                await TurnOn(phone);
                string code = Code(phone);
                phone.Tap("Copy");
                await See(phone, "Copied.");
                Assert.Equal([code], phone.Host.Copied);
                phone.Tap("Not now");
                await SaveCode(phone);

                phone.Tap("New recovery code");
                await See(phone, "With the old code, the new one works right away");
                phone.Tap("Next");
                await See(phone, "It only counts once you say that you've saved it.");
                Assert.True(phone.App.Back());   // then the old one stays
                await See(phone, "Up to date.");
                Assert.Equal(SyncCodeState.Fine, phone.App.Sync.Loop!.Status!.Code);
            });
        }

        /// <summary>Nobody can tell whether the answer was lost or the code, so the page doesn't say anymore that it counts only later.</summary>
        [Fact]
        public Task ANewCodeMayCountWithoutAnAnswer()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                SyncProblem? refuses = null;
                second.Around = Refusing.Around(() => refuses);
                await Synced(phone, second);
                phone.Tap("New recovery code");
                await See(phone, "With the old code, the new one works right away");
                phone.Tap("Next");
                await See(phone, "It only counts once you say that you've saved it.");
                string code = Code(phone);
                refuses = SyncProblem.Unreachable;
                phone.Tap("I've saved it");
                await See(phone, "This code may already work.\nKeep it, even if you go back now.");
                Assert.False(phone.Shows("It only counts once"));
                Assert.Equal(code, Code(phone));
                phone.Picture("sync-may-count");
                refuses = null;
                phone.Tap("I've saved it");
                await See(phone, "Up to date.");
            });
        }

        [Fact]
        public Task LostKeysHaveAWayBackIn()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                await Synced(phone, second);
                phone.Gone();
                second.IsVaultClosed = true;
                phone.Back();
                await phone.Until(() => phone.App.Sync.Host?.Problem != null, BySelf);
                SyncingPage.Show(phone.App);
                await See(phone, "If the keys are lost for good, enter a code from another device or your recovery code");
                Assert.False(phone.Shows("Turn on"));
                phone.Picture("sync-keys-gone");
                phone.Tap("Enter a code");
                await See(phone, "To get a code, choose \"Add a device\" on another device");
                Assert.True(phone.App.Back());
                second.IsVaultClosed = false;
                phone.Tap("Try again");
                await See(phone, "Up to date.");
                phone.Host.Problems.Clear();
            });
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task ManyDeletionsWaitForAnAnswer(bool deletes)
        {
            foreach (int i in Enumerable.Range(10, 30)) Add("Note " + i, "one");
            return Run(async (phone, second) =>
            {
                await TurnOn(phone);
                await LetIn(phone, second);
                await SaveCode(phone);
                await phone.Until(() => second.Notes.Count == 30, BySelf);
                second.Delete(NoteStore.List<NoteRecord>().Skip(5).Select(n => OtherDevice.NameOf(n.Id)));
                await See(phone, "25 of 30 notes were deleted on " + Pc);
                Assert.Equal(30, Everything().Count());

                phone.Tap("Decide");
                await See(phone, "Delete them here too?");
                Assert.True(phone.Shows("25 of 30 notes were deleted on " + Pc));
                phone.Picture("sync-vanished");
                phone.Tap(deletes ? "Delete here too" : "Bring them back everywhere");
                await See(phone, "Up to date.");
                await phone.Until(() => Everything().Count() == (deletes ? 5 : 30) && second.Notes.Count == (deletes ? 5 : 30), BySelf);
                Assert.False(phone.Shows("25 of 30 notes were deleted on " + Pc));
            });
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task AnOlderDatabaseAsksWhichOneCounts(bool backup)
        {
            Add("Rack", "one");
            NoteStore.SetPassword("kitchen sink");
            string file = NoteStore.DbPath, old = Path.Combine(Folder, "old");
            return Run(async (phone, second) =>
            {
                Assert.Null(await phone.App.Unlock("kitchen sink"));
                await phone.Until(() => phone.App.Sync.Host is { IsOpen: true, IsOff: true }, BySelf);
                await TurnOn(phone);
                await LetIn(phone, second);
                await SaveCode(phone);
                await phone.Until(() => second.Notes.SequenceEqual(["Rack: one"]) && phone.App.Sync.Loop?.Status?.ToSend == 0, BySelf);
                phone.App.Lock();
                File.Copy(file, old);
                Assert.Null(await phone.App.Unlock("kitchen sink"));
                second.Write(OtherDevice.NameOf(NoteStore.List<NoteRecord>().Single().Id), "Rack", "one more");
                second.Add("From the PC", "two");
                Add("From the phone", "three");
                string[] all = ["From the PC: two", "From the phone: three", "Rack: one more"];
                await phone.Until(() => Everything().SequenceEqual(all) && second.Notes.SequenceEqual(all), BySelf);

                // Somebody puts the older file back.
                phone.App.Lock();
                File.Copy(old, file, overwrite: true);
                Assert.Null(await phone.App.Unlock("kitchen sink"));
                await phone.Until(() => phone.App.Sync.Loop?.Status?.Question != null, BySelf);
                phone.App.OpenPanel();
                phone.Settle();
                phone.Tap("App Settings");
                phone.Tap("This notepad is older than what was synced.\nNothing changes until you choose.");
                await See(phone, "Devices");
                Assert.False(phone.Shows("Add a device"));   // not before this is answered
                phone.Tap("Decide");
                await See(phone, "Which one counts?");
                Assert.True(phone.Shows("Only on the others: 2") && phone.Shows("Different: 1"));
                phone.Picture("sync-older");
                phone.Tap(backup ? "This backup" : "What's in sync");
                await See(phone, "Up to date.");
                string[] stays = backup ? ["Rack: one"] : all;
                await phone.Until(() => Everything().SequenceEqual(stays) && second.Notes.SequenceEqual(stays), BySelf);
                Assert.Equal(2, SyncBackup.Of(NoteStore.ActiveDbFile).Count);   // from letting the PC in, and from this answer
            });
        }

        private static Button? Sign(Phone phone) => phone.App.Side.GetVisualDescendants().OfType<Button>()
            .SingleOrDefault(b => b.IsVisible && AutomationProperties.GetName(b) is { } name && (name.StartsWith("Up to date.", StringComparison.Ordinal) || name.StartsWith("The sync folder", StringComparison.Ordinal)));

        [Fact]
        public Task TheSignBesideTheNumberOfNotesSaysHowItStands()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                var app = phone.App;
                app.OpenPanel();
                phone.Settle();
                Assert.Null(Sign(phone));
                using (var desk = new SyncDesk(app.Sync.Host!, "Pixel 8a", "https://killernotes.net/join", () => Task.FromResult<string?>(null)))
                {
                    app.Sync.Changed += desk.Look;
                    await desk.TurnOn();
                    await phone.Until(() => Sign(phone) != null, BySelf);
                    Assert.Equal("Up to date.\nThe recovery code isn't saved yet.", AutomationProperties.GetName(Sign(phone)!));
                    phone.Picture("sync-sign-asks");
                    Assert.True(await app.Sync.Loop!.SavedCode(default));
                    await phone.Until(() => AutomationProperties.GetName(Sign(phone)!) == "Up to date.", BySelf);
                    phone.Picture("sync-sign-fine");
                    app.Sync.Changed -= desk.Look;
                }
                second.Pull(isOut: true);
                app.Sync.Hurry();
                await phone.Until(() => AutomationProperties.GetName(Sign(phone)!)!.StartsWith("The sync folder can't be reached.", StringComparison.Ordinal), BySelf);
                phone.Picture("sync-sign-waits");
                second.Pull(isOut: false);
                app.Restyle();   // and it's still there in another theme or language
                phone.Settle();
                Assert.NotNull(Sign(phone));
            });
        }
    }
}
