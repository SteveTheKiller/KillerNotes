using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace KillerNotes.Shell
{
    /// <summary>
    /// The note tab strip. It draws the tabs of a <see cref="NoteTabSet"/> and reports clicks; the
    /// window owns the set and opens, closes and reorders the notes (Shell/NoteTabs.cs).
    /// </summary>
    public partial class NoteTabStrip : UserControl
    {
        private static readonly Transform BottomTabTransform = (Transform)new ScaleTransform(1, -1).GetAsFrozen();
        private static readonly string[] TabPlacementMargins =
        [
            "TabMargin", "TabActiveMargin", "TabInactiveFirstMargin", "TabInactiveLastMargin",
            "TabActiveFirstMargin", "TabActiveLastMargin", "TabActiveOnlyMargin"
        ];

        private NoteTabSet? _set;
        private int _tabWindow;
        private Point _dragStart;

        public NoteTabStrip()
        {
            InitializeComponent();
            TabBar.AddHandler(PreviewMouseRightButtonUpEvent, new MouseButtonEventHandler(TabBar_RightButtonUp), handledEventsToo: true);
            Services.ThemeManager.ThemeChanged += OnThemeChanged;
            Unloaded += (_, _) => Services.ThemeManager.ThemeChanged -= OnThemeChanged;
            Loaded += (_, _) => { Services.ThemeManager.ThemeChanged -= OnThemeChanged; Services.ThemeManager.ThemeChanged += OnThemeChanged; Refresh(); };
        }

        /// <summary>A tab was clicked or picked from the overflow list.</summary>
        public event Action<long>? TabSelected;
        /// <summary>A tab's close button or a middle click.</summary>
        public event Action<long>? TabClosed;
        public event Action? NewNoteRequested;
        /// <summary>A tab was dragged onto another one's place.</summary>
        public event Action<long, int>? TabMoved;
        /// <summary>A right-click: the tab's note, or null on the band, and the element to open the card from.</summary>
        public event Action<long?, UIElement, bool>? CardRequested;
        /// <summary>The strip appeared, disappeared or changed height, so the card's inset has to follow.</summary>
        public event Action? BandChanged;

        public NoteTabSet? Set
        {
            get => _set;
            set { _set = value; TabItems.ItemsSource = value?.Tabs; Refresh(); }
        }

        public static readonly DependencyProperty FootEdgeProperty = DependencyProperty.Register(
            nameof(FootEdge), typeof(Border), typeof(NoteTabStrip), new PropertyMetadata(null));
        /// <summary>The note card border the active tab's foot curves land on (TabSurfaceBorder.FootEdge).</summary>
        public Border? FootEdge
        {
            get => (Border?)GetValue(FootEdgeProperty);
            set => SetValue(FootEdgeProperty, value);
        }

        /// <summary>The band's shadow over that line, which the foot curves take on (TabSurfaceBorder.FootShade).</summary>
        public Border FootShade => TabBandShadow;

        public static readonly DependencyProperty ActiveBlendProperty = DependencyProperty.Register(
            nameof(ActiveBlend), typeof(double), typeof(NoteTabStrip), new PropertyMetadata(1.0));
        /// <summary>0 while the active tab sits on the docked format bar and wears its color, 1 while it
        /// opens onto the note page (KillerShell's MenuBarBlend).</summary>
        public double ActiveBlend
        {
            get => (double)GetValue(ActiveBlendProperty);
            set => SetValue(ActiveBlendProperty, value);
        }

        public static readonly DependencyProperty ActiveInkBrushProperty = DependencyProperty.Register(
            nameof(ActiveInkBrush), typeof(string), typeof(NoteTabStrip), new PropertyMetadata("ContentPaneBrush"));
        /// <summary>Trash Polka: the surface the active tab's ink is laid on, the same one the bar or page it
        /// joins is inked on, so the tab and its neighbour read as one picture.</summary>
        public string ActiveInkBrush
        {
            get => (string)GetValue(ActiveInkBrushProperty);
            set => SetValue(ActiveInkBrushProperty, value);
        }

        public static readonly DependencyProperty TabMinProperty = DependencyProperty.Register(
            nameof(TabMin), typeof(double), typeof(NoteTabStrip), new PropertyMetadata(160.0));
        /// <summary>The narrowest a tab gets before the strip overflows. The tab face's MinWidth binds to it.</summary>
        public double TabMin
        {
            get => (double)GetValue(TabMinProperty);
            set => SetValue(TabMinProperty, value);
        }

        public static readonly DependencyProperty TabMaxProperty = DependencyProperty.Register(
            nameof(TabMax), typeof(double), typeof(NoteTabStrip), new PropertyMetadata(165.0));
        /// <summary>The widest a tab gets, KillerPDF's 165px (#528) by default. The tab face's MaxWidth binds to it.</summary>
        public double TabMax
        {
            get => (double)GetValue(TabMaxProperty);
            set => SetValue(TabMaxProperty, value);
        }

        /// <summary>The room the new note button and the overflow button each take at the strip's right end.</summary>
        internal const double ButtonRoom = 26;

        /// <summary>
        /// Set while the strip sits in the title bar (Shell/TitleBarTabs.cs). Its tabs land inside the card's
        /// top edge there, clear of both corners, so no tab counts as an end tab and both ends keep their
        /// foot curves. The strip leaves room on its left for the first tab's curve, and the tabs go compact
        /// so they stand inside the title bar's height.
        /// </summary>
        public bool InTitleBar { get; private set; }

        /// <summary>The room left of the first tab for its foot curve while the strip is in the title bar.</summary>
        internal double TitleFlareRoom => InTitleBar ? FlareRoom() : 0;

        /// <summary>The first tab's foot curve reaches this far past its side (the theme's tab corner radius).</summary>
        internal double FlareRoom() =>TryFindResource("TabCornerRadius") is CornerRadius r && r.TopLeft > 0 ? Math.Ceiling(r.TopLeft) : 8;

        public bool TabsAtBottom { get; private set; }
        /// <summary>Set while the notepad is locked or switching: the tabs are kept but never drawn,
        /// so no note title shows over the lock screen.</summary>
        public bool Held { get; set; }
        /// <summary>Whether the strip shows: any note open in a tab, on an unlocked notepad.</summary>
        public bool IsShown => !Held && _set is { Tabs.Count: > 0 };
        internal Border Band => TabBar;

        /// <summary>The active tab's face, the element that paints over the card's border row.</summary>
        internal FrameworkElement? ActiveTabFace() => ActiveTabPart("tabBd");

        /// <summary>A named part of the active tab's template, or null while the tab has no tree.</summary>
        internal FrameworkElement? ActiveTabPart(string name)
        {
            var tab = _set?.Find(_set.ActiveId);
            if (tab is null || TabItems.ItemContainerGenerator.ContainerFromItem(tab) is not ContentPresenter container) return null;
            // A tab opened this instant has a container but no tree yet, and FindName throws on a presenter
            // whose template isn't applied, so build it first and give up quietly if there is still none.
            container.ApplyTemplate();
            if (container.ContentTemplate is not DataTemplate template || VisualTreeHelper.GetChildrenCount(container) == 0) return null;
            return template.FindName(name, container) as FrameworkElement;
        }

        internal void SetPlacement(bool bottom)
        {
            TabsAtBottom = bottom;
            ApplyPlacementChrome();
            BandChanged?.Invoke();
        }

        /// <summary>Puts the strip in title bar mode or back in its own row (Shell/TitleBarTabs.cs).</summary>
        internal void SetTitleBarMode(bool on)
        {
            if (InTitleBar == on) return;
            InTitleBar = on;
            ApplyPlacementChrome();
            Refresh();
        }

        // The tab paddings and the close button's margin that set a tab's height. The default tab is about 33px
        // tall, more than the 29px title bar, so in the title bar each loses its vertical padding down to a few
        // pixels and the close button overhangs its row a little more. The sides keep the theme's values.
        private static readonly string[] TitleCompactPaddings = ["TabPadding", "TabActivePadding", "TabFocusPadding"];

        private void ApplyTitleCompact()
        {
            foreach (string key in TitleCompactPaddings)
            {
                if (InTitleBar && Application.Current?.TryFindResource(key) is Thickness t)
                    TabBar.Resources[key] = new Thickness(t.Left, Math.Min(t.Top, 3), t.Right, Math.Min(t.Bottom, 1));
                else TabBar.Resources.Remove(key);
            }
            if (InTitleBar && Application.Current?.TryFindResource("TabCloseMargin") is Thickness m)
                TabBar.Resources["TabCloseMargin"] = new Thickness(m.Left, m.Top - 2, m.Right, m.Bottom - 2);
            else TabBar.Resources.Remove("TabCloseMargin");
            // The 98SE corner pixels paint window face, which is not what sits behind a tab in the title bar.
            if (InTitleBar) TabBar.Resources["TabRetroCornerVisibility"] = Visibility.Collapsed;
            else TabBar.Resources.Remove("TabRetroCornerVisibility");
            var host = new Thickness(TitleFlareRoom, 0, 0, 0);
            if (TabStripHost.Margin != host) TabStripHost.Margin = host;
        }

        private void OnThemeChanged() { ApplyPlacementChrome(); Refresh(); }

        private double _lastHeight = -1;
        private void TabBar_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            Refresh();
            if (e.HeightChanged && Math.Abs(ActualHeight - _lastHeight) > 0.01) { _lastHeight = ActualHeight; BandChanged?.Invoke(); }
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            BandChanged?.Invoke();
        }

        /// <summary>Lays the strip out again after the set, the active tab or the width changed.</summary>
        public void Refresh()
        {
            var visibility = IsShown ? Visibility.Visible : Visibility.Collapsed;
            if (Visibility != visibility)
            {
                Visibility = visibility;
                BandChanged?.Invoke();
            }
            if (_set is null) return;
            var tabs = _set.Tabs;
            double min = TabMin > 0 ? TabMin : 160, max = Math.Max(min, TabMax);
            double available = Math.Max(0, (TabBar.ActualWidth > 0 ? TabBar.ActualWidth : ActualWidth) - ButtonRoom - TitleFlareRoom);
            // The small allowance keeps a strip sized for exactly this many tabs (the title bar's) from overflowing on rounding.
            bool overflow = (available + 0.01) / min < tabs.Count;
            int count = overflow ? Math.Max(1, (int)((available - ButtonRoom + 0.01) / min)) : tabs.Count;
            count = Math.Min(count, tabs.Count);
            TabOverflowButton.Visibility = overflow ? Visibility.Visible : Visibility.Collapsed;
            double stripAvailable = Math.Max(0, available - (overflow ? ButtonRoom : 0));
            // KillerPDF's 165px tab (#528) by default, matching the tab face's MaxWidth (TabMax) in NoteTabStrip.xaml.
            TabStripHost.Width = Math.Max(0, Math.Min(stripAvailable, count * max));
            _tabWindow = Math.Max(0, Math.Min(_tabWindow, Math.Max(0, tabs.Count - count)));
            int active = tabs.IndexOf(_set.Find(_set.ActiveId)!);
            if (active >= 0 && active < _tabWindow) _tabWindow = active;
            else if (active >= _tabWindow + count) _tabWindow = active - count + 1;
            bool fills = !overflow && TabStripHost.Width >= available - 0.5;
            bool retroTabs = Services.ThemeManager.Current == Services.Theme.SE98;
            for (int i = 0; i < tabs.Count; i++)
            {
                var tab = tabs[i];
                tab.IsActive = i == active;
                tab.IsStripVisible = i >= _tabWindow && i < _tabWindow + count;
                // In the title bar the tabs stand inside the card's top edge, so neither end runs into a corner.
                tab.IsFirst = !InTitleBar && i == _tabWindow;
                tab.IsLast = !InTitleBar && fills && i == _tabWindow + count - 1;
                tab.BeforeActive = !retroTabs && i + 1 == active && i >= _tabWindow;
                tab.RetroBeforeActive = retroTabs && i + 1 == active && i >= _tabWindow;
                tab.Notify();
            }
        }

        /// <summary>Whether the active tab sits on the card's leading or trailing corner, so the window
        /// squares that corner off and the tab's side runs straight into the card's border.</summary>
        internal (bool Leading, bool Trailing) ActiveCorners()
        {
            if (!IsShown || _set?.Find(_set.ActiveId) is not { } tab) return (false, false);
            return (tab.IsFirst, tab.IsLast);
        }

        // A bottom strip is the top strip turned upside down: each tab flips, and its contents flip back.
        private void ApplyPlacementChrome()
        {
            bool bottom = TabsAtBottom;
            Transform transform = bottom ? BottomTabTransform : Transform.Identity;
            if (!ReferenceEquals(TabBar.Resources["TabPlacementTransform"], transform))
                TabBar.Resources["TabPlacementTransform"] = transform;
            TabBandShadow.RenderTransform = transform;
            RetroTabJoinLine.VerticalAlignment = bottom ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            RetroTabJoinLine.Margin = bottom ? new Thickness(0, 1, 0, 0) : new Thickness(0, 0, 0, 1);
            // 98SE below the card is painted by the window, as the top strip is (ApplyRetroPainted), so the
            // kit's own bottom tab edges (TabRetroBottomEdges) stay off.
            TabStripHost.Resources.Remove("MenuBackgroundBrush");
            TabBar.Resources.Remove("TabRetroBottomEdges");
            foreach (string key in TabPlacementMargins)
            {
                if (bottom && Application.Current?.TryFindResource(key) is Thickness margin)
                {
                    var reversed = new Thickness(margin.Left, margin.Bottom, margin.Right, margin.Top);
                    if (!Equals(TabBar.Resources[key], reversed)) TabBar.Resources[key] = reversed;
                }
                else TabBar.Resources.Remove(key);
            }
            ApplyTitleCompact();
            ApplyRetroPainted();
        }

        /// <summary>
        /// 98SE with the strip on top in its own row: the window's painter (NoteTabs.RetroStrip.cs) draws every
        /// edge of every tab and of the page under them, pixel for pixel as Win98's tab control, so the tabs' own
        /// outlines, bevels, corner pixels and divider lines stand down and each tab is a plain face. Below the card
        /// or in the title bar the tabs keep drawing their own chrome.
        /// </summary>
        internal bool RetroPainted { get; private set; }

        private static readonly (string Key, object Value)[] RetroPaintedOff =
        [
            ("TabOuterOutlineThickness", new Thickness(0)), ("TabBevelLightThickness", new Thickness(0)),
            ("TabActiveBevelDarkThickness", new Thickness(0)), ("TabInactiveBevelDarkThickness", new Thickness(0)),
            ("TabActiveInnerBevelThickness", new Thickness(0)), ("TabStripeThickness", new Thickness(0)),
            ("TabFocusThickness", new Thickness(0)), ("TabRetroCornerVisibility", Visibility.Collapsed),
            ("TabDividerFadeBrush", Brushes.Transparent),
            // The painter widens the selected tab over its neighbors itself, so its face stays in its own cell.
            ("TabActiveMargin", new Thickness(0, 3, 0, 0)), ("TabActiveFirstMargin", new Thickness(0, 3, 0, 0)),
            ("TabActiveLastMargin", new Thickness(0, 3, 0, 0)), ("TabActiveOnlyMargin", new Thickness(0, 3, 0, 0)),
            // KillerScan's 98SE view tabs: every label on one row, 10 rows under the selected tab's
            // top and 8 under an inactive one's, as Win98's labels share a row. The selected tab starts 2 px higher,
            // so its contents drop those 2 px and both lay out in the same box.
            // The selected tab takes TabFocusPadding, which comes after TabActivePadding in the template.
            ("TabPadding", new Thickness(8, 3, 5, 3)), ("TabActivePadding", new Thickness(8, 3, 4, 3)),
            ("TabFocusPadding", new Thickness(8, 3, 4, 3)),
            ("RetroActiveContentMargin", new Thickness(0, 2, 0, 0)), ("RetroInactiveCloseTransform", Transform.Identity),
        ];

        /// <summary>98SE with the strip below the card in its own row: the same painter draws the strip upside
        /// down (NoteTabs.RetroStrip.cs), and the tabs stand down exactly as they do for RetroPainted.</summary>
        internal bool RetroPaintedBelow { get; private set; }

        private void ApplyRetroPainted()
        {
            bool retro = !InTitleBar && Services.ThemeManager.Current == Services.Theme.SE98;
            RetroPainted = retro && !TabsAtBottom;
            RetroPaintedBelow = retro && TabsAtBottom;
            foreach (var (key, value) in RetroPaintedOff)
            {
                if (RetroPainted) TabBar.Resources[key] = value;
                // Below the card the tab's own margins turn over with it, as ApplyPlacementChrome turns the theme's.
                else if (RetroPaintedBelow)
                    TabBar.Resources[key] = key.StartsWith("TabActive", StringComparison.Ordinal) && value is Thickness t
                        ? new Thickness(t.Left, t.Bottom, t.Right, t.Top) : value;
                // A bottom strip's turned-over theme margins (ApplyPlacementChrome) stay.
                else if (!(TabsAtBottom && TabPlacementMargins.Contains(key))) TabBar.Resources.Remove(key);
            }
            // The 98SE join line along the strip's card side would show between the painted tabs.
            if (RetroPaintedBelow) RetroTabJoinLine.Visibility = Visibility.Collapsed;
            else RetroTabJoinLine.SetResourceReference(VisibilityProperty, "RetroTabJoinVisibility");
        }

        /// <summary>Each tab on the strip, left to right, as the cell the strip gives it, in the given visual's space.</summary>
        internal System.Collections.Generic.List<(Rect Cell, bool Active)> VisibleCells(Visual to)
        {
            var cells = new System.Collections.Generic.List<(Rect, bool)>();
            if (_set is null) return cells;
            foreach (var tab in _set.Tabs)
            {
                if (!tab.IsStripVisible || TabItems.ItemContainerGenerator.ContainerFromItem(tab) is not ContentPresenter cell
                    || cell.ActualWidth <= 0 || !cell.IsVisible) continue;
                cells.Add((cell.TransformToVisual(to).TransformBounds(new Rect(cell.RenderSize)), tab.IsActive));
            }
            return cells;
        }

        private void TabOverflow_Click(object sender, RoutedEventArgs e)
        {
            if (_set is null) return;
            var menu = NoteCards.Menu();
            foreach (var tab in _set.Tabs.Where(tab => !tab.IsStripVisible))
            {
                long id = tab.NoteId;
                var item = new MenuItem { Header = tab.Title };
                item.Click += (_, _) => TabSelected?.Invoke(id);
                menu.Items.Add(item);
            }
            menu.PlacementTarget = TabOverflowButton;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        // The mouse opens the card on the right button's release, seen even when something under the pointer
        // already handled it. Handling it here also keeps WPF's context menu service out of the mouse path
        // (1.8.0: through ContextMenuOpening alone, the card could open once and then not again).
        private void TabBar_RightButtonUp(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            CardRequested?.Invoke(TabUnder(e.OriginalSource as DependencyObject), TabBar, false);
        }

        // The keyboard's way in: Shift+F10 or the menu key, with no pointer, so the card opens under what has focus.
        private void TabBar_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            e.Handled = true;
            bool keyboard = e.CursorLeft < 0 || e.CursorTop < 0;
            var target = keyboard && e.OriginalSource is UIElement source ? source : TabBar;
            CardRequested?.Invoke(TabUnder(e.OriginalSource as DependencyObject), target, keyboard);
        }

        /// <summary>The note of the tab an element sits in, or null on the bare band.</summary>
        private long? TabUnder(DependencyObject? start)
        {
            for (var node = start; node != null && !ReferenceEquals(node, TabBar);
                 node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
                if (node is FrameworkElement { DataContext: NoteTab tab }) return tab.NoteId;
            return null;
        }

        private void NewTab_Click(object sender, RoutedEventArgs e) => NewNoteRequested?.Invoke();

        private void CloseTab_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is NoteTab tab) TabClosed?.Invoke(tab.NoteId);
            e.Handled = true;
        }

        private void Tab_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is not NoteTab tab) return;
            if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; TabClosed?.Invoke(tab.NoteId); }
            else if (e.ChangedButton == MouseButton.Left) TabSelected?.Invoke(tab.NoteId);
        }

        /// <summary>A screen reader's select command on a tab (NoteTabFace), which opens it as Enter does.</summary>
        internal void SelectFromAutomation(long noteId) => TabSelected?.Invoke(noteId);

        private void Tab_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key is Key.Enter or Key.Space && ((FrameworkElement)sender).DataContext is NoteTab tab)
            { e.Handled = true; TabSelected?.Invoke(tab.NoteId); }
        }

        private void Tab_DragDown(object sender, MouseButtonEventArgs e) => _dragStart = e.GetPosition(this);

        private void Tab_DragMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || ((FrameworkElement)sender).DataContext is not NoteTab tab) return;
            var delta = e.GetPosition(this) - _dragStart;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(typeof(NoteTab), tab), DragDropEffects.Move);
        }

        private void Tab_Drop(object sender, DragEventArgs e)
        {
            if (_set is null || e.Data.GetData(typeof(NoteTab)) is not NoteTab tab
                || ((FrameworkElement)sender).DataContext is not NoteTab target) return;
            TabMoved?.Invoke(tab.NoteId, _set.Tabs.IndexOf(target));
            e.Handled = true;
        }
    }
}
