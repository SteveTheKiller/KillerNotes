using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerFamily.Sync;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    // The phone's camera reads the code on another device's screen and opens the app with it. And what the phone says about its
    // network, because .NET can't tell there.
    public sealed partial class SyncPageTests
    {
        private static async Task<string> Link(Phone phone, SecondDevice second)
        {
            await second.Desk.TurnOn();
            await phone.Until(() => second.Desk.Invitation != null, BySelf);
            return second.Desk.LinkOf(second.Desk.Invitation!.Code);
        }

        private static async Task SaysYes(Phone phone, SecondDevice second)
        {
            await phone.Until(() => Poll(second.Desk) && second.Desk.Page == SyncPage.Guest, BySelf);
            await second.Desk.LetIn();
        }

        private static async Task ShowsNoPage(Phone phone)
        {
            await Task.Delay(300);
            phone.Settle();
            Assert.Null(Page(phone));
        }

        [Fact]
        public Task TheCameraShowsTheCardAndJoinsNothing()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                string link = await Link(phone, second);
                Assert.StartsWith("https://killernotes.net/join#", link, StringComparison.Ordinal);
                phone.App.OpenLink(link);
                await See(phone, "Join " + Pc + "?");
                await Task.Delay(300);
                phone.Settle();
                Assert.Equal(SyncPage.Invite, second.Desk.Page);
                phone.Tap("Join");
                await SaysYes(phone, second);
                await See(phone, "Join them?");
                phone.Tap("Join them");
                await See(phone, "Up to date.");
                await phone.Until(() => second.Notes.SequenceEqual(["Rack: one"]), BySelf);
            });
        }

        /// <summary>Nothing is on the phone yet, and nobody has to make a notepad first.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ANewPhoneNeedsOnlyTheCode(bool isCamera)
        {
            NoteStore.Close();
            File.Delete(Database);
            await Phone.Run(Folder, async phone =>
            {
                using var second = new SecondDevice();
                second.Desk.Device = Pc;
                EngineHost.SyncMeans = second.Here;
                phone.App.Sync.Made = SecondDevice.Fast;
                await phone.Until(() => phone.App.Front is WelcomePage);
                second.Add("From the PC", "two");
                string link = await Link(phone, second);
                if (isCamera) phone.App.OpenLink(link);
                else
                {
                    phone.App.CloseAll();
                    phone.App.Show(new WelcomePage(phone.App), canBack: false);   // it was drawn before there was anything to sync with
                    phone.Settle();
                    phone.Picture("sync-welcome");
                    phone.Tap("Sync with another device");
                    await See(phone, "Enter a code");
                    phone.Type("Code", link);
                    phone.Tap("Next");
                }
                await See(phone, "Join " + Pc + "?");
                phone.Tap("Join");
                await SaysYes(phone, second);
                await phone.Until(() => Everything().Contains("From the PC: two"), BySelf);
                Assert.Equal(["From the PC: two"], second.Notes);
                Assert.Single(Databases.All());
                Assert.Empty(phone.Host.Problems);
            }, 360, 720);
        }

        [Fact]
        public Task TheLinkWaitsForThePasswordAndForItsTime()
        {
            Add("Rack", "one");
            NoteStore.SetPassword("kitchen sink");
            return Run(async (phone, second) =>
            {
                Assert.Null(await phone.App.Unlock("kitchen sink"));
                await phone.Until(() => phone.App.Sync.Host is { IsOpen: true, IsOff: true }, BySelf);
                string link = await Link(phone, second);
                phone.App.Lock();
                phone.App.OpenLink(link);
                await ShowsNoPage(phone);
                Assert.Null(await phone.App.Unlock("kitchen sink"));
                await See(phone, "Join " + Pc + "?");

                // Nobody remembers a code from an hour ago, and it doesn't work anymore.
                phone.App.Lock();
                phone.App.OpenLink(link);
                phone.Settle();
                phone.Now += TimeSpan.FromHours(1);
                Assert.Null(await phone.App.Unlock("kitchen sink"));
                await phone.Until(() => phone.App.Sync.Host is { IsOpen: true, IsOff: true }, BySelf);
                await ShowsNoPage(phone);
            });
        }

        /// <summary>One notepad can't be in sync with two different ones, so the other one gets its own.</summary>
        [Fact]
        public Task WhatSyncsAlreadyStaysAsItIs()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                await TurnOn(phone);
                await LetIn(phone, second);
                await SaveCode(phone);
                await Settled(phone, second);
                await second.Desk.Invite();
                await phone.Until(() => second.Desk.Invitation != null, BySelf);
                string link = second.Desk.LinkOf(second.Desk.Invitation!.Code);
                phone.App.OpenLink(link);
                await phone.Until(() => phone.Shows("This notepad syncs already."), BySelf);
                phone.Picture("sync-second");
                phone.Tap("Cancel");
                Assert.Single(Databases.All());
                Assert.NotNull(phone.App.Sync.Loop);

                phone.App.OpenLink(link);
                await phone.Until(() => phone.Shows("This notepad syncs already."), BySelf);
                phone.Tap("Continue");
                await See(phone, "Join " + Pc + "?");
                Assert.Equal(["notes-2.db", "notes.db"], Databases.All().Select(d => d.File).Order(StringComparer.Ordinal));
                Assert.Equal("notes-2.db", NoteStore.ActiveDbFile);
                Assert.DoesNotContain("Rack: one", Everything());
            });
        }

        /// <summary>Any website can make a link. One with a recovery code in it must not bring in somebody else's notes without a question.</summary>
        [Theory]
        [InlineData("https://killernotes.net/join")]
        [InlineData("https://killernotes.net/join#")]
        [InlineData("https://killernotes.net/join#ABCD-EFGH")]
        [InlineData(null)]
        public Task OnlyAnotherDevicesCodeCounts(string? link)
        {
            Add("Rack", "one");
            return Run(async (phone, _) =>
            {
                phone.App.OpenLink(link ?? "https://killernotes.net/join#" + SyncCode.Make(SyncCodeKind.Recovery));
                await See(phone, "That isn't a complete code.");
                Assert.Equal("", phone.App.GetVisualDescendants().OfType<TextBox>().Single(b => AutomationProperties.GetName(b) == "Code").Text ?? "");
            });
        }

        /// <summary>What waits goes out as soon as there is a network again.</summary>
        [Fact]
        public Task ItKnowsWhetherThereIsANetwork()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                await TurnOn(phone);
                await LetIn(phone, second);
                await SaveCode(phone);
                await Settled(phone, second);
                var host = phone.App.Sync.Host!;
                Assert.True(host.IsOnline());
                second.Pull(isOut: true);
                phone.Host.Network!(false, false);
                Assert.False(host.IsOnline());
                Add("From the phone", "two");
                await phone.Until(() => phone.App.Sync.Loop!.Status!.Ways is [{ State: SyncState.Unreachable }], BySelf);
                bool waits = false;
                phone.App.Sync.Loop!.Pause = (_, stop) => { waits = true; return Task.Delay(Timeout.Infinite, stop); };   // only somebody who's in a hurry ends this one
                await phone.Until(() => waits, BySelf);
                second.Pull(isOut: false);
                await Task.Delay(300);
                Assert.DoesNotContain("From the phone: two", second.Notes);
                phone.Host.Network!(true, true);
                await phone.Until(() => second.Notes.Contains("From the phone: two"), BySelf);
                Assert.True(host.IsOnline());
            });
        }

        /// <summary>Pictures, recordings and very long texts can cost somebody money. The rest goes over any network.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task WhatIsBigWaitsForWiFi(bool isAllowed)
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                phone.Host.Network!(true, false);
                await TurnOn(phone);
                await LetIn(phone, second);
                await SaveCode(phone);
                await Settled(phone, second);
                Add("Short", "two");
                await phone.Until(() => second.Notes.Contains("Short: two"), BySelf);
                Add("Long", new string('a', 200_000));
                await phone.Until(() => phone.Shows("Pictures and recordings to send: 1"), BySelf);
                phone.Picture("sync-mobile-data");
                await Task.Delay(1000);
                phone.Settle();
                Assert.True(phone.Shows("Pictures and recordings to send: 1"));
                if (isAllowed) phone.Tap("Use mobile data for pictures and recordings"); else phone.Host.Network!(true, true);
                await phone.Until(() => !phone.Shows("Pictures and recordings to send") && phone.Shows("Up to date."), BySelf);
            });
        }
    }
}
