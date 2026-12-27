using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerNotes.Engine.Tests;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>The cards that ask, tell and offer a choice.</summary>
    public sealed class DialogTests : WithDatabase
    {
        private void Start(string language = "EnUS", bool fullScreen = false)
        {
            long id = Add("Rack", Notes.From("<P>cables</P>"));
            var settings = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Theme"] = "Light", ["Locale"] = language };
            settings.Set("FullScreen", fullScreen);
        }

        /// <summary>Where it is on the screen, also in a language that runs from right to left.</summary>
        private static Rect On(Phone phone, Control c) =>
            new Rect(c.TranslatePoint(default, phone.Window)!.Value, c.TranslatePoint(new(c.Bounds.Width, c.Bounds.Height), phone.Window)!.Value).Normalize();

        [Fact]
        public async Task TheAnswersOfAQuestionFitOnItsCardInEveryLanguage()
        {
            string wrong = "";
            foreach (var (language, _) in Words.Languages)
            {
                Start(language);
                await Phone.Run(Folder, phone =>
                {
                    var w = phone.App.Kit.W;
                    foreach (var (icon, key) in new[] { ("sync", "Phone_Continue"), ("plus", "Btn_Create"), ("unlock", "Phone_Remove"), ("tick", "Btn_Rename"), ("tick", "Btn_Link"), ("tick", "Btn_Add") })
                    {
                        _ = Dialogs.Ask(phone.App, "Rack?", null, icon, w[key]);
                        phone.Settle();
                        Rect card = On(phone, ((Dialog)phone.App.Front!).Card), no = On(phone, phone.Find(w["Btn_Cancel"])), yes = On(phone, phone.Find(w[key]));
                        bool cut = phone.Find(w[key]).GetVisualDescendants().OfType<TextBlock>().Any(t => t.TextLayout.TextLines.Any(line => line.HasOverflowed) || !yes.Contains(On(phone, t)));
                        if (cut || !card.Contains(no) || !card.Contains(yes)) wrong += $"{language} {key}: {no} {yes} in {card}\n";
                        phone.App.Back();
                    }
                }, 360, 720);
            }
            Assert.True(wrong == "", wrong);
        }

        [Fact]
        public async Task AListOpensAtTheRowThatIsChosen()
        {
            Start();
            await Phone.Run(Folder, phone =>
            {
                var card = Dialogs.List(phone.App, "Size", Enumerable.Range(1, 40).Select(i => ("Row " + i, (string?)null, i == 35, (Action)(() => { }))));
                phone.Settle();
                phone.Picture("76-chosen");
                Assert.True(On(phone, card.Card).Contains(On(phone, phone.Find("Row 35, " + phone.App.Kit.W["Db_FlagActive"]))));
            }, 360, 720);
        }

        // A phone on its side has its camera on the left or on the right, whichever way the text runs.
        [Theory]
        [InlineData("EnUS", 48, 0)]
        [InlineData("EnUS", 0, 48)]
        [InlineData("Ar", 48, 0)]
        [InlineData("Ar", 0, 48)]
        public async Task CardsAndPagesStayClearOfACameraAtTheSide(string language, int left, int right)
        {
            Start(language, fullScreen: true);
            await Phone.Run(Folder, phone =>
            {
                phone.Host.Edges = new(left, 0, right, 0);
                phone.App.ApplyFullScreen();
                phone.Settle();
                var clear = new Rect(left, 0, phone.Window.Width - left - right, phone.Window.Height);
                string wrong = "";
                void Look(string what, Control on)
                {
                    if (!clear.Contains(On(phone, on))) wrong += $"{what}: {On(phone, on)} and not in {clear}\n";
                }
                phone.App.Show(new SettingsPage(phone.App));
                phone.Settle();
                phone.Picture($"77-page-{language}-{left}");
                Look("the way back", phone.Find(phone.App.Kit.W["Ctx_NavBack"]));
                phone.App.Back();
                var card = Dialogs.Custom(phone.App, "Wide", new Border { Width = 2000, Height = 40 }, width: 2000);
                phone.Settle();
                phone.Picture($"77-card-{language}-{left}");
                Look("a card", card.Card);
                Assert.True(wrong == "", wrong);
            }, 640, 360);
        }
    }
}
