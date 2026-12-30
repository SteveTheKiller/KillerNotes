using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerNotes.Engine.Tests;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>The icons of the side panel, measured by the lines somebody sees and not by the box around them.</summary>
    public sealed class RailTests : WithDatabase
    {
        // The screen of a Pixel 8a, in the app's units.
        private const double Short = 485, Long = 1079;

        private static string[] Rail(Phone phone)
        {
            var w = phone.App.Kit.W;
            return [w.Name("TT_CalcRail"), w.Name("TT_SketchRail"), w["Dict_Title"], w.Name("TT_FindRail"), w.Name("TT_Outline"), w["TT_Language"], w["TT_Theme"], w["Settings_Title"]];
        }

        private static string Arrow(Phone phone) => phone.App.Kit.W.Name("TT_CollapseSidebar");
        private static string Gear(Phone phone) => phone.App.Kit.W["Settings_Title"];

        private static Control Find(Phone phone, string name) =>
            phone.App.Side.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(b) == name);

        /// <summary>Where the lines of a button's icon are.</summary>
        private static Rect Drawn(Phone phone, string name)
        {
            var line = Find(phone, name).GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single();
            return line.Data!.Bounds.Inflate(line.StrokeThickness / 2).TransformToAABB(line.TransformToVisual(phone.Window)!.Value);
        }

        private static double[] Steps(Phone phone)
        {
            var all = Rail(phone);
            return [.. all.Zip(all.Skip(1), (a, b) => Math.Round(phone.Middle(Find(phone, b)).Y - phone.Middle(Find(phone, a)).Y))];
        }

        private Task Run(Action<Phone> test, double width, double height, bool full = false)
        {
            long id = Add("Printers", Notes.From("<P>First line of the note</P>"));
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["FullScreen"] = full ? "1" : "0" };
            return Phone.Run(Folder, phone =>
            {
                if (full) { phone.Host.Edges = new(0, 54, 0, 24); phone.App.ApplyFullScreen(); }
                phone.App.OpenPanel();
                phone.Settle();
                test(phone);
            }, width, height);
        }

        [Fact]
        public Task TheIconsBesideTheListAreLargeAndStandApart() => Run(phone =>
        {
            Assert.All(Steps(phone), step => Assert.Equal(60, step));
            Assert.InRange(Drawn(phone, Gear(phone)).Height, 31, 34);
        }, Short, Long);

        [Fact]
        public Task AFingerNeverLandsBetweenTwoOfThem() => Run(phone =>
        {
            phone.Picture("rail");   // what is where is only known once it was drawn
            foreach (string name in Rail(phone))
            {
                var button = Find(phone, name);
                var middle = phone.Middle(button);
                foreach (double off in new double[] { -29, -24, 0, 24, 29 })
                    foreach (double side in new double[] { -22, 0, 22 })
                    {
                        var hit = phone.Window.InputHitTest(new Point(middle.X + side, middle.Y + off)) as Visual;
                        Assert.True(hit != null && hit.GetSelfAndVisualAncestors().Contains(button), $"{name} at {side}, {off}");
                    }
            }
        }, Short, Long);

        [Fact]
        public Task WhereTheyStandApartTheUppermostKeepsClearOfTheArrow() => Run(phone =>
        {
            int apart = 0;
            for (double height = 600; height <= 640; height += 2)
            {
                phone.Window.Height = height;
                phone.Settle();
                if (Steps(phone)[0] < 60) continue;
                apart++;
                double gap = Drawn(phone, Rail(phone)[0]).Top - Drawn(phone, Arrow(phone)).Bottom;
                Assert.True(gap >= 27, $"{gap} at {height}");   // as much as between two of the icons
            }
            Assert.InRange(apart, 5, 20);
        }, 360, 640, full: true);

        [Fact]
        public Task OnAPhoneOnItsSideTheyMoveTogether() => Run(phone =>
        {
            Assert.All(Steps(phone), step => Assert.Equal(46, step));
            Assert.True(Drawn(phone, Rail(phone)[0]).Top - Drawn(phone, Arrow(phone)).Bottom >= 20);
            (phone.Window.Width, phone.Window.Height) = (Short, Long);
            phone.Settle();
            phone.App.OpenPanel();
            phone.Settle();
            Assert.All(Steps(phone), step => Assert.Equal(60, step));
        }, Long, Short);

        [Fact]
        public Task AboveTheKeyboardTheyMoveTogether() => Run(phone =>
        {
            phone.App.PlaceKeyboard(true, new Rect(0, 480, 412, 300));
            phone.Settle();
            Assert.All(Steps(phone), step => Assert.Equal(46, step));
            phone.App.PlaceKeyboard(false, default);
            phone.Settle();
            Assert.All(Steps(phone), step => Assert.Equal(60, step));
        }, 412, 780);

        // The list is read again and again, and the lock is drawn anew each time.
        [Theory]
        [InlineData(Short, Long)]
        [InlineData(Long, Short)]
        [InlineData(360, 720)]
        public Task TheLineAtTheTopLooksAsLargeAsTheRail(double width, double height) => Run(phone =>
        {
            phone.App.Side.Refresh();
            phone.Settle();
            double rail = Drawn(phone, Gear(phone)).Height;
            foreach (string name in new[] { Arrow(phone), phone.App.Kit.W["TT_Lock"], phone.App.Kit.W["TT_Databases"] })
                Assert.InRange(Drawn(phone, name).Height / rail, 0.8, 1.05);
        }, width, height);
    }
}
