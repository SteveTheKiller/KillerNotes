using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    // 1.8.0 card and tab changes: a tab carries its note's title color and format, the Width flyout is one row of
    // four tiles, and the note card's palette sits under its header instead of behind a Color tile.
    [Collection("Application resources")]
    public sealed class CardPolishTests
    {
        [Fact]
        public void ATabCarriesItsNotesTitleColorAndFormatInItsTip()
        {
            var tab = new NoteTabSet().Open(3);
            tab.Title = "Groceries";
            Assert.False(tab.HasTitleColor);
            Assert.Null(tab.TitleBrush);

            tab.TitleColor = "#FF8800";
            tab.IsMarkdown = true;
            Assert.True(tab.HasTitleColor);
            Assert.Equal(Color.FromRgb(0xFF, 0x88, 0x00), Assert.IsType<SolidColorBrush>(tab.TitleBrush).Color);
            Assert.Equal("Groceries\n" + LocaleManager.Loc("Str_Card_Markdown"), tab.TabTip);

            tab.TitleColor = "not a color";
            Assert.Null(tab.TitleBrush);
            tab.TitleColor = null!;
            Assert.False(tab.HasTitleColor);
        }

        [Theory]
        [InlineData(true, "Str_Card_Markdown")]
        [InlineData(false, "Str_Card_Rich")]
        public void TheTabCardsFormatMarkIsNamedForTheFormat(bool markdown, string key) => Sta.RunApplication(() =>
        {
            var mark = MainWindow.FormatMark(markdown);
            Assert.Equal(LocaleManager.Loc(key), AutomationProperties.GetName(mark));
            Assert.Equal(LocaleManager.Loc(key), mark.ToolTip);
        });

        [Fact]
        public void TheWidthFlyoutIsOneRowOfFourTilesWithTheCurrentWidthOn() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            typeof(MainWindow).GetMethod("FillEditorCard", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(window, new object[] { false, false, false });
            var card = (ContextMenu)window.FindName("EditorCard");
            var rows = Assert.IsType<KillerFamily.Controls.CardTile>(NoteCards.Find(card, "width")).Flyout!;
            var slot = Assert.IsAssignableFrom<MenuItem>(Assert.Single(rows));
            var tiles = NoteCards.ButtonsIn(slot).ToList();
            Assert.Equal(new[] { "Str_PW_Full", "Str_PW_Wide", "Str_PW_Medium", "Str_PW_Narrow" }.Select(LocaleManager.Loc),
                tiles.Select(t => AutomationProperties.GetName(t)));
            Assert.All(tiles, t => Assert.Equal(1, Assert.IsType<System.Windows.Controls.Primitives.UniformGrid>(VisualTreeHelper.GetParent(t) ?? t.Parent).Rows));
            Assert.Single(tiles.Select(t => t.Parent).Distinct());
            Assert.DoesNotContain(rows, r => r is MenuItem { Header: TextBlock });
        });

        [Fact]
        public void TheNoteCardShowsItsPaletteUnderTheHeaderWithADividerAndNoColorTile() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            long id = NoteStore.Create("Palette");
            var target = new Button();
            var owner = new Window { Content = target, Width = 160, Height = 80, ShowInTaskbar = false };
            owner.Show();
            var menu = (ContextMenu)window.FindName("NoteCard");
            try
            {
                host.ShowNoteCard(new[] { id }, target, false);
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                Assert.IsType<KillerFamily.Controls.SwatchRow>(((MenuItem)menu.Items[1]).Header);
                Assert.IsType<Separator>(menu.Items[2]);
                Assert.Null(NoteCards.Find(menu, "color"));
                Assert.Equal(LocaleManager.Loc("Str_Card_Color"), AutomationProperties.GetName((MenuItem)menu.Items[1]));
                // The palette and its picker stay on one line.
                var row = (KillerFamily.Controls.SwatchRow)((MenuItem)menu.Items[1]).Header;
                menu.UpdateLayout();
                var tops = row.Children.OfType<Button>().Select(b => Math.Round(b.TranslatePoint(new Point(0, b.ActualHeight / 2), row).Y)).Distinct();
                Assert.Single(tops);
            }
            finally { menu.IsOpen = false; owner.Close(); }
        });

        [Fact]
        public void TheGroupCardShowsItsPaletteUnderTheHeaderWithADividerAndNoColorTile() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            NoteStore.AddGroup("Palette group");
            var target = new Button();
            var owner = new Window { Content = target, Width = 160, Height = 80, ShowInTaskbar = false };
            owner.Show();
            var menu = (ContextMenu)window.FindName("GroupCard");
            try
            {
                host.ShowGroupCard("Palette group", 0, target, false);
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                Assert.IsType<KillerFamily.Controls.SwatchRow>(((MenuItem)menu.Items[1]).Header);
                Assert.IsType<Separator>(menu.Items[2]);
                Assert.Null(NoteCards.Find(menu, "color"));
                Assert.Equal(LocaleManager.Loc("Str_Card_Color"), AutomationProperties.GetName((MenuItem)menu.Items[1]));
                var row = (KillerFamily.Controls.SwatchRow)((MenuItem)menu.Items[1]).Header;
                menu.UpdateLayout();
                var tops = row.Children.OfType<Button>().Select(b => Math.Round(b.TranslatePoint(new Point(0, b.ActualHeight / 2), row).Y)).Distinct();
                Assert.Single(tops);
            }
            finally { menu.IsOpen = false; owner.Close(); }
        });
    }
}
