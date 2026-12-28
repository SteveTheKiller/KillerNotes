using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    public partial class MainWindow
    {
        private bool _titleSearchExpanded = true;
        private bool _titleSearchAutoHide;
        private bool _titleSearchCrowded;   // folded by FitTitleSearch to leave the tabs room, not by hand

        private const double SearchWidest = 308, SearchNarrowest = 200, SearchFolded = 30;

        /// <summary>Where the whole hint doesn't fit, its shortcut goes before a word does. The tooltip always has both.</summary>
        private void FitSearchHint()
        {
            string hint = Loc("Str_SearchPlaceholder");
            double room = _titleSearchWidth - 12;   // the field's edge and the gap after the hint
            foreach (var part in new FrameworkElement[] { SearchIconButton, SearchFilterBtn, SidebarReplaceBtn })
                room -= part.Width + part.Margin.Left + part.Margin.Right;
            int shortcut = hint.LastIndexOf('(');
            if (shortcut > 0 && TextWidth(SearchBox, hint, SearchBox.FontFamily, FontWeights.Normal, SearchBox.FontSize) > room)
                hint = hint.Substring(0, shortcut).TrimEnd();
            if (SearchHint.Text != hint) SearchHint.Text = hint;
        }

        /// <summary>Whether the search is an icon, hidden by hand or folded for the tabs. The menus then offer to show it.</summary>
        private bool TitleSearchHides => _titleSearchAutoHide || (_titleSearchCrowded && !_titleSearchExpanded);

        private bool TitleSearchInUse => _titleSearchExpanded
            && (!string.IsNullOrEmpty(SearchBox.Text) || _sidebarReplaceOpen || IsTitleSearchTarget(Keyboard.FocusedElement as DependencyObject));

        /// <summary>Gives the search the width the open tabs leave it (TitleBarTabs.cs). One in use keeps its own.</summary>
        private void FitTitleSearch()
        {
            if (_titleSearchAutoHide)
            {
                _titleSearchCrowded = false;
                return;
            }
            if (TitleSearchInUse) return;
            double width = TitleSearchFit(fold: true);
            _titleSearchCrowded = width == SearchFolded;
            if (_titleSearchExpanded == _titleSearchCrowded) SetTitleSearchExpanded(!_titleSearchCrowded);
            else if (_titleSearchWidth != width) SetTitleSearchWidth(width);
        }

        // The width the search has or is on its way to. The tabs are placed beside this one.
        private double _titleSearchWidth = SearchWidest;

        private void SetTitleSearchWidth(double width, bool animate = false)
        {
            double from = TitleNoteSearch.ActualWidth;
            _titleSearchWidth = width;
            FitSearchHint();
            TitleNoteSearch.BeginAnimation(WidthProperty, null);
            TitleNoteSearch.Width = width;
            if (!animate || !Controls.Anim.Enabled || !TitleNoteSearch.IsVisible || from <= 0) return;
            var slide = new DoubleAnimation(from, width, Controls.Anim.Length(Controls.Anim.GrowMs))
            {
                EasingFunction = Controls.Anim.SlideEase, FillBehavior = FillBehavior.Stop
            };
            TitleNoteSearch.BeginAnimation(WidthProperty, slide);
        }

        private void InitTitleSearch()
        {
            _titleSearchAutoHide = App.GetSetting("TitleSearchCollapsed") == "1";
            SetTitleSearchExpanded(!_titleSearchAutoHide);
            this.AddHandler(UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler((_, e) =>
            {
                if (!IsTitleSearchTarget(e.OriginalSource as DependencyObject)) CollapseEmptyTitleSearch();
            }), handledEventsToo: true);
#if NET48
            AddHandler(Keyboard.LostKeyboardFocusEvent,
                new KeyboardFocusChangedEventHandler((_, _) => QueueTitleSearchAutoHide()), handledEventsToo: true);
#else
            AddHandler(LostFocusEvent, (_, _) => QueueTitleSearchAutoHide(), handledEventsToo: true);
#endif
            SearchBox.TextChanged += (_, _) => QueueTitleSearchAutoHide();
            Deactivated += (_, _) => CollapseEmptyTitleSearch();
        }

        private void SetTitleSearchExpanded(bool expanded, bool persist = false)
        {
            bool moveFocus = !expanded && (SearchBox.IsKeyboardFocusWithin || SidebarReplaceBox.IsKeyboardFocusWithin
                || SearchFilterBtn.IsKeyboardFocusWithin || SidebarReplaceBtn.IsKeyboardFocusWithin);
            bool opened = expanded && !_titleSearchExpanded;
            _titleSearchExpanded = expanded;
            SearchFieldContent.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            SearchFilterBtn.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            SidebarReplaceBtn.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            // Folded or unfolded for the tabs, it moves with them, at once.
            bool animate = IsLoaded && !_titleSearchCrowded;
            if (!expanded) SetTitleSearchWidth(SearchFolded, animate);
            else if (opened) SetTitleSearchWidth(TitleSearchFit(fold: false), animate);
            if (!expanded) SetSidebarReplaceOpen(false);
            if (moveFocus) SearchIconButton.Focus();
            if (persist)
            {
                _titleSearchAutoHide = !expanded;
                App.SetSetting("TitleSearchCollapsed", expanded ? "0" : "1");
            }
        }

        private void CollapseEmptyTitleSearch()
        {
            if (!_titleSearchExpanded || !string.IsNullOrEmpty(SearchBox.Text)) return;
            if (_titleSearchAutoHide) SetTitleSearchExpanded(false);
            else QueueTitleTabs();   // left empty, it goes back to the width the tabs leave it
        }

        private void QueueTitleSearchAutoHide()
        {
            if (!_titleSearchExpanded || !string.IsNullOrEmpty(SearchBox.Text)) return;
            // Wait for focus to reach another search control or its popup before deciding.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!IsTitleSearchTarget(Keyboard.FocusedElement as DependencyObject)) CollapseEmptyTitleSearch();
            }), DispatcherPriority.Input);
        }

        private bool IsTitleSearchTarget(DependencyObject? target)
        {
            for (var current = target; current != null;
                current = current is Visual ? VisualTreeHelper.GetParent(current) ?? LogicalTreeHelper.GetParent(current)
                    : LogicalTreeHelper.GetParent(current))
            {
                if (current == TitleNoteSearch || current == SidebarReplaceRow || current == TitleSearchFlyout) return true;
                if (current is ContextMenu menu) return IsTitleSearchTarget(menu.PlacementTarget);
            }
            return false;
        }

        private void SearchIcon_Click(object sender, RoutedEventArgs e) => FocusSearch();

        private void SearchBarVisibility_Click(object sender, RoutedEventArgs e)
        {
            // Folded for the tabs, it only has to open. There is nothing hidden to remember.
            if (_titleSearchCrowded && !_titleSearchExpanded) { FocusSearch(); return; }
            SetTitleSearchExpanded(_titleSearchAutoHide, persist: true);
            if (_titleSearchExpanded)
                Dispatcher.BeginInvoke(new Action(FocusSearch), DispatcherPriority.Input);
            else
                SearchIconButton.Focus();
        }
    }
}
