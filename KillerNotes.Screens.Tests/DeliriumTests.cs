using KillerNotes.Engine.Tests;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>Malaise and Ectoplasm became Delirium in teal and purple. Who had one of them keeps its color.</summary>
    public sealed class DeliriumTests : WithDatabase
    {
        private string File => Path.Combine(Folder, "settings.json");

        private void Start(string theme, string? delirium = null)
        {
            long id = Add("Rack", Notes.From("<P>cables</P>"));
            _ = new Settings(File) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Theme"] = theme, ["DeliriumAccent"] = delirium, ["BruisedAccent"] = "Green", ["DarkAccent"] = "Orange", ["Locale"] = "EnUS" };
        }

        [Theory]
        [InlineData("Malaise", "Teal", null)]
        [InlineData("Ectoplasm", "Purple", null)]
        [InlineData("Malaise", "Teal", "Blue")]
        [InlineData("Ectoplasm", "Purple", "Blue")]
        public async Task AnOldNameOpensInItsColorAndKeepsItAfterAnotherTheme(string old, string color, string? delirium)
        {
            Start(old, delirium);
            await Phone.Run(Folder, phone => Assert.Equal(("Delirium", color), (phone.App.Kit.P.Theme, phone.App.Kit.P.Accent)), 360, 720);
            Assert.Equal((old, delirium), (new Settings(File)["Theme"], new Settings(File)["DeliriumAccent"]));
            await Phone.Run(Folder, phone =>
            {
                void Pick(string theme)
                {
                    phone.App.CloseAll();
                    Dialogs.Theme(phone.App);
                    phone.Settle();
                    phone.Tap(theme);
                }
                Assert.Equal(("Delirium", color), (phone.App.Kit.P.Theme, phone.App.Kit.P.Accent));
                Pick("Dark");
                Assert.Equal(("Dark", color, "Green"), (new Settings(File)["Theme"], new Settings(File)["DeliriumAccent"], new Settings(File)["BruisedAccent"]));
                Pick("Delirium");
                Assert.Equal(("Delirium", color), (phone.App.Kit.P.Theme, phone.App.Kit.P.Accent));
            }, 360, 720);
        }

        [Fact]
        public async Task ANewColorTakesTheOldNamesPlace()
        {
            Start("Malaise");
            for (int start = 1; start <= 2; start++)
                await Phone.Run(Folder, phone =>
                {
                    if (start == 1)
                    {
                        Dialogs.Theme(phone.App);
                        phone.Picture("Delirium-menu");
                        phone.Tap("Magenta");
                    }
                    Assert.Equal(("Delirium", "Magenta"), (phone.App.Kit.P.Theme, phone.App.Kit.P.Accent));
                    phone.App.CloseAll();
                    phone.Picture("Delirium-magenta");
                }, 360, 720);
            Assert.Equal(("Delirium", "Magenta"), (new Settings(File)["Theme"], new Settings(File)["DeliriumAccent"]));
        }

        [Fact]
        public void ItOpensInRedAndTheThreeThatWereThereAreWhatTheyWere()
        {
            Assert.Equal("Red", Palette.FirstAccent("Delirium"));
            Assert.Equal(8, Palette.Accents.Select(a => new Palette("Delirium", a).Color("BackgroundBrush")).Distinct().Count());
            foreach (var (accent, primary, pane) in new[] { ("Red", "#f29200", "#343344"), ("Teal", "#ffb199", "#232a2b"), ("Purple", "#ead900", "#293c3f") })
            {
                var palette = new Palette("Delirium", accent);
                Assert.Equal((accent, Avalonia.Media.Color.Parse(primary), Avalonia.Media.Color.Parse(pane)), (accent, palette.Color("PrimaryBrush"), palette.Color("PaneBrush")));
            }
        }
    }
}
