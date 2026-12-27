using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>Buttons show an icon, and a screen reader says the words. Where an icon alone would leave somebody
    /// guessing, the words stay beside it.</summary>
    public sealed class ButtonTests : WithDatabase
    {
        private long Start(string theme = "Black", string language = "EnUS")
        {
            long id = Add("Rack", Notes.From("<P>cables</P>"));
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Theme"] = theme, ["Locale"] = language };
            return id;
        }

        private static string[] WordsIn(Control button) => [.. button.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text?.Length > 0).Select(t => t.Text!)];

        private static void OnlyIcon(Phone phone, params string[] keys)
        {
            foreach (string key in keys)
            {
                var button = phone.Find(phone.App.Kit.W[key]);
                Assert.Empty(WordsIn(button));
                Assert.NotEmpty(button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>());
                Assert.True(button.Bounds.Width >= 40 && button.Bounds.Height >= 40, key + " " + button.Bounds);
            }
        }

        private static void IconAndWords(Phone phone, string key)
        {
            string words = phone.App.Kit.W[key];
            var button = phone.Find(words);
            Assert.Equal([words], WordsIn(button));
            Assert.NotEmpty(button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>());
        }

        public static TheoryData<string, string, double, double> Looks => new()
        {
            { "Dark", "EnUS", 360, 720 }, { "98SE", "De", 360, 720 }, { "TrashPolka", "EnUS", 360, 720 }, { "Light", "HeIL", 360, 720 }, { "Black", "EnUS", 720, 360 },
        };

        [Theory]
        [MemberData(nameof(Looks))]
        public async Task TheAnswersOfACardAreIcons(string theme, string language, double width, double height)
        {
            Start(theme, language);
            await Phone.Run(Folder, phone =>
            {
                _ = Dialogs.Ask(phone.App, "Delete \"Rack\"?", "It goes to the trash.", "trash", phone.App.Kit.W["Btn_Delete"]);
                phone.Settle();
                OnlyIcon(phone, "Btn_Cancel", "Btn_Delete");
                phone.Picture($"70-{theme}-ask");
                phone.App.Back();
                _ = Dialogs.Line(phone.App, "Name", "Rack", phone.App.Kit.W["Btn_Rename"]);
                phone.Settle();
                OnlyIcon(phone, "Btn_Cancel", "Btn_Rename");
                phone.App.Back();
                DatabasesPage.Create(phone.App, "notes");
                phone.Settle();
                OnlyIcon(phone, "Btn_Create");
                phone.Picture($"70-{theme}-create");
            }, width, height);
        }

        // The reds of the desktop's DangerButton (Controls/MarkerStroke.cs). 98SE has no filled red there, only red words.
        [Theory]
        [InlineData("Dark", "#D93A3A", "#FFFFFF")]
        [InlineData("Light", "#A81C1C", "#FFFFFF")]
        [InlineData("98SE", null, "#A81C1C")]
        [InlineData("Black", "#D93A3A", "#FFFFFF")]
        [InlineData("TrashPolka", "#D93A3A", "#FFFFFF")]
        [InlineData("Mourning", "#D93A3A", "#FFFFFF")]
        public async Task TheAnswerThatDeletesIsRed(string theme, string? face, string icon)
        {
            long id = Start(theme);
            await Phone.Run(Folder, phone =>
            {
                Color? FaceOf(string words) => ((Avalonia.Controls.Primitives.TemplatedControl)phone.Find(words)).Background is ISolidColorBrush { Color.A: > 0 } brush ? brush.Color : null;
                Color IconOf(string words) => ((ISolidColorBrush)phone.Find(words).GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().First().Stroke!).Color;
                var w = phone.App.Kit.W;

                Sheets.Note(phone.App, NoteStore.List<NoteRecord>().Single(n => n.Id == id));
                phone.Settle();
                phone.Tap(w["Ctx_DeleteNote"]);
                phone.Settle();
                phone.Picture($"73-{theme}-delete");
                Assert.Equal(face == null ? null : Color.Parse(face), FaceOf(w["Btn_Delete"]));
                Assert.Equal(Color.Parse(icon), IconOf(w["Btn_Delete"]));
                Assert.Null(FaceOf(w["Btn_Cancel"]));

                // Enter on a real keyboard never deletes by itself.
                phone.Window.KeyPressQwerty(Avalonia.Input.PhysicalKey.Enter, Avalonia.Input.RawInputModifiers.None);
                phone.Window.KeyReleaseQwerty(Avalonia.Input.PhysicalKey.Enter, Avalonia.Input.RawInputModifiers.None);
                phone.Settle();
                Assert.False(NoteStore.GetNote<NoteRecord>(id)!.IsDeleted);
                phone.App.CloseAll();

                // A question that deletes nothing keeps the accent.
                _ = Dialogs.Ask(phone.App, "New note?", null, "plus", w["Btn_Create"]);
                phone.Settle();
                Assert.Null(FaceOf(w["Btn_Create"]));
                Assert.Equal(phone.App.Kit.P.Color("PrimaryBrush"), IconOf(w["Btn_Create"]));
            }, 360, 720);
        }

        [Theory]
        [MemberData(nameof(Looks))]
        public async Task ThePagesHaveIconsToo(string theme, string language, double width, double height)
        {
            Start(theme, language);
            await Phone.Run(Folder, phone =>
            {
                void Show(string name) { phone.Settle(); phone.Picture($"71-{theme}-{name}"); }
                phone.App.Note.OpenSketchPad();
                Show("sketch");
                OnlyIcon(phone, "Btn_CalcPrint");
                phone.App.Back();
                phone.App.Show(new PasswordPage(phone.App));
                Show("password");
                OnlyIcon(phone, "Btn_Encrypt");
                phone.App.Back();
                phone.App.Show(new DatabasesPage(phone.App));
                Show("databases");
                IconAndWords(phone, "TT_NewDb");
                IconAndWords(phone, "Phone_OpenCopy");
                phone.App.CloseAll();
                phone.App.Show(new WelcomePage(phone.App), canBack: false);
                Show("welcome");
                IconAndWords(phone, "Phone_StartNew");
                IconAndWords(phone, "Phone_OpenCopy");
            }, width, height);
        }

        [Fact]
        public async Task ADatabaseWithAPasswordUnlocksWithAnIcon()
        {
            Start();
            NoteStore.SetPassword("test-password-1");
            await Phone.Run(Folder, phone =>
            {
                phone.App.Show(new PasswordPage(phone.App));
                phone.Settle();
                IconAndWords(phone, "Lock_Now");
                OnlyIcon(phone, "Btn_Apply");
                phone.Picture("72-change");
                phone.App.Lock();
                phone.Settle();
                OnlyIcon(phone, "Btn_Unlock");
                phone.Picture("72-unlock");
            });
        }
    }
}
