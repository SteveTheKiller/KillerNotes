using Avalonia.Media;
using KillerNotes.Engine.Tests;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>Mourning comes in eight colors, with lavender first. In seven of them the window is light and the note dark.</summary>
    public sealed class MourningTests : WithDatabase
    {
        private string File => Path.Combine(Folder, "settings.json");

        [Theory]
        [InlineData(null, "Purple")]
        [InlineData("Red", "Red")]
        [InlineData("Yellow", "Yellow")]
        public async Task TheNoteAndThePanelHaveTheirOwnWords(string? saved, string color)
        {
            long id = Add("Rack", Notes.From("<P>cables for the second shelf</P>"));
            _ = new Settings(File) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Theme"] = "Mourning", ["MourningAccent"] = saved, ["DarkAccent"] = "Orange", ["Locale"] = "EnUS" };
            await Phone.Run(Folder, phone =>
            {
                Palette window = phone.App.Kit.P, note = window.Pane;
                Assert.Equal(("Mourning", color), (window.Theme, window.Accent));
                Assert.Equal(color == "Purple", ReferenceEquals(window, note));
                Assert.True(note.IsDark);
                Assert.Equal(color == "Purple", Palette.Contrast(Colors.White, window.Color("BackgroundBrush")) > 4.5);
                foreach (Palette one in new[] { window, note })
                    foreach (string ground in new[] { "PaneBrush", "MenuBackgroundBrush", "BackgroundBrush" })
                        Assert.True(Palette.Contrast(one.Color("TextBrush"), one.Color(ground)) >= 4.5, $"words on {ground}");
                Assert.Equal(note.Color("TextBrush"), ((ISolidColorBrush)phone.App.Foreground!).Color);
                phone.Picture($"note-{color}");
                phone.App.OpenPanel();
                phone.Picture($"panel-{color}");
                phone.App.CloseAll();
                Dialogs.Theme(phone.App);
                phone.Picture($"themes-{color}");
            }, 360, 720);
        }
    }
}
