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
    /// <summary>Somebody turns sync on and off on the phone, and a second device comes in or lets it in.</summary>
    public sealed class SyncPageTests : WithDatabase
    {
        private const int BySelf = 20;   // seconds

        public override void Dispose()
        {
            EngineHost.SyncMeans = null;
            base.Dispose();
            EngineHost.GetSetting = _ => null;
            EngineHost.SetSetting = (_, _) => { };
            EngineHost.RemoveSetting = _ => { };
        }

        private static long Add(string title, string text) => Add(title, Notes.From($"<P>{text}</P>"));

        /// <summary>The phone's database doesn't sync yet, and there is a way to sync it.</summary>
        private Task Run(Func<Phone, SecondDevice, Task> test, double width = 360, double height = 720, params (string Setting, string Value)[] settings)
        {
            var kept = new Settings(Path.Combine(Folder, "settings.json"));
            kept["LastNote"] = NoteStore.ActiveDbFile + "|" + (NoteStore.List<NoteRecord>().FirstOrDefault()?.Id ?? Add("Rack", "one"));
            foreach (var (setting, value) in settings) kept[setting] = value;
            return Phone.Run(Folder, async phone =>
            {
                using var second = new SecondDevice();
                EngineHost.SyncMeans = second.Here;
                phone.App.Sync.Made = SecondDevice.Fast;
                phone.App.StartSync();
                await phone.Until(() => phone.App.Sync.Host?.IsOff == true);
                await test(phone, second);
                Assert.Empty(phone.Host.Problems);
                Assert.Null(phone.App.Sync.Problem);
            }, width, height);
        }

        private static Button? Sign(Phone phone) => phone.App.Side.GetVisualDescendants().OfType<Button>()
            .SingleOrDefault(b => b.IsVisible && AutomationProperties.GetName(b) is { } name && (name.StartsWith("Up to date.", StringComparison.Ordinal) || name.StartsWith("The sync folder", StringComparison.Ordinal)));

        [Fact]
        public Task TheSignBesideTheNumberOfNotesSaysHowItStands() => Run(async (phone, second) =>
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
