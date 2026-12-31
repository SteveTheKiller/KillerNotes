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
            return [w["TT_Databases"], w["TT_Lock"], w.Name("TT_CalcRail"), w.Name("TT_SketchRail"), w["Dict_Title"], w.Name("TT_FindRail"), w.Name("TT_Outline"), w["TT_Language"], w["TT_Theme"], w["Settings_Title"]];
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

        private Task Run(Action<Phone> test, double width, double height, bool full = false, string theme = "Dark", string language = "EnUS")
        {
            long id = Add("Printers", Notes.From("<P>First line of the note</P>"));
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["FullScreen"] = full ? "1" : "0", ["Theme"] = theme, ["Locale"] = language };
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
            for (double height = 724; height <= 764; height += 2)
            {
                phone.Window.Height = height;
                phone.Settle();
                if (Steps(phone)[0] < 60) continue;
                apart++;
                double gap = Drawn(phone, Rail(phone)[0]).Top - Drawn(phone, Arrow(phone)).Bottom;
                Assert.True(gap >= 27, $"{gap} at {height}");   // as much as between two of the icons
            }
            Assert.InRange(apart, 5, 20);
        }, 360, 764, full: true);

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

        [Theory]
        [InlineData("Dark", true)]
        [InlineData("Light", true)]
        [InlineData("TrashPolka", true)]
        [InlineData("98SE", false)]
        public Task EveryButtonInThePanelIsCutFromPaperAndNoneIsCutOff(string theme, bool isCut)
        {
            Add("Van checklist", Notes.From("<P>First line of the note</P>"));
            return Run(phone =>
            {
                var w = phone.App.Kit.W;
                var buttons = phone.App.Side.GetVisualDescendants().OfType<Tap>().Where(b => b.IsEffectivelyVisible).ToArray();
                Assert.True(buttons.Length >= Rail(phone).Length + 7);
                Assert.All(buttons, b => Assert.Equal(isCut, b.GetVisualDescendants().OfType<Cut>().Any()));
                Assert.DoesNotContain(phone.App.GetVisualDescendants().OfType<Cut>(), one => !one.GetVisualAncestors().Contains(phone.App.Side));

                var open = buttons.Single(b => Avalonia.Automation.AutomationProperties.GetItemStatus(b) == w["Db_FlagActive"]);
                Assert.Equal(isCut, open.BorderBrush is Avalonia.Media.ISolidColorBrush { Color.A: 0 });   // filled, without a line
                var rest = open.Background;
                open.IsMarked = true;
                Assert.NotSame(rest, open.Background);
                if (!isCut) return;

                // Those that touch each other or the panel's edge stay inside their place.
                foreach (string name in Rail(phone).Concat([Arrow(phone), w["TT_SearchFilters"]]))
                    foreach (var corner in Corners(Find(phone, name)))
                        Assert.True(new Rect(Find(phone, name).Bounds.Size).Contains(corner), $"{name} {corner}");
                // The list cuts off what reaches past it, and two rows never touch.
                var rows = buttons.Where(b => b.FindAncestorOfType<HoldTap>() != null).OrderBy(b => phone.Middle(b).Y).ToArray();
                Assert.Equal(2, rows.Length);
                var list = rows[0].FindAncestorOfType<Scroller>()!;
                Rect Piece(Control row)
                {
                    var corners = Corners(row).Select(c => row.TranslatePoint(c, list)!.Value).ToArray();
                    return new(new Point(corners.Min(c => c.X), corners.Min(c => c.Y)), new Point(corners.Max(c => c.X), corners.Max(c => c.Y)));
                }
                Assert.All(rows, row => Assert.True(Piece(row).X >= 0 && Piece(row).Right <= list.Bounds.Width, $"{Piece(row)}"));
                Assert.True(Piece(rows[0]).Bottom <= Piece(rows[1]).Top);
                Control make = Find(phone, w["Card_NewNote"]), more = Find(phone, w["TT_NewMenu"]);
                Assert.True(Corners(make).Max(c => make.TranslatePoint(c, phone.Window)!.Value.X) < Corners(more).Min(c => more.TranslatePoint(c, phone.Window)!.Value.X));
            }, Short, Long, theme: theme);
        }

        private static Point[] Corners(Control button)
        {
            var inset = button.GetVisualDescendants().OfType<Cut>().Single().GetValue(Cut.InsetProperty);
            return [.. Cut.Corners(((Panel)button.Parent!).Children.IndexOf(button), button.Bounds.Width - inset.Left - inset.Right, button.Bounds.Height - inset.Top - inset.Bottom).Select(c => c + new Point(inset.Left, inset.Top))];
        }

        // Three of the icons more than fit, as on a small phone on its side.
        [Theory]
        [InlineData("Dark", true)]
        [InlineData("98SE", false)]
        public Task ARailThatDoesNotFitScrollsOnItsOwnAndFadesWhereItGoesOn(string theme, bool fades) => Run(phone =>
        {
            var rail = Find(phone, Gear(phone)).FindAncestorOfType<Scroller>()!;
            Assert.True(rail.Extent.Height > rail.Viewport.Height);
            Assert.Equal((false, fades), Faded(rail));
            rail.ScrollToEnd();
            phone.Settle();
            Assert.Equal((fades, false), Faded(rail));
            Assert.Equal((0, 0), (rail.ShadowAbove, rail.ShadowBelow));
        }, 640, 312, theme: theme);

        [Fact]
        public Task ARailThatFitsHasNoFade() => Run(phone => Assert.Equal((false, false), Faded(Find(phone, Gear(phone)).FindAncestorOfType<Scroller>()!)), Short, Long);

        /// <summary>Whether what scrolls is gone at the upper and at the lower edge.</summary>
        private static (bool, bool) Faded(Scroller rail) => rail.OpacityMask is Avalonia.Media.IGradientBrush mask
            ? (mask.GradientStops[0].Color.A < 128, mask.GradientStops[^1].Color.A < 128) : (false, false);

        // A box of the same size is not the same size to the eye: a chevron leaves more of it empty than a gear.
        // The list is read again and again, and the lock is drawn anew each time.
        [Theory]
        [InlineData(Short, Long, false)]
        [InlineData(Short, Long, true)]
        [InlineData(Long, Short, false)]
        [InlineData(360, 720, false)]
        public Task EveryIconLooksAsLargeAsTheGear(double width, double height, bool locked) => Run(phone =>
        {
            for (int turn = 0; turn < 2; turn++)
            {
                double gear = Longest(Gear(phone));
                Assert.InRange(gear, 32, 34);
                foreach (string name in new[] { Arrow(phone), phone.App.Kit.W["TT_Lock"], phone.App.Kit.W["TT_Databases"] })
                    Assert.True(Math.Abs(Longest(name) - gear) < 1, $"{name} is {Longest(name)} and the gear {gear}");
                if (locked) NoteStore.SetPassword("test-password-1");
                phone.App.Side.Refresh();
                phone.Settle();
            }
            double Longest(string name) => Math.Max(Drawn(phone, name).Width, Drawn(phone, name).Height);
        }, width, height);

        // The icon and the name, which have to be as large as they can get.
        private static Rect FullName(Phone phone)
        {
            var full = phone.App.Kit.Brand(48, 20, 9);
            full.Measure(Size.Infinity);
            var brand = Find(phone, phone.App.Kit.W["TT_About"]).GetVisualDescendants().OfType<Image>().First().GetVisualParent<StackPanel>()!;
            var name = new Rect(brand.Bounds.Size).TransformToAABB(brand.TransformToVisual(phone.Window)!.Value);
            Assert.Equal(full.DesiredSize.Width, name.Width, 1.0);
            return name;
        }

        // Upright the name stands below a camera in the middle, and the icons under it with the books on top. On its side they scroll.
        [Theory]
        [InlineData("Dark", "EnUS")]
        [InlineData("Light", "EnUS")]
        [InlineData("Dark", "Ar")]
        public Task TheBooksAndTheLockAreTheFirstIconsBesideTheList(string theme, string language)
        {
            NoteStore.AddGroup("Clients");
            NoteStore.SetNoteGroup(Add("Van checklist", Notes.From("<P>First line of the note</P>")), "Clients");
            return Run(phone =>
            {
                phone.Host.Edges = new(0, 54, 0, 24);
                phone.Host.Hole = new Rect(180, 0, 50, 54);
                phone.App.Settings["FullScreen"] = "1";
                phone.App.ApplyFullScreen();
                phone.Settle();
                var w = phone.App.Kit.W;
                var stack = Find(phone, Gear(phone)).GetVisualParent<StackPanel>()!;
                Assert.Equal(Rail(phone), stack.Children.Select(Avalonia.Automation.AutomationProperties.GetName));
                Assert.All(Steps(phone), step => Assert.Equal(60, step));
                phone.Picture($"railbooks-{theme}-{language}-upright");
                Assert.False(FullName(phone).Intersects(phone.Host.Hole!.Value));

                phone.Host.Hole = null;
                (phone.Window.Width, phone.Window.Height) = (914, 411);
                phone.App.ApplyFullScreen();
                phone.Settle();
                phone.App.OpenPanel();
                phone.Settle();
                phone.Picture($"railbooks-{theme}-{language}-top");
                var rail = Find(phone, Gear(phone)).FindAncestorOfType<Scroller>()!;
                Assert.Equal((false, true), Faded(rail));
                rail.ScrollToEnd();
                phone.Settle();
                phone.Picture($"railbooks-{theme}-{language}-end");
                Assert.Equal((true, false), Faded(rail));

                phone.Tap(phone.Middle(Find(phone, w["Settings_Title"])));
                Assert.IsType<SettingsPage>(phone.App.Front);
            }, 411, 914, theme: theme, language: language);
        }

        /// <summary>Ways to hold a phone in full screen. A camera at the side is where Android has it, from the left of the screen.</summary>
        public enum Held { OnItsSide, OnItsOtherSide, WithButtonsAtTheSide, WithACameraInTheCorner }

        [Theory]
        [InlineData(Held.OnItsSide, "EnUS")]
        [InlineData(Held.OnItsOtherSide, "EnUS")]
        [InlineData(Held.OnItsSide, "Ar")]
        [InlineData(Held.OnItsOtherSide, "Ar")]
        [InlineData(Held.WithButtonsAtTheSide, "EnUS")]
        [InlineData(Held.WithACameraInTheCorner, "EnUS")]
        public Task OnItsSideTheNameStandsAtTheEdge(Held held, string language) => Run(phone =>
        {
            (phone.Host.Edges, phone.Host.SideHole) = held switch
            {
                Held.OnItsSide => (new Thickness(54, 0, 0, 24), new Rect(0, 217, 54, 50)),
                Held.OnItsOtherSide => (new Thickness(0, 0, 54, 24), new Rect(Long - 54, 217, 54, 50)),
                Held.WithButtonsAtTheSide => (new Thickness(54, 0, 0, 0), (Rect?)null),
                _ => (new Thickness(54, 0, 0, 24), new Rect(0, 10, 54, 50)),
            };
            phone.App.Settings["FullScreen"] = "1";
            phone.App.ApplyFullScreen();
            phone.Settle();
            phone.Picture($"head-{held}-{language}");
            var name = FullName(phone);
            // Clear of the round corner of the screen, and of what lies over that corner.
            double from = language == "Ar" ? Long - name.Right : name.Left;
            Assert.Equal(held is Held.OnItsSide or Held.OnItsOtherSide ? 22 : 76, from, 0.6);

            // Nothing else of the panel lies under the camera, the notes neither.
            if (phone.Host.SideHole is not { } camera) return;
            foreach (var part in phone.App.Side.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c is TextBlock { Text.Length: > 0 } or Avalonia.Controls.Shapes.Path or Image or HoldTap))
            {
                var place = new Rect(part.Bounds.Size).TransformToAABB(part.TransformToVisual(phone.Window)!.Value);
                Assert.False(place.Intersects(camera), $"{part} {place} is under the camera");
            }
        }, Long, Short, language: language);
    }
}
