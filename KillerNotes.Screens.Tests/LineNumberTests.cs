using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>The switch for line numbers, and what they look like on a phone.</summary>
    public sealed class LineNumberTests : WithDatabase
    {
        private const string Note = "<P>Patch port 12 is dead, so the printer hangs on 14 until somebody finds the time for it.</P><P></P><L><I><P>Bring a cable</P></I><I><P>Label both ends</P></I></L><P><B>After that</B></P><T><R><C><P>12</P></C><C><P>Printer</P></C></R><R><C><P>14</P></C><C><P>Camera</P></C></R></T><P>Done.</P>";
        private const string Hebrew = "<P>שקע 12 לא עובד, אז המדפסת מחוברת לשקע 14 עד שמישהו ימצא זמן לזה.</P><L><I><P>להביא כבל</P></I></L><P>סוף</P>";

        private void Start(string theme = "Black", string language = "EnUS")
        {
            long id = Add("Rack", Notes.From(language == "EnUS" ? Note : Hebrew));
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Theme"] = theme, ["Locale"] = language };
        }

        [Fact]
        public async Task TheSwitchShowsThemAndIsRemembered()
        {
            Start();
            await Phone.Run(Folder, phone =>
            {
                Assert.Empty(phone.App.Note.Surface!.NumbersOnScreen());
                phone.App.Show(new SettingsPage(phone.App));
                phone.Settle();
                phone.Tap("Line numbers");
                phone.Picture("62-settings");
                phone.App.Back();
                phone.Settle();
                Assert.Equal([1, 2, 3, 4, 5, 6, 7], phone.App.Note.Surface.NumbersOnScreen().Select(n => n.Number));
                Assert.Equal("1", phone.App.Settings["LineNumbers"]);
            }, 360, 720);
            await Phone.Run(Folder, phone =>
            {
                Assert.Equal(7, phone.App.Note.Surface!.NumbersOnScreen().Count());
                // They count the lines of the source, so Markdown as it looks has none.
                phone.App.NewNote(NoteRecord.FormatMarkdown);
                phone.App.Note.Editor!.Insert("# One");
                phone.App.Note.Show(rendered: true);
                phone.Settle();
                Assert.Empty(phone.App.Note.Shown!.NumbersOnScreen());
                phone.App.Show(new SettingsPage(phone.App));
                phone.Settle();
                phone.Tap("Line numbers");
                phone.App.Back();
                phone.App.Note.Show(rendered: false);
                phone.Settle();
                Assert.Empty(phone.App.Note.Surface!.NumbersOnScreen());
            }, 360, 720);
        }

        [Theory]
        [InlineData("Black", "EnUS", 360, 720)]
        [InlineData("Light", "EnUS", 360, 720)]
        [InlineData("98SE", "EnUS", 720, 360)]
        [InlineData("TrashPolka", "HeIL", 360, 720)]
        public async Task TheyLookRightInEveryTheme(string theme, string language, int width, int height)
        {
            Start(theme, language);
            await Phone.Run(Folder, phone =>
            {
                phone.App.Settings.Set("LineNumbers", true);
                phone.App.Restyle();
                phone.Settle();
                Assert.NotEmpty(phone.App.Note.Surface!.NumbersOnScreen());
                phone.Picture($"63-numbers-{theme}");
            }, width, height);
        }
    }
}
