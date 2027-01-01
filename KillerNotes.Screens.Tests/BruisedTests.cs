using KillerNotes.Engine.Tests;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>Blood, Greed and Cyanotic became Bruised in red, green and blue. Who had one of them keeps its color.</summary>
    public sealed class BruisedTests : WithDatabase
    {
        private string File => Path.Combine(Folder, "settings.json");

        private void Start(string theme, string? bruised = null)
        {
            long id = Add("Rack", Notes.From("<P>cables</P>"));
            _ = new Settings(File) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Theme"] = theme, ["BruisedAccent"] = bruised, ["DarkAccent"] = "Orange", ["Locale"] = "EnUS" };
        }

        [Theory]
        [InlineData("Blood", "Red", null)]
        [InlineData("Greed", "Green", null)]
        [InlineData("Cyanotic", "Blue", null)]
        [InlineData("Blood", "Red", "Teal")]
        [InlineData("Greed", "Green", "Teal")]
        [InlineData("Cyanotic", "Blue", "Teal")]
        public async Task AnOldNameOpensInItsColorEveryTimeAndStaysSaved(string old, string color, string? bruised)
        {
            Start(old, bruised);
            for (int start = 1; start <= 2; start++)
                await Phone.Run(Folder, phone =>
                {
                    Assert.Equal(("Bruised", color), (phone.App.Kit.P.Theme, phone.App.Kit.P.Accent));
                    phone.App.Restyle();
                    Assert.Equal(("Bruised", color), (phone.App.Kit.P.Theme, phone.App.Kit.P.Accent));
                }, 360, 720);
            Assert.Equal((old, bruised), (new Settings(File)["Theme"], new Settings(File)["BruisedAccent"]));
        }

        [Theory]
        [InlineData("Blood", "Red")]
        [InlineData("Greed", "Green")]
        [InlineData("Cyanotic", "Blue")]
        public async Task TheOldColorIsStillThereAfterAnotherTheme(string old, string color)
        {
            Start(old, "Teal");
            await Phone.Run(Folder, phone =>
            {
                void Pick(string theme)
                {
                    phone.App.CloseAll();
                    Dialogs.Theme(phone.App);
                    phone.Settle();
                    phone.Tap(theme);
                }
                Pick("Dark");
                Assert.Equal(("Dark", "Orange"), (phone.App.Kit.P.Theme, phone.App.Kit.P.Accent));
                Assert.Equal(("Dark", color), (new Settings(File)["Theme"], new Settings(File)["BruisedAccent"]));
                Pick("Bruised");
                Assert.Equal(("Bruised", color), (phone.App.Kit.P.Theme, phone.App.Kit.P.Accent));
            }, 360, 720);
            Assert.Equal("Orange", new Settings(File)["DarkAccent"]);
        }

        [Fact]
        public async Task ANewColorTakesTheOldNamesPlace()
        {
            Start("Greed");
            for (int start = 1; start <= 2; start++)
                await Phone.Run(Folder, phone =>
                {
                    if (start == 1)
                    {
                        Dialogs.Theme(phone.App);
                        phone.Settle();
                        phone.Tap("Purple");
                    }
                    Assert.Equal(("Bruised", "Purple"), (phone.App.Kit.P.Theme, phone.App.Kit.P.Accent));
                }, 360, 720);
            Assert.Equal(("Bruised", "Purple", "Orange"), (new Settings(File)["Theme"], new Settings(File)["BruisedAccent"], new Settings(File)["DarkAccent"]));
        }

        [Fact]
        public void BruisedStandsAfterExposureAndOpensInRed()
        {
            Assert.Equal(Array.IndexOf(Palette.Themes, "Exposure") + 1, Array.IndexOf(Palette.Themes, "Bruised"));
            Assert.Equal(13, Palette.Themes.Length);
            Assert.True(Palette.HasAccents("Bruised"));
            Assert.Equal("Red", Palette.FirstAccent("Bruised"));
        }

        // What Blood, Greed and Cyanotic were in 2.0.2. A value a color file leaves out would be Blood's, without an error.
        [Theory]
        [InlineData("Red", "#240c0d", "#2c1012", "#4c2328", "#f8c99e", "#160607", "#633030", "#54201f", "#e2b58a", "#b26c6c")]
        [InlineData("Green", "#002115", "#002e1c", "#00462d", "#e0d49a", "#00140c", "#07371f", "#00593a", "#c0aa68", "#499367")]
        [InlineData("Blue", "#001a28", "#00263a", "#003a5a", "#e0d49a", "#000f1a", "#093250", "#0a5478", "#c0aa68", "#4a88bb")]
        public void TheThreeOldColorsAreWhatTheyWere(string accent, params string[] colors)
        {
            var palette = new Palette("Bruised", accent);
            string[] names = ["BackgroundBrush", "SurfaceBrush", "PaneBrush", "PrimaryBrush", "MenuBackgroundBrush", "MenuBorderBrush", "RowHoverBrush", "DimTextBrush", "TextFooter"];
            for (int i = 0; i < names.Length; i++)
                Assert.Equal((names[i], Avalonia.Media.Color.Parse(colors[i])), (names[i], palette.Color(names[i])));
        }

        [Fact]
        public async Task ItsEightColorsAllLookDifferentInTheMenu()
        {
            // Selections are cream in all eight, so the menu shows another color.
            Assert.Equal(8, Palette.Accents.Select(a => new Palette("Bruised", a).Color("PaneBrush")).Distinct().Count());
            Assert.Equal(8, Palette.Accents.Select(a => new Palette("Bruised", a).Color("SelectionAccent")).Distinct().Count());
            Start("Greed");
            await Phone.Run(Folder, phone =>
            {
                Dialogs.Theme(phone.App);
                phone.Picture("Bruised-menu");
            }, 360, 720);
        }
    }
}
