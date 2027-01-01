using KillerNotes.Engine.Tests;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>Sepulchre has eight colors. Who used it before keeps its teal.</summary>
    public sealed class SepulchreTests : WithDatabase
    {
        private string File => Path.Combine(Folder, "settings.json");

        [Fact]
        public async Task ItStaysTealUntilAColorIsPickedAndKeepsThat()
        {
            long id = Add("Rack", Notes.From("<P>cables</P>"));
            _ = new Settings(File) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Theme"] = "Sepulchre", ["DarkAccent"] = "Orange", ["BruisedAccent"] = "Green", ["Locale"] = "EnUS" };
            for (int start = 1; start <= 2; start++)
                await Phone.Run(Folder, phone =>
                {
                    Assert.Equal(("Sepulchre", start == 1 ? "Teal" : "Yellow"), (phone.App.Kit.P.Theme, phone.App.Kit.P.Accent));
                    if (start == 2) return;
                    Assert.Null(new Settings(File)["SepulchreAccent"]);
                    Dialogs.Theme(phone.App);
                    phone.Settle();
                    phone.Tap("Yellow");
                    Assert.Equal(("Sepulchre", "Yellow"), (phone.App.Kit.P.Theme, phone.App.Kit.P.Accent));
                    Dialogs.Theme(phone.App);
                    phone.Picture("Sepulchre-menu");
                }, 360, 720);
            Assert.Equal(("Yellow", "Orange", "Green"), (new Settings(File)["SepulchreAccent"], new Settings(File)["DarkAccent"], new Settings(File)["BruisedAccent"]));
        }

        // The teal is the one of 2.0.2, and a missing color file would show it again without an error.
        [Fact]
        public void ItsEightColorsAreDifferentAndTheirWordsCanBeRead()
        {
            Assert.Equal(Avalonia.Media.Color.Parse("#8ccac8"), new Palette("Sepulchre", "Teal").Color("PrimaryBrush"));
            var all = Palette.Accents.Select(a => new Palette("Sepulchre", a)).ToList();
            Assert.Equal(Palette.Accents, all.Select(p => p.Accent));
            Assert.Equal(8, all.Select(p => p.Color("SelectionBg")).Distinct().Count());
            Assert.Equal(8, all.Select(p => p.Color("PrimaryBrush")).Distinct().Count());
            Assert.Single(all.Select(p => p.Color("PaneBrush")).Distinct());
            Assert.All(all, p => Assert.True(Palette.Contrast(p.Color("SelectionFg"), p.Color("SelectionBg")) >= 4.5, p.Accent));
        }
    }
}
