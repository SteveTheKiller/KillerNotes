using Avalonia;
using Avalonia.Input;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>The calculator over the lower part of the note, worked with a finger.</summary>
    public sealed class CalculatorTests : WithDatabase
    {
        public override void Dispose()
        {
            base.Dispose();
            EngineHost.GetSetting = _ => null;
            EngineHost.SetSetting = (_, _) => { };
            EngineHost.RemoveSetting = _ => { };
        }

        private Settings Open(long id) => new(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id };

        private static void TwelvePlusFiveTimesThree(Phone phone)
        {
            foreach (string key in (string[])["1", "2", "Add", "5", "Equals", "Multiply", "3", "Equals"]) phone.Tap(key);
        }

        [Fact]
        public async Task ItsResultGoesWhereTheCaretIs()
        {
            long id = Add("Invoice", Notes.From("<P>Total: due today</P>"));
            Open(id);
            await Phone.Run(Folder, phone =>
            {
                phone.App.Note.Editor!.MoveTo(new(0, 7));
                phone.App.OpenPanel();
                phone.Settle();
                phone.Tap("Killculator");
                Assert.False(phone.App.IsPanelOpen);
                TwelvePlusFiveTimesThree(phone);
                Assert.True(phone.Shows("51"));
                phone.Picture("12-calculator");
                phone.Tap("Sum");
                Assert.True(phone.Shows("Printed to note"));
                phone.App.Note.SaveNow();
                Assert.Equal("Total: 51due today", NoteStore.LoadPlain(id).Trim());
            });
        }

        [Fact]
        public async Task TheWholeEquationGoesIntoAMarkdownNoteToo()
        {
            long id = NoteStore.Create("List", NoteRecord.FormatMarkdown);
            Open(id);
            await Phone.Run(Folder, phone =>
            {
                phone.App.Note.ToggleCalculator();
                phone.Settle();
                TwelvePlusFiveTimesThree(phone);
                phone.Tap("Equation");
                phone.App.Note.SaveNow();
                Assert.Equal("12 + 5 = 17 × 3 = 51", NoteStore.LoadPlain(id).Trim());
            });
        }

        [Fact]
        public async Task WithoutANoteItCountsAndSaysWhyItCannotPrint()
        {
            Add("Not open", Notes.From("<P>one</P>"));
            await Phone.Run(Folder, phone =>
            {
                Assert.Null(phone.App.Note.Current);
                phone.App.OpenPanel();
                phone.Settle();
                phone.Tap("Killculator");
                phone.Tap("7");
                phone.Tap("Sum");
                Assert.True(phone.Shows("Open a note first"));
                Assert.Single(NoteStore.List<NoteRecord>());
            });
        }

        [Fact]
        public async Task ANoteInTheTrashStaysAsItIs()
        {
            long id = Add("Old", Notes.From("<P>gone</P>"));
            NoteStore.Trash(id);
            await Phone.Run(Folder, phone =>
            {
                phone.App.ShowNote(id);
                phone.App.Note.ToggleCalculator();
                phone.Settle();
                phone.Tap("7");
                phone.Tap("Sum");
                phone.Tap("Equation");
                phone.App.Note.SaveNow();
                Assert.Equal("gone", NoteStore.LoadPlain(id).Trim());
            });
        }

        [Fact]
        public async Task AnErrorIsShownAndNeverPrinted()
        {
            long id = Add("Invoice", Notes.From("<P>a</P>"));
            Open(id);
            await Phone.Run(Folder, phone =>
            {
                phone.App.Note.ToggleCalculator();
                phone.Settle();
                foreach (string key in (string[])["5", "Divide", "0", "Equals"]) phone.Tap(key);
                Assert.True(phone.Shows("Error"));
                phone.Tap("Sum");
                phone.Tap("Equation");
                phone.Tap("8");
                Assert.False(phone.Shows("Error"));
                phone.App.Note.SaveNow();
                Assert.Equal("a", NoteStore.LoadPlain(id).Trim());
            });
        }

        [Fact]
        public async Task BackClosesItAfterThePanelAndItKeepsItsNumberThroughANewTheme()
        {
            long id = Add("Invoice", Notes.From("<P>a</P>"));
            Open(id);
            await Phone.Run(Folder, phone =>
            {
                phone.App.Note.ToggleCalculator();
                phone.Settle();
                phone.Tap("4");
                phone.Tap("2");
                phone.App.Settings["Theme"] = "Light";
                phone.App.Restyle();
                phone.Settle();
                Assert.True(phone.Shows("42"));
                phone.App.OpenPanel();
                phone.Settle();
                // Its icon beside the list has the selection's color as long as it is open.
                string Says() => Avalonia.Automation.AutomationProperties.GetItemStatus(phone.Find(phone.App.Kit.W.Name("TT_CalcRail"))) ?? "";
                Assert.NotEqual("", Says());
                phone.Picture("calculator-open");
                Assert.True(phone.App.Back());
                Assert.False(phone.App.IsPanelOpen);
                Assert.True(phone.App.Note.IsCalculatorOpen);
                Assert.True(phone.App.Back());
                Assert.False(phone.App.Note.IsCalculatorOpen);
                phone.App.OpenPanel();
                phone.Settle();
                Assert.Equal("", Says());
                phone.App.ClosePanel();
                phone.Settle();
                Assert.False(phone.App.Back());
            });
        }

        [Fact]
        public async Task ARealKeyboardWorksItToo()
        {
            long id = Add("Invoice", Notes.From("<P></P>"));
            Open(id);
            await Phone.Run(Folder, phone =>
            {
                phone.App.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F5 });
                phone.Settle();
                Assert.True(phone.App.Note.IsCalculatorOpen);
                foreach (char key in "12+5=*3=") phone.Keys(key.ToString());
                Assert.True(phone.Shows("51"));
                Assert.Equal("", NoteStore.LoadPlain(id).Trim());
            });
        }

        [Theory]
        [InlineData("Black", 412, 892)]
        [InlineData("TrashPolka", 360, 720)]
        [InlineData("98SE", 360, 720)]
        [InlineData("Light", 720, 360)]
        [InlineData("Bruised", 1280, 800)]
        public async Task ItLeavesRoomForTheNoteAndItsKeysAreBigEnough(string theme, double width, double height)
        {
            long id = Add("Invoice", Notes.From("<P>Service call, 3 hours</P><P>Parts</P><P>Total:</P>"));
            Open(id)["Theme"] = theme;
            await Phone.Run(Folder, phone =>
            {
                phone.App.Note.ToggleCalculator();
                phone.Settle();
                TwelvePlusFiveTimesThree(phone);
                phone.Picture($"12-calculator-{theme}-{width}");
                foreach (string key in (string[])["7", "0", "Equals", "Sum", "Equation", "Clear the calculator"])
                {
                    var tap = phone.Find(key);
                    Assert.True(tap.Bounds.Height >= 34 && tap.Bounds.Width >= 44, $"{key}: {tap.Bounds.Size}");
                    var middle = phone.Middle(tap);
                    Assert.InRange(middle.Y + tap.Bounds.Height / 2, 0, height);
                }
                Assert.True(phone.App.Note.Surface!.Bounds.Height >= height * 0.28, $"{phone.App.Note.Surface.Bounds}");
            }, width, height);
        }
    }
}
