using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;   // DragDeltaEventArgs / DragCompletedEventArgs (Thumb)
using System.Windows.Media;
using System.Windows.Media.Animation;
using KillerNotes.Controls;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    // Sidebar collapse (chevron button / F9), KillerPDF-style: collapsing shrinks the
    // column to a slim strip with just the expand chevron; the chosen width comes back
    // on expand. State persists across runs.
    public partial class MainWindow
    {
        private bool _sidebarCollapsed;
        // The user's chosen sidebar width in SCREEN px (scale-independent), set by dragging alone: at a large
        // app size the column can be wider than it (PanelMinLogical). The column's
        // logical width is this divided by the app scale (AppScale.cs), so the sidebar keeps
        // the same on-screen width when the whole UI is zoomed instead of widening and sliding
        // the icon rail out from under the cursor.
        private double _sidebarBaseWidth = SidebarDefaultWidth;

        // First-run sidebar width and the drag bounds, all in SCREEN px. The dragged width is
        // remembered across runs in the "SidebarFullWidth" setting. All of them include the medium rail, whatever
        // size it has now, so the list keeps its width when the rail takes another one.
        // Until 2.0.2 the setting was "SidebarWidth", with a rail of 24.
        private const double SidebarDefaultWidth = 308;
        private const double SidebarMinWidth = 238;
        private const double SidebarMaxWidth = 488;
        private const double MediumRail = 32;

        // Rail column width, LOGICAL units (scales with the app zoom). Kept tight to the
        // RailButtons + their 2px inset so the strip hugs the icons instead of
        // scaling empty air at high zoom - at 176% every spare logical unit is visible.
        private static double RailW => RailSizes.Width;

        /// <summary>What the rail takes more than the medium one, or less, in logical units.</summary>
        private static double RailExtra => RailW - MediumRail;

        /// <summary>
        /// The least the sidebar takes in logical units, so past it the sidebar grows with the zoom instead of cutting
        /// anything off: the New note button with its word, the date of an open note inside a group, and the group names
        /// that show in full at 100%. The sort button goes under New note (SidebarToolbar_SizeChanged), and a date
        /// further in wraps.
        /// </summary>
        private double PanelMinLogical()
        {
            // Around a date: the group's bar and indent, the open note's dot, the scroll bar and the rail.
            const double AroundDate = 98;
            double sides = SidebarHeaderBlock.Margin.Left + SidebarHeaderBlock.Margin.Right
                + (ScaleHost.TryFindResource("SidebarPanelMargin") is Thickness t ? t.Left + t.Right : 8);
            var dates = TryFindResource("SidebarFont") as FontFamily ?? FontFamily;
            double least = Math.Max(NewNoteWidth() + sides + MediumRail,
                TextWidth(this, "2028-08-08 08:08", dates, FontWeights.Normal, 10) + AroundDate);
            // No wider than at 100%, where the user sets the width and a longer name ends in dots.
            return Math.Ceiling(Math.Max(least, Math.Min(GroupNamesWidth(), _sidebarBaseWidth))) + RailExtra;
        }

        private double _groupNamesWidth;   // as the sidebar was last sized for

        /// <summary>The width the longest group name needs with everything beside it.</summary>
        private double GroupNamesWidth()
        {
            // The group's bar, the arrow, the gaps, the scroll bar, the panel's edges and the rail.
            const double Around = 96;
            var font = TryFindResource("HeaderFont") as FontFamily ?? FontFamily;
            var weight = TryFindResource("HeaderFontWeight") is FontWeight w ? w : FontWeights.Normal;
            double size = TryFindResource("HeaderFontSize") is double d ? d : 20, widest = 0, around = Around;
            if (TryFindResource("PlainStrokeBrush") != null && !SystemParameters.HighContrast)   // on a stroke, larger (NameOnStroke.cs)
            {
                size *= Controls.NameOnStroke.Larger;
                around += Controls.NameOnStroke.FromArrow + Controls.NameOnStroke.After;
            }
            foreach (object row in _sidebarItems)
                if (row is Models.GroupHeader g)
                    widest = Math.Max(widest, g.GutterWidth + TextWidth(this, g.Name, font, weight, size)
                        + (g.Count == 0 ? 0 : Math.Max(18, 12 + TextWidth(this, g.CountDisplay, FontFamily, FontWeights.Normal, 10))));
            return _groupNamesWidth = widest == 0 ? 0 : widest + around;
        }

        /// <summary>After the list was filled: another width only when the group names need one.</summary>
        private void FitSidebarToGroups()
        {
            double was = _groupNamesWidth;
            if (!_sidebarCollapsed && Math.Abs(GroupNamesWidth() - was) > 0.5) RefreshSidebarWidth();
        }

        /// <summary>Expanded sidebar column width in logical units for scale s: the
        /// remembered on-screen width, floored so everything in it fits.</summary>
        private double ExpandedLogicalWidth(double s) => Math.Max(_sidebarBaseWidth / s + RailExtra, PanelMinLogical());

        /// <summary>The sort button drops to its own row when New note with its word cannot share one with it, and
        /// comes back the moment it can.</summary>
        private void SidebarToolbar_SizeChanged(object sender, SizeChangedEventArgs e) => WrapSidebarToolbar();

        private void WrapSidebarToolbar()
        {
            if (SortBtns.ActualWidth <= 0 || SidebarToolbar.ActualWidth <= 0) return;
            bool wrap = SidebarToolbarWraps(SidebarToolbar.ActualWidth, NewNoteWidth(), SortBtns.ActualWidth);
            if (wrap == (Grid.GetRow(SortBtns) == 1)) return;
            if (wrap)
            {
                Grid.SetRow(SortBtns, 1);
                Grid.SetColumn(SortBtns, 0);
                Grid.SetColumnSpan(SortBtns, 2);
                SortBtns.HorizontalAlignment = HorizontalAlignment.Left;
                SortBtns.Margin = new Thickness(-8, 8, 0, 0);   // cancels SortBtn's 8px lead-in
                SortBtns.Height = NewNoteBtn.Height;   // its own row no longer stretches it to the button's height
            }
            else
            {
                Grid.SetRow(SortBtns, 0);
                Grid.SetColumn(SortBtns, 1);
                Grid.SetColumnSpan(SortBtns, 1);
                SortBtns.HorizontalAlignment = HorizontalAlignment.Right;
                SortBtns.Margin = new Thickness(0);
                SortBtns.ClearValue(HeightProperty);
            }
        }

        /// <summary>True when the New note button cannot share the row with the sort button.</summary>
        internal static bool SidebarToolbarWraps(double toolbarWidth, double newNoteWidth, double sortButtonsWidth)
            => toolbarWidth < newNoteWidth + sortButtonsWidth;

        // The icons stack up from the bottom, and at a large app size they would run up over the arrow, so they shrink to
        // the room below it, as KillerPDF's do.
        private void FitRail()
        {
            double natural = RailIcons.Margin.Top + RailIcons.Margin.Bottom;
            foreach (UIElement icon in RailStack.Children)
                if (icon.Visibility != Visibility.Collapsed) natural += icon.DesiredSize.Height;
            double below = SidebarRail.ActualHeight - (SidebarToggleBtn.Margin.Top + SidebarToggleBtn.ActualHeight + 4);
            double scale = below <= 0 || below >= natural ? 1 : below / natural;
            if (RailIcons.LayoutTransform is ScaleTransform now ? now.ScaleX == scale : scale == 1) return;
            RailIcons.LayoutTransform = scale == 1 ? Transform.Identity : new ScaleTransform(scale, scale);
        }

        private void SidebarToggle_Click(object sender, RoutedEventArgs e) => ToggleSidebar();

        private void ToggleSidebar()
        {
            _kalcAutoExpanded = false;   // a manual toggle owns the state; don't auto-restore later
            _sidebarCollapsed = !_sidebarCollapsed;
            ApplySidebarState(animate: true);
            App.SetSetting("SidebarCollapsed", _sidebarCollapsed ? "1" : "0");
        }

        private static double SavedSidebarWidth()
        {
            static bool Saved(string setting, out double width) =>
                double.TryParse(App.GetSetting(setting), NumberStyles.Float, CultureInfo.InvariantCulture, out width);
            if (!Saved("SidebarFullWidth", out double width))
            {
                if (!Saved("SidebarWidth", out width)) return SidebarDefaultWidth;
                width += MediumRail - 24;
            }
            return Math.Min(SidebarMaxWidth, Math.Max(SidebarMinWidth, width));
        }

        /// <summary>Restores the persisted width and collapsed state; call once from the constructor.</summary>
        private void InitSidebar()
        {
            _sidebarBaseWidth = SavedSidebarWidth();
            _sidebarCollapsed = App.GetSetting("SidebarCollapsed") == "1";
            ApplySidebarState();
            InitNotesFade();
            SidebarRail.SizeChanged += (_, _) => FitRail();
            RailStack.SizeChanged += (_, _) => FitRail();
            InitRailToggle();   // SidebarAutohide.cs
            RailSizes.Changed += RefreshSidebarWidth;
            Closed += (_, _) => RailSizes.Changed -= RefreshSidebarWidth;
        }

        // ---- Sidebar resize grip (MainWindow.xaml SidebarResizeGrip) ----
        // A 1px line on the notes panel's inner edge, so it reads as the seam immediately LEFT
        // of the icon rail: invisible at rest, visible on hover, accent-lit while dragging.
        // Family standard, matching KillerShell and KillerPDF.

        /// <summary>Drives SidebarCol directly. A GridSplitter would resize this column against
        /// the 24px rail beside it, which must never move; driving the outer column by hand lets
        /// the content column absorb the change instead.</summary>
        private void SidebarResizeGrip_DragDelta(object? sender, DragDeltaEventArgs e)
        {
            if (_sidebarCollapsed) return;

            double s = _appScale <= 0 ? 1 : _appScale;
            double min = Math.Max(SidebarMinWidth / s + RailExtra, PanelMinLogical());
            double max = Math.Max(SidebarMaxWidth / s + RailExtra, min);
            // On a right-hand sidebar the grip is on the panel's left edge, so dragging left widens it.
            double change = _sidebarRight ? -e.HorizontalChange : e.HorizontalChange;
            double next = Math.Max(min, Math.Min(max, SidebarCol.ActualWidth + change));
            if (Math.Abs(next - SidebarCol.ActualWidth) < 0.5) return;

            // Straight to the column, no animation: a tween would lag the pointer. The bounds
            // have to move with it, or a column pinned at its old MinWidth ignores the new Width.
            SidebarCol.BeginAnimation(ColumnDefinition.WidthProperty, null);
            SidebarCol.MinWidth = min;
            SidebarCol.MaxWidth = max;
            SidebarCol.Width = new GridLength(next);
        }

        /// <summary>Records the drag result as the new base width and saves it for the next run.
        /// Without this, the next width re-apply - a language switch refreshing the collapse
        /// tooltip, or a zoom change - snapped the sidebar back to the stale remembered width.</summary>
        private void SidebarResizeGrip_DragCompleted(object? sender, DragCompletedEventArgs e)
        {
            double s = _appScale <= 0 ? 1 : _appScale;
            if (_sidebarCollapsed || SidebarCol.ActualWidth <= 0) return;
            _sidebarBaseWidth = (SidebarCol.ActualWidth - RailExtra) * s;
            App.SetSetting("SidebarFullWidth", _sidebarBaseWidth.ToString("0.##", CultureInfo.InvariantCulture));
        }

        /// <summary>The width New note needs: the plus, the word and its gap, the button's own padding and border, and
        /// the menu arrow beside it (NewMenu.cs).</summary>
        private double NewNoteWidth() => (NewNotePlus.Drawn != null ? NewNotePlus.Size : TextWidth(NewNoteBtn, "\uE710", new FontFamily("Segoe MDL2 Assets"), FontWeights.Normal, 12))
            + NewNoteLabel.Margin.Left + TextWidth(NewNoteBtn, Loc("Str_KS_NewNote"), NewNoteBtn.FontFamily, NewNoteBtn.FontWeight, NewNoteBtn.FontSize)
            + NewNoteBtn.Padding.Left + NewNoteBtn.Padding.Right
            + NewNoteBtn.BorderThickness.Left + NewNoteBtn.BorderThickness.Right + 2 + NewMenuBtnWidth();

        /// <summary>How wide a line of text is.</summary>
        internal static double TextWidth(Visual at, string text, FontFamily family, FontWeight weight, double size) =>
            new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal), size, Brushes.Black,
                VisualTreeHelper.GetDpi(at).PixelsPerDip).WidthIncludingTrailingWhitespace;

        // ---- Notes-list edge fades ----
        // Each overlay appears only while more content exists in its direction.

        private ScrollViewer? _notesScroll;

        private void InitNotesFade()
        {
            // ScrollChanged bubbles from the list's own ScrollViewer and fires on scroll, on
            // extent changes (list (re)populated), and on viewport changes (resize) - the one
            // hook that covers every case. Resolve the ScrollViewer from the event the first
            // time it fires: it is guaranteed present then, unlike at Loaded. The overlay's look
            // (chrome + grain + fade mask) lives in the XAML and follows the theme itself.
            NotesList.AddHandler(ScrollViewer.ScrollChangedEvent,
                new ScrollChangedEventHandler(NotesScroll_Changed));
            NotesList.Loaded += (_, _) =>
                Dispatcher.BeginInvoke(new System.Action(ResolveAndUpdateNotesFade),
                                       System.Windows.Threading.DispatcherPriority.Loaded);
            NotesList.PreviewMouseWheel += NotesList_PreviewMouseWheel;
        }

        // Dragging near the top or bottom edge of the notes list scrolls it, faster the closer the
        // pointer gets to the edge. DragOver keeps firing while the pointer rests, so holding at
        // the edge keeps scrolling.
        private const double DragScrollZone = 40;
        private const double DragScrollMaxStep = 24;

        private void AutoScrollNotesDuringDrag(DragEventArgs e)
        {
            _notesScroll ??= FindDescendant<ScrollViewer>(NotesList);
            if (_notesScroll == null || _notesScroll.ScrollableHeight <= 0) return;
            double y = e.GetPosition(_notesScroll).Y;
            double height = _notesScroll.ActualHeight;
            double step = 0;
            if (y < DragScrollZone)
                step = -DragScrollMaxStep * (1 - Math.Max(0, y) / DragScrollZone);
            else if (y > height - DragScrollZone)
                step = DragScrollMaxStep * (1 - Math.Max(0, height - y) / DragScrollZone);
            if (step != 0) _notesScroll.ScrollToVerticalOffset(_notesScroll.VerticalOffset + step);
        }

        // Pixel scrolling makes the stock wheel step 48px, under one row per notch. Move by the
        // wheel delta instead, the same step the shortcuts overlay uses.
        private void NotesList_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
        {
            // WPF can route the wheel to the focused list after the pointer has moved
            // over the note. Send both phases through the editor's actual scroller.
#if NET48
            if (!NotesList.IsMouseOver)
            {
                if (!Editor.IsMouseOver || FindScroller(Editor) is not ScrollViewer editorScroll) return;
                e.Handled = true;
                var wheel = new System.Windows.Input.MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                {
                    RoutedEvent = System.Windows.Input.Mouse.PreviewMouseWheelEvent
                };
                editorScroll.RaiseEvent(wheel);
                if (!wheel.Handled)
                {
                    wheel.RoutedEvent = System.Windows.Input.Mouse.MouseWheelEvent;
                    editorScroll.RaiseEvent(wheel);
                }
                return;
            }
#endif
            _notesScroll ??= FindDescendant<ScrollViewer>(NotesList);
            if (_notesScroll == null || _notesScroll.ScrollableHeight <= 0) return;
            _notesScroll.ScrollToVerticalOffset(_notesScroll.VerticalOffset - e.Delta);
            e.Handled = true;
        }

        private void NotesScroll_Changed(object? sender, ScrollChangedEventArgs e)
        {
            // Only the list's own ScrollViewer counts; a nested one inside a row must not be adopted.
            _notesScroll ??= FindDescendant<ScrollViewer>(NotesList);
            if (!ReferenceEquals(e.OriginalSource, _notesScroll)) return;
            UpdateNotesFade();
        }

        /// <summary>Resolve the list's ScrollViewer (once) and refresh the fade. Also called
        /// after a list rebuild, when no ScrollChanged is guaranteed.</summary>
        internal void ResolveAndUpdateNotesFade()
        {
            _notesScroll ??= FindDescendant<ScrollViewer>(NotesList);
            UpdateNotesFade();
        }

        /// <summary>True when the list's last row is realized and its bottom edge is inside the
        /// visible area of the list's ScrollViewer.</summary>
        private bool LastNoteRowInView()
        {
            if (_notesScroll == null || NotesList.Items.Count == 0) return false;
            if (NotesList.ItemContainerGenerator.ContainerFromIndex(NotesList.Items.Count - 1)
                    is not FrameworkElement last || !last.IsVisible) return false;
            try
            {
                var bottom = last.TransformToAncestor(_notesScroll).Transform(new Point(0, last.ActualHeight));
                return bottom.Y <= _notesScroll.ActualHeight + 1;
            }
            catch (InvalidOperationException) { return false; }   // not under this viewer
        }

        private void UpdateNotesFade()
        {
            if (_notesScroll == null || NotesFade == null || NotesTopFade == null) return;
            NotesList.OpacityMask = null;
            NotesTopFade.Visibility = Visibility.Collapsed;
            NotesFade.Visibility = Visibility.Collapsed;
            if (_notesScroll.Template?.FindName("PART_ScrollContentPresenter", _notesScroll)
                    is not ScrollContentPresenter viewport) return;
            bool overflow = _notesScroll.ScrollableHeight > 0.5;
            bool atTop = _notesScroll.VerticalOffset <= 0.5;
            // The list virtualizes with pixel scrolling, so ScrollableHeight is an estimate that can
            // sit past the real end; the last row being fully in view is the reliable bottom test.
            bool atBottom = _notesScroll.VerticalOffset >= _notesScroll.ScrollableHeight - 1 || LastNoteRowInView();

            // Only content fades. The viewport and scrollbars are siblings, so neither scrollbar
            // can inherit the mask. Transparency preserves the sidebar's actual grain and gradient.
            if (Application.Current?.TryFindResource("EdgeFadeOpacity") is double fadeOp && fadeOp <= 0)
            {
                viewport.OpacityMask = null;
                return;
            }

            bool fadeTop = overflow && !atTop;
            bool fadeBottom = overflow && !atBottom;
            if (!fadeTop && !fadeBottom)
            {
                viewport.OpacityMask = null;
                return;
            }
            var mask = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = GradientPoint.Px(0, 0),
                EndPoint = GradientPoint.Px(0, viewport.ActualHeight)
            };
            if (fadeTop)
            {
                mask.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
                mask.GradientStops.Add(new GradientStop(Colors.Black, .045));
            }
            else mask.GradientStops.Add(new GradientStop(Colors.Black, 0));
            if (fadeBottom)
            {
                mask.GradientStops.Add(new GradientStop(Colors.Black, .955));
                mask.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            }
            else mask.GradientStops.Add(new GradientStop(Colors.Black, 1));
            mask.Freeze();
            viewport.OpacityMask = mask;
        }

        private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T hit) return hit;
                var deeper = FindDescendant<T>(child);
                if (deeper != null) return deeper;
            }
            return null;
        }

        // The icon rail stays put in both states (KillerPDF pattern); collapsing just
        // hides the panel next to it and narrows the column to the rail width.
        private void ApplySidebarState(bool animate = false)
        {
            double s = _appScale <= 0 ? 1 : _appScale;
            RailCol.Width = new GridLength(RailW);   // logical: the rail scales with the app zoom
            bool wasAway = RailAway;
            if (animate) ShowRail();   // SidebarAutohide.cs; without a slide, RefreshSidebarWidth does it

            if (_sidebarCollapsed)
            {
                SidebarResizeGrip.IsEnabled = false;   // nothing to resize down to the bare rail
            }
            else
            {
                SidebarPanel.Visibility = Visibility.Visible;   // reveal before the expand slide
                SidebarResizeGrip.IsEnabled = true;
            }

            UpdateSidebarChevron();

            // Collapsed = just the rail (RailW logical, scales with the app); expanded = the
            // remembered on-screen width converted to logical.
            double targetPx = _sidebarCollapsed ? RailW : ExpandedLogicalWidth(s);

            if (!animate)
            {
                SidebarCol.BeginAnimation(ColumnDefinition.WidthProperty, null);
                RefreshSidebarWidth();
                if (_sidebarCollapsed) SidebarPanel.Visibility = Visibility.Collapsed;
                return;
            }

            // Freeze the panel at its full width and left-align it so it does NOT reflow while the
            // column moves - the XAML clip host wipes it in/out instead. When expanding, the panel
            // was just re-shown so its ActualWidth is ~0; fall back to the computed expanded width
            // (* cell = SidebarCol - rail, minus the 8px left margin).
            double panelW = SidebarPanel.ActualWidth > 8
                ? SidebarPanel.ActualWidth
                : Math.Max(0, ExpandedLogicalWidth(s) - RailW - 8);   // total logical minus the logical rail and left margin
            // Pinned to the window edge, so the clip eats the rail side and the panel slides
            // under the rail on either side.
            SidebarPanel.HorizontalAlignment = _sidebarRight ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            SidebarPanel.Width = panelW;

            // Slide the column width (WPF has no built-in GridLength animation - GridLengthAnimation.cs).
            // Min/Max are opened for the tween and settled by RefreshSidebarWidth when it lands.
            double fromPx = wasAway ? RailW : SidebarCol.ActualWidth > 0 ? SidebarCol.ActualWidth : targetPx;
            SidebarCol.MinWidth = 0;
            SidebarCol.MaxWidth = double.PositiveInfinity;
            var anim = new GridLengthAnimation
            {
                From = fromPx,
                To = targetPx,
                Duration = Controls.Anim.Length(Controls.Anim.FoldMs),
                EasingFunction = Controls.Anim.FoldEase
            };
            anim.Completed += (_, _) =>
            {
                SidebarCol.BeginAnimation(ColumnDefinition.WidthProperty, null);
                // Un-freeze the panel so a later splitter resize reflows normally.
                SidebarPanel.ClearValue(FrameworkElement.WidthProperty);
                SidebarPanel.HorizontalAlignment = HorizontalAlignment.Stretch;
                RefreshSidebarWidth();
                if (_sidebarCollapsed) SidebarPanel.Visibility = Visibility.Collapsed;
            };
            SidebarCol.BeginAnimation(ColumnDefinition.WidthProperty, anim);
        }

        /// <summary>The chevron points toward where the panel goes, which flips with the side, and
        /// again in a right-to-left window, where the panel shows on its other side but the icon
        /// font's arrows stay as drawn (char casts: literal PUA glyphs do not survive tooling).</summary>
        private void UpdateSidebarChevron()
        {
            bool pointRight = (_sidebarCollapsed != _sidebarRight) != (FlowDirection == FlowDirection.RightToLeft);
            SidebarToggleBtn.Content = ((char)(pointRight ? 0xE76C : 0xE76B)).ToString();
            SidebarToggleBtn.ToolTip = Loc(_sidebarCollapsed ? "Str_TT_ExpandSidebar" : "Str_TT_CollapseSidebar");
        }

        /// <summary>A language switch turned the window, so the panels' chevrons turn with it.</summary>
        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property != FlowDirectionProperty) return;
            UpdateSidebarChevron();
            UpdateBacklinkCollapseChrome();   // Backlinks.cs
        }

        /// <summary>Sets the sidebar column and icon-rail widths for the current collapsed
        /// state. The PANEL divides by the app scale so it keeps a fixed ON-SCREEN width while
        /// the UI zooms (AppScale.cs); the RAIL stays a constant RailW LOGICAL so it scales
        /// with the app and its (scaling) icons never clip - bigger zoom, bigger targets. At
        /// scale 1.0 these are the remembered width / 238-488 / RailW values, so nothing changes
        /// until the app is zoomed. Called on collapse/expand and on every scale change.</summary>
        internal void RefreshSidebarWidth()
        {
            double s = _appScale <= 0 ? 1 : _appScale;
            bool railOut = RailStaysOut;   // SidebarAutohide.cs
            ShowRail();
            RailCol.Width = new GridLength(RailW);
            if (_sidebarCollapsed)
            {
                SidebarCol.MinWidth = 0;
                SidebarCol.MaxWidth = RailW;
                SidebarCol.Width = new GridLength(RailW);
                HideRail(railOut);
            }
            else
            {
                // Screen-constant bounds, floored at the logical minimum the toolbar
                // needs (Max keeps Min <= Max when the zoom pushes 488/s under it).
                SidebarCol.MinWidth = Math.Max(SidebarMinWidth / s + RailExtra, PanelMinLogical());
                SidebarCol.MaxWidth = Math.Max(SidebarMaxWidth / s + RailExtra, SidebarCol.MinWidth);
                SidebarCol.Width = new GridLength(ExpandedLogicalWidth(s));
            }
        }

        // Every theme-button entry point opens the same flyout at the same fixed spot
        // (OpenThemeMenu, ThemeFlyout.cs - a ContextMenu sharing the locale menu's
        // placement settings and themed chrome).
        private void SidebarThemeBtn_Click(object sender, RoutedEventArgs e) => OpenThemeMenu();

        /// <summary>Expands the results and focuses all-notes search (F3).</summary>
        private void FocusSearch()
        {
            SetTitleSearchExpanded(true);
            if (_sidebarCollapsed) ToggleSidebar();
            TitleNoteSearch.UpdateLayout();
            SearchBox.Focus();
            SearchBox.SelectAll();
        }
    }
}
