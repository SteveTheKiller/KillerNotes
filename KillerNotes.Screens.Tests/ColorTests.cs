using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerNotes.Engine.Tests;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>The accents in the theme menu, the flags in the language menu and everything that picks a color.</summary>
    public sealed class ColorTests : WithDatabase
    {
        private const double Width = 360, Height = 720;   // the smallest phone this is tried on

        private void Start(string theme = "Black", string language = "EnUS")
        {
            long id = Add("Rack", Notes.From("<P>cables</P>"));
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Theme"] = theme, ["Locale"] = language };
        }

        private static string[] AccentNames(Phone phone) => [.. Palette.Accents.Select(a => phone.App.Kit.W["Swatch_" + a])];

        [Theory]
        [InlineData("Black", "EnUS")]
        [InlineData("Dark", "De")]
        [InlineData("98SE", "EnUS")]
        [InlineData("TrashPolka", "EnUS")]
        [InlineData("Light", "HeIL")]
        public async Task TheAccentsAreTallPillsThatShareTheHeightOfTheMenu(string theme, string language)
        {
            Start(theme, language);
            await Phone.Run(Folder, phone =>
            {
                Sheets.Theme(phone.App);
                phone.Picture($"60-{theme}-pills");
                var pills = AccentNames(phone).Select(phone.Find).ToList();
                Assert.All(pills, p => Assert.True(p.Bounds.Width >= 40 && p.Bounds.Height >= 60, p.Bounds.ToString()));
                Assert.All(pills, p => Assert.InRange(phone.Middle(p).Y, 24, Height - 24));
                string purple = phone.App.Kit.W["Swatch_Purple"];
                phone.Tap(purple);
                Assert.Equal((theme, "Purple"), (phone.App.Kit.P.Theme, phone.App.Kit.P.Accent));
                Assert.Equal(phone.App.Kit.W["Db_FlagActive"], AutomationProperties.GetItemStatus(phone.Find(purple)));
            }, Width, Height);
        }

        [Theory]
        [InlineData("Black", "EnUS")]
        [InlineData("98SE", "De")]
        [InlineData("Light", "HeIL")]
        public async Task EveryLanguageHasItsFlagAtTheEndOfItsRow(string theme, string language)
        {
            Start(theme, language);
            await Phone.Run(Folder, phone =>
            {
                Sheets.Language(phone.App);
                phone.Picture($"61-{theme}-flags");
                var flags = phone.App.GetVisualDescendants().OfType<Control>().Where(c => c.GetType().Name == "Flag").ToList();
                Assert.Equal(Words.Languages.Length, flags.Count);
                double middle = Width / 2;
                Assert.All(flags, f => Assert.True(phone.App.Kit.W.IsRightToLeft ? phone.Middle(f).X < middle : phone.Middle(f).X > middle));
                // Each is a picture of its own with more than one color.
                phone.App.GetVisualDescendants().OfType<ScrollViewer>().Last().ScrollToEnd();
                phone.Picture($"61-{theme}-flags-end");
                foreach (var flag in flags.TakeLast(8))
                {
                    var at = phone.Middle(flag);
                    Assert.True(phone.ColorsIn(new PixelRect((int)at.X - 10, (int)at.Y - 10, 20, 20)) > 1);
                }
            }, Width, Height);
        }
    }
}
