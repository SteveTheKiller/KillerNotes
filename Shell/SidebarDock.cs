using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using KillerNotes.Controls;

namespace KillerNotes.Shell
{
    // Which side of the window the sidebar docks to: left (the default) or right. The rail stays
    // on the sidebar's inner lip, next to the editor, on either side, so the whole row is a mirror
    // image: the columns of ScaleHost and of the sidebar's own panel/rail grid flip, and the three
    // theme insets that assume a left sidebar are mirrored locally on ScaleHost.
    public partial class MainWindow
    {
        private const string SidebarSideKey = "SidebarSide";
        private bool _sidebarRight;
        private bool _sidebarMirrored;   // what the grids currently show

        // Theme insets written for a left sidebar. Mirrored copies go on ScaleHost so every
        // DynamicResource inside the row picks them up; removing them restores the theme's own.
        private static readonly string[] MirroredInsets =
            ["ContentPaneMargin", "ContentPaneInnerMargin", "SidebarPanelMargin"];

        /// <summary>Restores the saved side; call once from the constructor, after InitSidebar.</summary>
        private void InitSidebarSide()
        {
            _sidebarRight = string.Equals(App.GetSetting(SidebarSideKey), "Right", StringComparison.OrdinalIgnoreCase);
            Services.ThemeManager.ThemeChanged += ApplySidebarInsets;
            SidebarResizeGrip.Loaded += (_, _) => ApplyGripSide();
            ApplySidebarRowFlow();
            if (_sidebarRight) ApplySidebarSide();
            // A right-to-left language turns the window around, so the rows' mirroring flips with it.
            Services.LocaleManager.LocaleChanged += ApplySidebarRowFlow;
        }

        // The sidebar rows mirror with the side (MainWindow.xaml, the row template's SidebarRowFlow):
        // spines and rails hug the window's outer edge, the badges and open-tab dot the inner one.
        // The open-tab dot's inset puts its center under the M↓ badge's on each side, measured on
        // renders: the badge snaps to pixels a step differently once the row is mirrored.
        // A mirrored row also holds a fixed badge slot on its inner side, the M↓ badge's width with its
        // margins, and every line of text starts past it, so all the titles share one column. A
        // left-hand row has no slot; its snippet, date and chips step aside only for the dot.
        private const double BadgeSlot = 25, DotClearance = 20;

        // A right-to-left interface mirrors the whole window, so the default (start) side sits on the
        // window's right and a "right" sidebar on its left. A row is mirrored when the sidebar shows on
        // the window's right, which is when the side and the interface disagree. The row's text runs in
        // the interface's direction; each title and snippet keeps its own reading order inside it
        // (TextDirection.Isolate, OwnDirectionText).
        internal static FlowDirection RowFlow(bool sidebarRight, FlowDirection interfaceFlow)
            => sidebarRight != (interfaceFlow == FlowDirection.RightToLeft) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        private void ApplySidebarRowFlow()
        {
            var ui = Services.LayoutDirection.Current;
            bool m = RowFlow(_sidebarRight, ui) == FlowDirection.RightToLeft;
            var r = ScaleHost.Resources;
            r["SidebarRowFlow"] = m ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            r["SidebarTextFlow"] = ui;
            r["OpenTabDotMargin"] = new Thickness(0, 0, m ? 6 : 7, 0);
            r["OpenTabDotMarginLow"] = new Thickness(0, 0, m ? 6 : 7, 4);   // medium rows: centered on the second line
            r["NoteBadgeSlot"] = m ? BadgeSlot : 0.0;
            r["NoteLineInset"] = new Thickness(0, 1, m ? BadgeSlot : 0, 0);
            r["NoteLineInsetOpen"] = new Thickness(0, 1, m ? BadgeSlot : DotClearance, 0);
            r["NoteChipsInset"] = new Thickness(0, 0, m ? BadgeSlot : 0, 0);
            r["NoteChipsInsetOpen"] = new Thickness(0, 0, m ? BadgeSlot : DotClearance, 0);
        }

        private void SelectSidebarSide(bool right)
        {
            if (right == _sidebarRight) return;
            _sidebarRight = right;
            App.SetSetting(SidebarSideKey, right ? "Right" : "Left");
            ApplySidebarSide();
        }

        /// <summary>Alt+Shift+Left / Right. The arrow of the side the sidebar is already on
        /// collapses or expands it; the other arrow moves it there.</summary>
        private void SidebarSideShortcut(bool right)
        {
            if (right == _sidebarRight) ToggleSidebar();
            else SelectSidebarSide(right);
        }

        private void ApplySidebarSide()
        {
            // An autohide rail goes back into its column first, and leaves again on the new side (SidebarAutohide.cs).
            bool railOut = RailStaysOut;
            ShowRail();
            if (_sidebarMirrored != _sidebarRight)
            {
                MirrorColumns(ScaleHost);
                MirrorColumns(SidebarHost);
                _sidebarMirrored = _sidebarRight;
            }
            ApplyGripSide();
            ApplySidebarRowFlow();
            ApplySidebarInsets();
            // The header keeps its right inset, which lines it up with the list's scrollbar (still
            // on the right), and gains a left one to clear the grip that is now on that side.
            SidebarHeaderBlock.Margin = _sidebarRight ? new Thickness(8, 0, 8, 0) : new Thickness(0, 0, 8, 0);
            RailFlyoutAnchor.HorizontalAlignment = _sidebarRight ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            RailFlyoutAnchor.Margin = _sidebarRight ? new Thickness(0, 0, 4, 0) : new Thickness(4, 0, 0, 0);
            FlyoutPlacement.UsePane(ContentPane, _sidebarRight ? SidebarSide.Right : SidebarSide.Left);
            HideRail(railOut);
            UpdateSidebarChevron();
            // The card moves to the other side without resizing, so tabs in the title bar follow it (TitleBarTabs.cs).
            QueueTitleTabs();
        }

        /// <summary>Reverses a grid's columns and moves every child to the mirrored column.
        /// Its own inverse, which is why the applied state is tracked separately.</summary>
        private static void MirrorColumns(Grid grid)
        {
            var cols = grid.ColumnDefinitions.Cast<ColumnDefinition>().Reverse().ToList();
            int n = cols.Count;
            grid.ColumnDefinitions.Clear();
            foreach (var col in cols) grid.ColumnDefinitions.Add(col);
            foreach (UIElement child in grid.Children)
                Grid.SetColumn(child, n - Grid.GetColumn(child) - Grid.GetColumnSpan(child));
        }

        // The grip and its 1px line sit on the panel's inner edge, against the rail.
        private void ApplyGripSide()
        {
            var side = _sidebarRight ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            SidebarResizeGrip.HorizontalAlignment = side;
            if (SidebarResizeGrip.Template?.FindName("line", SidebarResizeGrip) is FrameworkElement line)
                line.HorizontalAlignment = side;
        }

        // The note card's two insets also make room for the tab strip on its side (NoteTabs.cs), so
        // the card, its bevels and its face all move together; the strip sits in that room.
        private void ApplySidebarInsets()
        {
            // While an autohide rail is away, the card has a window edge on both sides, and the same air at each.
            double beside = RailAway && Application.Current?.TryFindResource("ContentPaneMargin") is Thickness card ? card.Right - card.Left : 0;
            foreach (string key in MirroredInsets)
            {
                if (Application.Current?.TryFindResource(key) is not Thickness t) { ScaleHost.Resources.Remove(key); continue; }
                double left = key == "SidebarPanelMargin" ? t.Left : t.Left + beside;
                var inset = _sidebarRight ? new Thickness(t.Right, t.Top, left, t.Bottom) : new Thickness(left, t.Top, t.Right, t.Bottom);
                if (key == "ContentPaneMargin") PlaceTabBand(inset);
                if (key != "SidebarPanelMargin") inset = WithTabBand(inset);
                if (inset == t) ScaleHost.Resources.Remove(key);
                else if (!(ScaleHost.Resources[key] is Thickness kept && kept == inset)) ScaleHost.Resources[key] = inset;
            }
        }

        /// <summary>The family rail order (RailOrder.cs): the App Settings gear, theme, language
        /// and shortcuts hold the rail's corner, the gear outermost, and the other rail buttons
        /// can be dragged into any order.</summary>
        private void InitRailOrder()
        {
            Controls.FlyoutPlacement.CloseOnSecondRightClick(SidebarRail);
            RailOrder.Attach(RailStack,
                new FrameworkElement[] { SettingsButton, ThemeButton, LangButton, ShortcutsRailBtn },
                new FrameworkElement[]
                {
                    OrganizeRailBtn, LibraryRailBtn,
                    KalcRailBtn, SketchRailBtn, DictationRailBtn, FindRailBtn, DensityBtn,
                    LineNumBtn, OutlineRailBtn, GraphRailBtn,
                },
                App.GetSetting("RailOrder"), value => App.SetSetting("RailOrder", value));
        }

        // The rail's right-click menu selects the sidebar's docking side. Its buttons keep their own.
        private void SidebarRail_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            for (var node = e.OriginalSource as DependencyObject; node != null && !ReferenceEquals(node, sender);
                 node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
                if (node is ButtonBase) return;

            // The rail's card (Shell/NoteCards.cs): one checked tile per side, the kit's side glyphs, then Autohide rail, and
            // the rail's three sizes (RailSizes.cs).
            // A right-to-left interface mirrors the window, so the "left" side shows on the right: the
            // glyph and the key go by the side you see, and the right-to-left strings files already
            // name Str_Sidebar_Left as the right.
            bool mirrored = FlowDirection == FlowDirection.RightToLeft;
            var menu = NoteCards.Build(Loc("Str_Sidebar"), new[] { false, true }.Select(right =>
            {
                var side = right ? SidebarSide.Right : SidebarSide.Left;
                bool onScreenRight = right != mirrored;
                return new KillerFamily.Controls.CardTile((onScreenRight ? SidebarSide.Right : SidebarSide.Left).TileGlyph(),
                    Loc(side.StringKey()), onScreenRight ? "Alt+Shift+Right" : "Alt+Shift+Left", () => SelectSidebarSide(right))
                    { Checked = right == _sidebarRight, Icon = (onScreenRight ? SidebarSide.Right : SidebarSide.Left).TileIcon() };
            }).Append(new KillerFamily.Controls.CardTile("\uE77A", Loc("Str_Sidebar_AutohideRail"), null, ToggleRailAutohide) { Checked = RailAutohides }), RailSizes.Tiles(Loc));
            menu.PreviewKeyDown += (_, press) => { if (RailSizes.HandleKey(press)) menu.IsOpen = false; };
            Autohide.KeepFor(menu);
            menu.PlacementTarget = (UIElement)sender;
            menu.IsOpen = true;
            e.Handled = true;
        }
    }
}
