using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerNotes.Engine.Tests;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>The phone's own tips: each is said once, where it helps, until tips are turned off.</summary>
    public sealed class TipTests : WithDatabase
    {
        private const string Swipe = "Tip: a swipe across the note opens this panel too, and a swipe back closes it.";
        private const string Hold = "Tip: hold a finger on a note to share, move, color or delete it.";

        private void Start(int notes = 1, string theme = "Black", string language = "EnUS")
        {
            long id = 0;
            for (int i = 1; i <= notes; i++) id = Add("Note " + i, Notes.From("<P>Text</P>"));
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Theme"] = theme, ["Locale"] = language };
        }

        private static string? Tip(Phone phone) => phone.Texts().SingleOrDefault(t => t.StartsWith("Tip: ", StringComparison.Ordinal));

        private static void SwipeOpen(Phone phone) => phone.Swipe(new(60, 400), new(330, 400));

        private static string? AfterOpening(Phone phone)
        {
            phone.Tap("Expand sidebar");
            string? tip = Tip(phone);
            phone.App.ClosePanel(atOnce: true);
            phone.App.Toast("Something else");
            phone.Settle();
            return tip;
        }

        [Fact]
        public async Task ThePanelTellsAboutTheSwipeAndThenAboutHoldingANoteOnceEach()
        {
            Start();
            await Phone.Run(Folder, phone =>
            {
                Assert.Null(Tip(phone));
                Assert.Equal(Swipe, AfterOpening(phone));
            }, 360, 720);
            await Phone.Run(Folder, phone =>
            {
                Assert.Equal(Hold, AfterOpening(phone));
                Assert.Null(AfterOpening(phone));
            }, 360, 720);
        }

        [Theory]
        [InlineData(9, null)]
        [InlineData(10, "Tip: if this phone is lost, its notes are lost too. Keep a copy somewhere else: Manage databases > Save a copy.")]
        public async Task WithTenNotesThereIsSomethingWorthACopy(int notes, string? tip)
        {
            Start(notes);
            await Phone.Run(Folder, phone =>
            {
                AfterOpening(phone);
                AfterOpening(phone);
                Assert.Equal(tip, AfterOpening(phone));
                Assert.Null(AfterOpening(phone));
            }, 360, 720);
        }

        [Fact]
        public async Task TipsCanBeTurnedOff()
        {
            Start();
            await Phone.Run(Folder, phone =>
            {
                phone.App.Show(new SettingsPage(phone.App));
                phone.Settle();
                phone.Tap("Show tips");
                phone.Picture("64-settings");
                phone.App.Back();
                Assert.Null(AfterOpening(phone));
                phone.App.Settings.Set(AppView.ShowTips, true);
                Assert.Equal(Swipe, AfterOpening(phone));   // turning them off did not use them up
            }, 360, 720);
        }

        [Theory]
        [InlineData("Black", "EnUS", 360, 720)]
        [InlineData("Light", "De", 360, 720)]
        [InlineData("98SE", "HuHU", 720, 360)]
        [InlineData("TrashPolka", "HeIL", 360, 720)]
        public async Task EachTipIsWholeOnTheScreen(string theme, string language, int width, int height)
        {
            Start(10, theme, language);
            await Phone.Run(Folder, phone =>
            {
                var words = phone.App.Kit.W;
                foreach (string key in new[] { "Phone_TipPanel", "Phone_TipHold", "Phone_TipCopy" })
                {
                    phone.Tap(words.Name("TT_ExpandSidebar"));
                    string text = words.Of(key, words["TT_Databases"], words["Phone_SaveCopy"]);
                    var line = phone.App.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == text);
                    var place = new Rect(line.Bounds.Size).TransformToAABB(line.TransformToVisual(phone.App)!.Value);
                    Assert.True(new Rect(phone.App.Bounds.Size).Contains(place), $"{key}: {place}");
                    phone.Picture($"65-{theme}-{key}");
                    phone.App.ClosePanel(atOnce: true);
                    phone.Settle();
                }
            }, width, height);
        }

        [Fact]
        public async Task WhoSwipesIsNotToldAboutIt()
        {
            Start();
            await Phone.Run(Folder, phone =>
            {
                SwipeOpen(phone);
                Assert.True(phone.App.IsPanelOpen);
                Assert.Equal(Hold, Tip(phone));
                phone.App.ClosePanel(atOnce: true);
                phone.App.Toast("Something else");
                Assert.Null(AfterOpening(phone));
            }, 360, 720);
        }
    }
}
