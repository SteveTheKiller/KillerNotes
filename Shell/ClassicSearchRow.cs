using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerNotes.Services;

// ============================================================
// 98SE's note search lives in the sidebar. A navy Win98 caption is 18px of title and window buttons
// with no edit field in it, so the note search, its filter button and its replace button were
// squeezed into it and drawn broken. On 98SE they move into ClassicSearchBand at the top of the
// sidebar, with the replace row and its flyout backing, and the sidebar starts under them
// (ApplySidebarInsets). With the tabs on top the field stands level with the tabs, so the search
// and the tabs read as one toolbar row; otherwise the note card runs straight up to the caption.
// The search folds away with the sidebar, and F3 expands it again (FocusSearch). Every other theme
// keeps the search in the caption.
// ============================================================
namespace KillerNotes.Shell
{
    public partial class MainWindow
    {
        /// <summary>The search's slot without tabs beside it: the selected tab's height, so the 24px field and
        /// New note land on the same rows whether the tabs are on top or not.</summary>
        private const double ClassicSearchFieldHeight = 25;

        private Panel? _searchCaptionParent;
        private bool _searchInSidebar;

        /// <summary>BuildTitleBarTabs' hook: places the search now and again on every theme change.</summary>
        private void BuildClassicSearchRow()
        {
            ApplySidebarInsets();
            ThemeManager.ThemeChanged += () => Dispatcher.BeginInvoke(new Action(ApplySidebarInsets), DispatcherPriority.Loaded);
        }

        /// <summary>True when 98SE's tabs on top share the search's row.</summary>
        private bool ClassicSearchBesideTabs() =>
            NoteTabBar.IsShown && !NoteTabBar.TabsAtBottom && NoteTabBar.Band.ActualHeight > 0;

        /// <summary>The sidebar's top inset under the search. The field sits one row down from the top
        /// inset, where the selected tab's top edge is. Beside the tabs the sidebar then starts level with
        /// the card's raised edge, three rows under the tab band (NoteTabs.RetroStrip.cs); without them it
        /// starts the same distance under the field, so New note lands on the same line either way.</summary>
        private Thickness UnderClassicSearch(Thickness inset)
        {
            double room = ClassicSearchBesideTabs() ? TabBandRoom() : ClassicSearchFieldHeight;
            return new Thickness(inset.Left, inset.Top + room + 3, inset.Right, inset.Bottom);
        }

        /// <summary>ApplySidebarInsets' first step: puts the search in the caption or at the top of the sidebar.</summary>
        private void PlaceClassicSearch()
        {
            bool classic = ThemeManager.Current == Theme.SE98;
            _searchCaptionParent ??= TitleSearchSlot.Parent as Panel;
            // A hidden search bar takes its whole row with it here: no icon is left in the sidebar, and the
            // sidebar starts at the top. F3 brings the row back while it is in use (TitleSearch.cs).
            _searchInSidebar = classic && _titleSearchExpanded;
            Panel? destination = classic ? ClassicSearchBand : _searchCaptionParent;
            if (destination == null) return;
            ClassicSearchBand.Visibility = _searchInSidebar && !_sidebarCollapsed ? Visibility.Visible : Visibility.Collapsed;
            // The flyout backing first, so it stays under the slot and the replace row as it does in the caption.
            foreach (FrameworkElement part in new FrameworkElement[] { TitleSearchFlyoutHost, TitleSearchSlot, SidebarReplaceRow })
            {
                if (ReferenceEquals(part.Parent, destination)) continue;
                (part.Parent as Panel)?.Children.Remove(part);
                destination.Children.Add(part);
            }
            if (classic)
            {
                // Over the sidebar's column, one row down from the band's top, where the selected tab's top edge is.
                Grid.SetColumn(ClassicSearchBand, Grid.GetColumn(SidebarHost));
                double top = Application.Current?.TryFindResource("ContentPaneMargin") is Thickness pane ? pane.Top : 0;
                // It ends where the icon rail starts, or its last button runs under the rail's arrow.
                var margin = new Thickness(_sidebarRight ? RailW : 0, top + 1, _sidebarRight ? 0 : RailW, 0);
                if (ClassicSearchBand.Margin != margin) ClassicSearchBand.Margin = margin;
                TitleSearchSlot.Height = ClassicSearchBesideTabs() ? TabBandRoom() : ClassicSearchFieldHeight;
                // On the face the field lines up with the sidebar under it instead of indenting past a wordmark.
                // It fills the row, so its buttons stay inside a narrow sidebar.
                foreach (var row in new FrameworkElement[] { TitleNoteSearch, SidebarReplaceRow })
                {
                    row.Width = double.NaN;
                    row.HorizontalAlignment = HorizontalAlignment.Stretch;
                    row.Margin = new Thickness(4, 0, 4, 0);
                }
                TitleSearchFlyoutHost.Margin = new Thickness(0);
            }
            else
            {
                TitleSearchSlot.SetResourceReference(HeightProperty, "TitleBarHeight");
                // Back from the sidebar it has no width of its own; otherwise it keeps the one the tabs left it (TitleSearch.cs).
                if (!_titleSearchExpanded) TitleNoteSearch.Width = SearchFolded;
                else if (double.IsNaN(TitleNoteSearch.Width)) TitleNoteSearch.Width = SearchWidest;
                SidebarReplaceRow.Width = SearchWidest;
                foreach (var row in new FrameworkElement[] { TitleNoteSearch, SidebarReplaceRow })
                {
                    row.HorizontalAlignment = HorizontalAlignment.Left;
                    row.Margin = new Thickness(12, 0, 8, 0);
                }
                TitleSearchFlyoutHost.Margin = new Thickness(8, 0, 0, 0);
            }
        }
    }
}
