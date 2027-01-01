using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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

        public NoteTabStrip()
        {
            InitializeComponent();
            TabBar.AddHandler(PreviewMouseRightButtonUpEvent, new MouseButtonEventHandler(TabBar_RightButtonUp), handledEventsToo: true);
            Services.ThemeManager.ThemeChanged += OnThemeChanged;
            TabItems.PreviewMouseMove += TabItems_PreviewMouseMove;
            TabItems.PreviewMouseLeftButtonUp += TabItems_PreviewMouseLeftButtonUp;
            TabItems.LostMouseCapture += TabItems_LostMouseCapture;
            Controls.TabGlide.Follow(TabItems);
            ((System.Collections.Specialized.INotifyCollectionChanged)TabItems.Items).CollectionChanged += (_, _) => RepaintFor(Math.Max(Controls.Anim.FadeMs, Controls.Anim.RoomMs));
            Unloaded += (_, _) =>
            {
                Services.ThemeManager.ThemeChanged -= OnThemeChanged;
                EndTabDrag(commit: false);
                _sliding = 0;
                Repaint(false);
            };
            Loaded += (_, _) => { Services.ThemeManager.ThemeChanged -= OnThemeChanged; Services.ThemeManager.ThemeChanged += OnThemeChanged; Refresh(); };
        }

        /// <summary>A tab was clicked or picked from the overflow list.</summary>
        public event Action<long>? TabSelected;
        /// <summary>A tab's close button or a middle click.</summary>
        public event Action<long>? TabClosed;
        public event Action? NewNoteRequested;
        /// <summary>A tab was dragged along the strip and dropped at this index of the set.</summary>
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

#if NET48 || WINDOWS
        public static readonly DependencyProperty FootEdgeProperty = DependencyProperty.Register(
            nameof(FootEdge), typeof(Border), typeof(NoteTabStrip), new PropertyMetadata(null));
        public static readonly DependencyProperty ActiveBlendProperty = DependencyProperty.Register(
            nameof(ActiveBlend), typeof(double), typeof(NoteTabStrip), new PropertyMetadata(1.0));
        public static readonly DependencyProperty ActiveInkBrushProperty = DependencyProperty.Register(
            nameof(ActiveInkBrush), typeof(string), typeof(NoteTabStrip), new PropertyMetadata("ContentPaneBrush"));
        public static readonly DependencyProperty TabMinProperty = DependencyProperty.Register(
            nameof(TabMin), typeof(double), typeof(NoteTabStrip), new PropertyMetadata(KillerFamily.Windowing.TitleTabs.Narrowest));
        public static readonly DependencyProperty TabMaxProperty = DependencyProperty.Register(
            nameof(TabMax), typeof(double), typeof(NoteTabStrip), new PropertyMetadata(165.0));
#else
        // Typed, because the tabs bind to them. Registered the WPF way, they were read once and never followed.
        public static readonly StyledProperty<Border?> FootEdgeProperty = AvaloniaProperty.Register<NoteTabStrip, Border?>(nameof(FootEdge));
        public static readonly StyledProperty<double> ActiveBlendProperty = AvaloniaProperty.Register<NoteTabStrip, double>(nameof(ActiveBlend), 1.0);
        public static readonly StyledProperty<string> ActiveInkBrushProperty = AvaloniaProperty.Register<NoteTabStrip, string>(nameof(ActiveInkBrush), "ContentPaneBrush");
        public static readonly StyledProperty<double> TabMinProperty = AvaloniaProperty.Register<NoteTabStrip, double>(nameof(TabMin), KillerFamily.Windowing.TitleTabs.Narrowest);
        public static readonly StyledProperty<double> TabMaxProperty = AvaloniaProperty.Register<NoteTabStrip, double>(nameof(TabMax), 165.0);
#endif

        /// <summary>The note card border the active tab's foot curves land on (TabSurfaceBorder.FootEdge).</summary>
        public Border? FootEdge
        {
            get => (Border?)GetValue(FootEdgeProperty);
            set => SetValue(FootEdgeProperty, value);
        }

        /// <summary>The band's shadow over that line, which the foot curves take on (TabSurfaceBorder.FootShade).</summary>
        public Border FootShade => TabBandShadow;

        /// <summary>0 while the active tab sits on the docked format bar and wears its color, 1 while it
        /// opens onto the note page (KillerShell's MenuBarBlend).</summary>
        public double ActiveBlend
        {
            get => GetValue(ActiveBlendProperty) is double d ? d : 1.0;
            set => SetValue(ActiveBlendProperty, value);
        }

        /// <summary>Trash Polka: the surface the active tab's ink is laid on, the same one the bar or page it
        /// joins is inked on, so the tab and its neighbor read as one picture.</summary>
        public string ActiveInkBrush
        {
            get => GetValue(ActiveInkBrushProperty) as string ?? "ContentPaneBrush";
            set => SetValue(ActiveInkBrushProperty, value);
        }

        /// <summary>The narrowest a tab gets before the strip overflows. The tab face's MinWidth binds to it.</summary>
        public double TabMin
        {
            get => GetValue(TabMinProperty) is double d ? d : KillerFamily.Windowing.TitleTabs.Narrowest;
            set => SetValue(TabMinProperty, value);
        }

        /// <summary>The widest a tab gets, KillerPDF's 165px (#528) by default. The tab face's MaxWidth binds to it.</summary>
        public double TabMax
        {
            get => GetValue(TabMaxProperty) is double d ? d : 165.0;
            set => SetValue(TabMaxProperty, value);
        }

        /// <summary>The room the new note button and the overflow button each take at the strip's right end.</summary>
        internal const double ButtonRoom = 26;

        /// <summary>
        /// Set while the strip sits in the title bar (Shell/TitleBarTabs.cs). Its tabs land inside the card's
        /// top edge there, clear of both corners, so no tab counts as an end tab and both ends keep their
        /// foot curves. The strip leaves room for a curve left of the first tab and right of the last, and the
        /// tabs go compact so they stand inside the title bar's height.
        /// </summary>
        public bool InTitleBar { get; private set; }

        /// <summary>The room at each end of the tabs for a foot curve while the strip is in the title bar.</summary>
        internal double TitleFlareRoom => InTitleBar ? FlareRoom() : 0;

        /// <summary>A tab's foot curve reaches this far past its side (the theme's tab corner radius). 98SE's tabs have no
        /// curves; its open tab is this much wider than its place instead.</summary>
        internal double FlareRoom() => Classic ? KillerFamily.Windowing.TitleTabs.ClassicOverhang
            : TryFindResource("TabCornerRadius") is CornerRadius r && r.TopLeft > 0 ? Math.Ceiling(r.TopLeft) : 8;

        /// <summary>Set above 100%: a name that is whole at 100% stays whole, and the overflow list takes tabs instead.</summary>
        internal bool WholeNames
        {
            get => _wholeNames;
            set { if (_wholeNames != value) { _wholeNames = value; Refresh(); } }
        }
        private bool _wholeNames;

        /// <summary>How wide a tab has to be for the longest open name, up to TabMax, or 0 where names may fade out.</summary>
        internal double NameRoom()
        {
            if (_set is null || !WholeNames) return 0;
            double Sides(string key) => TabBar.TryFindResource(key) is Thickness t ? t.Left + t.Right : 0;
            // The gap before the name, the divider and a pixel for rounding.
            double around = Sides("TabLabelInset") + 1 + 1 + Sides("TabMargin") + Sides("TabCloseMargin")
                + Math.Max(Sides("TabPadding"), Math.Max(Sides("TabActivePadding"), Sides("TabFocusPadding")))
                + (TabBar.TryFindResource("NoteTabCloseSize") is double close ? close : 24);
            var family = TabBar.TryFindResource("MonoFont") as FontFamily ?? FontFamily;
            double widest = 0;
            foreach (var tab in _set.Tabs)
                widest = Math.Max(widest, MainWindow.TextWidth(this, tab.Title, family, FontWeights.Normal, 12));
            return Math.Min(TabMax, Math.Ceiling(widest + around));
        }

        private static bool Classic => Services.ThemeManager.Current == Services.Theme.SE98;

        public bool TabsAtBottom { get; private set; }
        /// <summary>Set while the notepad is locked or switching: the tabs are kept but never drawn,
        /// so no note title shows over the lock screen.</summary>
        public bool Held { get; set; }
        /// <summary>Set while App Settings' "Open notes in tabs" is off: the one open note keeps its tab
        /// for the bookkeeping, but the strip is never drawn (Shell/NoteTabs.cs, SetTabbedView).</summary>
        public bool Off { get; set; }
        /// <summary>Whether the strip shows: two notes or more open in tabs (KillerUI TitleTabs), on an unlocked notepad, with tabs on.</summary>
        public bool IsShown => !Held && !Off && _set is { } set && KillerFamily.Windowing.TitleTabs.Shows(set.Tabs.Count);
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

        /// <summary>Puts the strip in title bar mode, where its tabs fill the height given, or back in its own row
        /// (Shell/TitleBarTabs.cs).</summary>
        internal void SetTitleBarMode(bool on, double height = 0)
        {
            bool taller = on && TabBar.Height != height;   // also when a Windows contrast theme goes on or off
            if (taller) TabBar.Height = height;
            else if (!on && InTitleBar) TabBar.SetResourceReference(HeightProperty, "TabBandHeight");
            if (InTitleBar == on && !taller) return;
            InTitleBar = on;
            ApplyPlacementChrome();
            Refresh();
        }

        // The tab paddings and the close button's margin. The default tab is about 33px tall, more than the 27px it
        // gets in the title bar, so there each loses its vertical padding down to a few pixels and the close button
        // overhangs its row a little more, and the title still has its full height. The sides keep the theme's values.
        private static readonly string[] TitleCompactPaddings = ["TabPadding", "TabActivePadding", "TabFocusPadding"];

        // 98SE in the title bar. The window draws the tabs behind the strip there (NoteTabs.RetroStrip.cs), so that the
        // bar shows through their cut corners, and the strip's own faces are see-through. A closed tab ends where the page
        // begins and starts lower than the open one, which runs on over the page's two edge lines, so both have the same
        // middle and their titles stand on one row.
        private void ApplyClassicTitle(bool on)
        {
            foreach (string face in new[] { "TabInactiveBrush", "BgFlyout" })
                if (on) TabStripHost.Resources[face] = Brushes.Transparent;
                else TabStripHost.Resources.Remove(face);
            // The new note and overflow buttons are dark on the window's gray, so on the caption they are raised gray buttons
            // like the window's own beside them, as tall and on the same line: the middle of the bar, not of the strip.
            NewTabButton.SetResourceReference(FrameworkElement.StyleProperty, on ? "ChromeButton" : "PaneViewButton");
            TabOverflowButton.SetResourceReference(FrameworkElement.StyleProperty, on ? "ChromeButton" : "GrungeCalendarNavButton");
            var around = on ? new Thickness(2, 0, 2, KillerFamily.Windowing.TitleTabs.Clear + KillerFamily.Windowing.TitleTabs.ClassicFoot)
                            : new Thickness(2, 4, 2, 3 + TitleRoom);
            foreach (var button in new[] { NewTabButton, TabOverflowButton })
            {
                if (on) button.SetResourceReference(HeightProperty, "CaptionButtonHeight"); else button.Height = 20;
                if (button.Margin != around) button.Margin = around;
            }
            if (!on) return;
            foreach (string key in TabPlacementMargins)
                TabBar.Resources[key] = key.StartsWith("TabActive", StringComparison.Ordinal) ? new Thickness(0)
                    : new Thickness(0, KillerFamily.Windowing.TitleTabs.ClassicStep, 0, KillerFamily.Windowing.TitleTabs.ClassicFoot);
            TabBar.Resources["RetroActiveContentMargin"] = new Thickness(0);
        }

        // The title bar has 1 over its parts and 4 under them (TitleBarSize), and its tabs are as tall as all of it. This much
        // more under what is in them puts that on the line of the app's name.
        private double TitleRoom => InTitleBar && !Classic && !SystemParameters.HighContrast
            ? KillerFamily.Windowing.TitleBarSize.Below - KillerFamily.Windowing.TitleBarSize.Above : 0;

        private void ApplyTitleCompact()
        {
            var host = new Thickness(TitleFlareRoom, 0, 0, 0);
            if (TabStripHost.Margin != host) TabStripHost.Margin = host;
            ApplyClassicTitle(InTitleBar && Classic);
            if (InTitleBar && Classic) { TabBar.Resources.Remove("TabCloseMargin"); return; }
            foreach (string key in TitleCompactPaddings)
            {
                if (InTitleBar && Application.Current?.TryFindResource(key) is Thickness t)
                    // 2 at the foot puts the title and its close button in the middle of the tab. The open tab's outline
                    // takes a pixel at the top, so the others leave one there and all of them stay level.
                    TabBar.Resources[key] = new Thickness(t.Left, key == "TabPadding" ? 1 : 0, t.Right, 2 + TitleRoom);
                else TabBar.Resources.Remove(key);
            }
            // The theme's margins stand each tab a few pixels under the band's top. The title bar's tabs fill the band.
            if (InTitleBar)
                foreach (string key in TabPlacementMargins)
                    if (Application.Current?.TryFindResource(key) is Thickness t) TabBar.Resources[key] = new Thickness(t.Left, 0, t.Right, 0);
            if (InTitleBar && Application.Current?.TryFindResource("TabCloseMargin") is Thickness m)
                TabBar.Resources["TabCloseMargin"] = new Thickness(m.Left, m.Top - 2, m.Right, m.Bottom - 2);
            else TabBar.Resources.Remove("TabCloseMargin");
            // The 98SE corner pixels paint window face, which is not what sits behind a tab in the title bar.
            if (InTitleBar) TabBar.Resources["TabRetroCornerVisibility"] = Visibility.Collapsed;
            else TabBar.Resources.Remove("TabRetroCornerVisibility");
        }

        private void OnThemeChanged() { ApplyPlacementChrome(); Refresh(); }

        private double _lastHeight = -1;
        private void TabBar_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            Refresh();
            if (e.HeightChanged && Math.Abs(ActualHeight - _lastHeight) > 0.01) { _lastHeight = ActualHeight; BandChanged?.Invoke(); }
        }

#if NET48
        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            BandChanged?.Invoke();
        }
#endif

        /// <summary>Lays the strip out again after the set, the active tab or the width changed.</summary>
        public void Refresh()
        {
            var visibility = IsShown ? Visibility.Visible : Visibility.Collapsed;
            if (this.Visibility != visibility)
            {
                this.Visibility = visibility;
                BandChanged?.Invoke();
            }
            if (_set is null) return;
            var tabs = _set.Tabs;
            double min = Math.Max(TabMin, NameRoom()), max = Math.Max(min, TabMax);
            double available = Math.Max(0, (TabBar.ActualWidth > 0 ? TabBar.ActualWidth : ActualWidth) - ButtonRoom - 2 * TitleFlareRoom);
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
            bool retroTabs = Classic;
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
            // Both set some of the same keys, and each clears them where its own look is off, so the one in use goes last.
            if (InTitleBar) { ApplyRetroPainted(); ApplyTitleCompact(); }
            else { ApplyTitleCompact(); ApplyRetroPainted(); }
        }

        /// <summary>
        /// 98SE with the strip on top, in its own row or in the title bar: the window's painter (NoteTabs.RetroStrip.cs)
        /// draws every edge of every tab and of the page under them, pixel for pixel as Win98's tab control, so the tabs'
        /// own outlines, bevels, corner pixels and divider lines stand down and each tab is a plain face.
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
            RetroPainted = Classic && !TabsAtBottom;
            RetroPaintedBelow = Classic && TabsAtBottom;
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

        /// <summary>Each tab on the strip, left to right, as the cell the strip gives it, in the given visual's space, and how
        /// much of it shows while it fades in or out.</summary>
        internal System.Collections.Generic.List<(Rect Cell, bool Active, double Opacity)> VisibleCells(Visual to)
        {
            var cells = new System.Collections.Generic.List<(Rect, bool, double)>();
            if (_set is null) return cells;
            foreach (var tab in _set.Tabs)
            {
                if (!tab.IsStripVisible || TabItems.ItemContainerGenerator.ContainerFromItem(tab) is not ContentPresenter cell
                    || cell.ActualWidth <= 0 || !cell.IsVisible) continue;
                cells.Add((cell.TransformToVisual(to).TransformBounds(new Rect(cell.RenderSize)), tab.IsActive, cell.Opacity));
            }
            return cells;
        }

        // On Windows the stroke's constructor gives it the theme's color, which is stronger than one from the template.
        private void OwnMark_Loaded(object sender, RoutedEventArgs e)
        {
#if NET48 || WINDOWS
            var mark = (KillerFamily.Theming.MarkerBack)sender;
            mark.SetBinding(KillerFamily.Theming.MarkerBack.InkProperty, new System.Windows.Data.Binding(nameof(NoteTab.StrokeBrush)));
#endif
        }

        /// <summary>An overflow row's title. A colored note keeps its color here, as on its tab and sidebar row,
        /// through the tab's own contrast converter against the menu; an uncolored one takes the menu's text.</summary>
        internal static TextBlock OverflowTitle(NoteTab tab, Control menu)
        {
            var title = new TextBlock { Text = tab.Title, TextTrimming = TextTrimming.None, TextWrapping = TextWrapping.NoWrap, RenderTransform = new TranslateTransform() };
            if (tab.HasTitleColor)
            {
                var color = new System.Windows.Data.MultiBinding { Converter = new Controls.SelectedTitleConverter() };
                color.Bindings.Add(new System.Windows.Data.Binding(nameof(NoteTab.TitleBrush)) { Source = tab });
                color.Bindings.Add(new System.Windows.Data.Binding(nameof(Control.Background)) { Source = menu });
                title.SetBinding(TextBlock.ForegroundProperty, color);
            }
            return title;
        }

        /// <summary>One menu for every click, filled anew each time, so a second click can close it.</summary>
        private ContextMenu? _overflowMenu;

        private void TabOverflow_Click(object sender, RoutedEventArgs e)
        {
            if (_set is null) return;
            if (_overflowMenu is null) Controls.FlyoutPlacement.CloseOnSecondClick(_overflowMenu = NoteCards.Menu(), TabOverflowButton);
            var menu = _overflowMenu;
            menu.Items.Clear();
            foreach (var tab in _set.Tabs.Where(tab => !tab.IsStripVisible))
            {
                long id = tab.NoteId;
                // Each row leads with the sidebar's open-tab dot (MainWindow.xaml OpenTabDot): 8 px, selection color,
                // in the menu's icon gutter.
                var dot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
                dot.SetResourceReference(Border.BackgroundProperty, "SelectionBg");
                // The title is the tab's own (NoteTabStrip.xaml tabLblClip): a long one fades at the row's
                // right edge and scrolls to its end while the row is under the pointer.
                var title = OverflowTitle(tab, menu);
                var clip = new Border { ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center, Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { title } } };
                var item = new MenuItem
                {
                    Header = clip,
                    Icon = dot,
                    Padding = new Thickness(6, 5, 6, 5),
                };
                Controls.TabTitleScroll.SetHoverSource(clip, item);
                // The menu template sizes the header column to its content, so the clip takes the row's width
                // less the padding and the 16 px icon gutter. It runs over the shortcut column, empty here, so the
                // fade ends as far from the right edge as the dot sits from the left.
                item.SizeChanged += (_, _) => clip.Width = Math.Max(0, item.ActualWidth - item.Padding.Left - item.Padding.Right - 16);
                System.Windows.Automation.AutomationProperties.SetName(item, tab.Title);
                item.Click += (_, _) => TabSelected?.Invoke(id);
                WireOverflowRowDrag(item, id, menu);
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

        /// <summary>Fades the tab out, then has remove take it out of the set. It is called at once when nothing is animated.</summary>
        internal void FadeOut(NoteTab tab, Action remove)
        {
            RepaintFor(Controls.Anim.FadeMs);
            Controls.TabGlide.Close(TabItems, tab, remove);
        }

        // ---- Dragging a tab, the way a card's tiles move while it is being customized (CardBuilder's edit drag) ----
        // A press on a tab, past the drag distance, picks it up: the strip holds the mouse, the tab follows the
        // pointer along the strip, and each tab it passes slides one tab's width out of its way. The order
        // only changes on the drop, and then every tab glides from where it was drawn into its new place. Escape or a
        // lost mouse puts it all back. The tab is selected on the press, as before, so a click is still a click.

        private long? _pressId;
        private bool _dragging;
        private long _dragId;
        private int _dragFrom, _dragTo;
        private double _dragGrab, _dragCell, _dragOffset;
        private System.Collections.Generic.List<NoteTab> _dragTabs = new();
        private readonly System.Collections.Generic.Dictionary<long, double> _shiftTargets = new();
        private Window? _dragWindow;

        /// <summary>Whether a tab is being dragged along the strip.</summary>
        internal bool IsTabDragging => _dragging;

        /// <summary>The width of one tab's cell on the strip.</summary>
        internal double TabCellWidth() =>
            _set?.Tabs.FirstOrDefault(t => t.IsStripVisible) is { } tab && Cell(tab) is { } cell ? cell.ActualWidth : 0;

        /// <summary>Where a tab other than the dragged one is sliding to, in pixels from its own cell.</summary>
        internal double TabShiftTarget(long noteId) => _shiftTargets.TryGetValue(noteId, out double x) ? x : 0;

        /// <summary>How far the dragged tab is drawn from its own cell.</summary>
        internal double TabDragOffset() => _dragging ? _dragOffset : 0;

        private ContentPresenter? Cell(NoteTab tab) => TabItems.ItemContainerGenerator.ContainerFromItem(tab) as ContentPresenter;

        private void Tab_DragDown(object sender, MouseButtonEventArgs e)
        {
            // The close button keeps its own press; a drag starts only on the tab's face.
            for (var node = e.OriginalSource as DependencyObject; node != null && !ReferenceEquals(node, sender);
                 node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
                if (node is ButtonBase) return;
            if (((FrameworkElement)sender).DataContext is not NoteTab tab) return;
            _pressId = tab.NoteId;
            _pressAt = e.GetPosition(TabItems);
        }

        private Point _pressAt;

        private void TabItems_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) { _pressId = null; return; }
            double x = e.GetPosition(TabItems).X;
            if (_dragging) { DragTabTo(x); LightChevron(_overflowId is null && OverChevron(e)); return; }
            if (_pressId is not long id || Math.Abs(x - _pressAt.X) < SystemParameters.MinimumHorizontalDragDistance) return;
            _pressId = null;
            if (BeginTabDrag(id, _pressAt.X)) { Mouse.Capture(TabItems, CaptureMode.SubTree); DragTabTo(x); }
        }

        private void TabItems_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            _pressId = null;
            if (!_dragging) return;
            e.Handled = true;
            // A strip tab let go on the chevron goes into the overflow list instead (KillerShell's OverflowDrag.cs).
            if (_overflowId is null && OverChevron(e))
            {
                long id = _dragId;
                EndTabDrag(commit: false);
                DropTabOnOverflow(id);
                return;
            }
            EndTabDrag(commit: true);
        }

        // ---- Dragging between the strip and the overflow list (KillerShell's OverflowDrag.cs) ----
        // Out of the list: a row pressed and moved past the drag distance closes the list, takes the strip's end
        // slot (the tab there steps into the list), and is picked up under the pointer as a strip tab, so the
        // others slide out of its way as for any tab drag. The drop puts it there and makes it the active tab;
        // Escape or a lost mouse sends it back into the list. Into the list: a strip tab let go on the chevron.

        private long? _overflowId;
        private int _overflowHome, _overflowWindow;

        private void WireOverflowRowDrag(MenuItem item, long id, ContextMenu menu)
        {
            Point? press = null;
            item.PreviewMouseLeftButtonDown += (_, e) => press = e.GetPosition(item);
            item.PreviewMouseLeftButtonUp += (_, _) => press = null;
            item.PreviewMouseMove += (_, e) =>
            {
                if (press is not { } start || e.LeftButton != MouseButtonState.Pressed) return;
                var now = e.GetPosition(item);
                if (Math.Abs(now.X - start.X) < SystemParameters.MinimumHorizontalDragDistance
                    && Math.Abs(now.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                press = null;
                e.Handled = true;
                menu.IsOpen = false;
                // The list holds the mouse while it is open, so the strip takes it a dispatcher turn later.
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() =>
                {
                    if (Mouse.LeftButton != MouseButtonState.Pressed || !BeginOverflowDrag(id)) return;
                    if (Mouse.Capture(TabItems, CaptureMode.SubTree)) DragTabTo(Mouse.GetPosition(TabItems).X);
                    else EndTabDrag(commit: false);
                }));
            };
        }

        /// <summary>Whether an overflow tab is being dragged onto the strip.</summary>
        internal bool IsOverflowDragging => _dragging && _overflowId != null;

        /// <summary>Lifts a tab out of the overflow list onto the strip's end slot and picks it up by its middle.
        /// The end tab farther from the active one steps into the list, so the active tab stays on the strip.</summary>
        internal bool BeginOverflowDrag(long noteId)
        {
            if (_dragging || _set is null || _set.Find(noteId) is not { IsStripVisible: false } tab) return false;
            var shown = _set.Tabs.Where(t => t.IsStripVisible).ToList();
            if (shown.Count < 2) return false;
            int home = _set.Tabs.IndexOf(tab), first = _set.Tabs.IndexOf(shown[0]), last = _set.Tabs.IndexOf(shown[^1]);
            _overflowHome = home;
            _overflowWindow = _tabWindow;
            int to;
            if (home > last)
            {
                // From the list's right side: it takes the last slot, unless the last tab is the active one.
                if (shown[^1].IsActive) { to = last + 1; _tabWindow = first + 1; }
                else to = last;
            }
            else if (shown[0].IsActive) { to = first - 1; _tabWindow = first - 1; }   // from the left, the first is active
            else to = last;                                                         // from the left: the run shifts down one
            TabMoved?.Invoke(noteId, to);
            TabItems.UpdateLayout();
            if (Cell(tab) is not { ActualWidth: > 0 } cell || !tab.IsStripVisible)
            {
                RestoreOverflowTab(noteId);
                return false;
            }
            double middle = cell.TranslatePoint(new Point(cell.ActualWidth / 2, 0), TabItems).X;
            if (!BeginTabDrag(noteId, middle)) { RestoreOverflowTab(noteId); return false; }
            _overflowId = noteId;
            return true;
        }

        private void RestoreOverflowTab(long noteId)
        {
            _tabWindow = _overflowWindow;
            TabMoved?.Invoke(noteId, _overflowHome);
        }

        /// <summary>Sends a strip tab into the overflow list, to the first place past the strip's run, so the next
        /// tab along takes its place. An active tab hands the active state to its strip neighbor first. Only while
        /// there is a list, and never the strip's last tab.</summary>
        internal void DropTabOnOverflow(long noteId)
        {
            if (_set is null || TabOverflowButton.Visibility != Visibility.Visible
                || _set.Find(noteId) is not { IsStripVisible: true } tab) return;
            var shown = _set.Tabs.Where(t => t.IsStripVisible).ToList();
            if (shown.Count < 2) return;
            if (tab.IsActive)
            {
                int i = shown.IndexOf(tab);
                TabSelected?.Invoke((i + 1 < shown.Count ? shown[i + 1] : shown[i - 1]).NoteId);
                shown = _set.Tabs.Where(t => t.IsStripVisible).ToList();
            }
            int cap = shown.Count, from = _set.Tabs.IndexOf(tab), start = _set.Tabs.IndexOf(shown[0]);
            if (start > from) start--;
            start = Math.Max(0, Math.Min(start, _set.Tabs.Count - 1 - cap));
            _tabWindow = start;
            TabMoved?.Invoke(noteId, start + cap);
        }

        private bool OverChevron(MouseEventArgs e)
        {
            if (TabOverflowButton.Visibility != Visibility.Visible) return false;
            var at = e.GetPosition(TabOverflowButton);
            return at.X >= 0 && at.Y >= 0 && at.X <= TabOverflowButton.ActualWidth && at.Y <= TabOverflowButton.ActualHeight;
        }

        // The chevron lights in its hover color while a drop there would send the tab into the list.
        private void LightChevron(bool on) =>
            TabOverflowButton.SetResourceReference(ForegroundProperty, on ? "PrimaryBrush" : "MutedTextBrush");

        private void TabItems_LostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_dragging) EndTabDrag(commit: false);
        }

        private void DragWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape || !_dragging) return;
            e.Handled = true;
            EndTabDrag(commit: false);
        }

        /// <summary>Picks a tab up at a point on the strip (x in the strip's own space). False when it isn't on the strip.</summary>
        internal bool BeginTabDrag(long noteId, double x)
        {
            if (_dragging || _set is null) return false;
            _dragTabs = _set.Tabs.Where(t => t.IsStripVisible).ToList();
            _dragFrom = _dragTabs.FindIndex(t => t.NoteId == noteId);
            if (_dragFrom < 0 || Cell(_dragTabs[_dragFrom]) is not { ActualWidth: > 0 } cell) return false;
            _dragging = true;
            _dragId = noteId;
            _dragTo = _dragFrom;
            _dragGrab = x;
            _dragCell = cell.ActualWidth;
            _dragOffset = 0;
            _shiftTargets.Clear();
            Panel.SetZIndex(cell, 10);
            Mover(cell).BeginAnimation(TranslateTransform.XProperty, null);
            cell.Cursor = Cursors.SizeWE;
            _dragWindow = Window.GetWindow(this);
            if (_dragWindow != null) _dragWindow.PreviewKeyDown += DragWindow_PreviewKeyDown;
            Repaint(true);
            return true;
        }

        /// <summary>Carries the dragged tab to a point on the strip and slides the tabs it has passed.</summary>
        internal void DragTabTo(double x)
        {
            if (!_dragging) return;
            int last = _dragTabs.Count - 1;
            _dragOffset = Math.Max(-_dragFrom * _dragCell, Math.Min((last - _dragFrom) * _dragCell, x - _dragGrab));
            if (Cell(_dragTabs[_dragFrom]) is { } cell) Mover(cell).X = _dragOffset;
            int to = Math.Max(0, Math.Min(last, (int)Math.Round(_dragFrom + _dragOffset / _dragCell)));
            if (to == _dragTo) return;
            _dragTo = to;
            for (int i = 0; i <= last; i++)
            {
                if (i == _dragFrom) continue;
                double target = _dragFrom < to && i > _dragFrom && i <= to ? -_dragCell
                    : _dragFrom > to && i >= to && i < _dragFrom ? _dragCell : 0;
                var tab = _dragTabs[i];
                if (_shiftTargets.TryGetValue(tab.NoteId, out double was) && Math.Abs(was - target) < 0.01) continue;
                _shiftTargets[tab.NoteId] = target;
                if (Cell(tab) is { } other) Slide(other, target, Controls.Anim.RoomMs, null);
            }
        }

        /// <summary>Drops the dragged tab where it is drawn (commit) or puts everything back.</summary>
        internal void EndTabDrag(bool commit)
        {
            if (!_dragging) return;
            _dragging = false;
            if (_dragWindow != null) { _dragWindow.PreviewKeyDown -= DragWindow_PreviewKeyDown; _dragWindow = null; }
            if (ReferenceEquals(Mouse.Captured, TabItems)) TabItems.ReleaseMouseCapture();
            // Where every tab is drawn right now, before the transforms go.
            var drawn = _dragTabs.Select(t => (Tab: t, X: Cell(t) is { } c ? c.TranslatePoint(new Point(), TabItems).X : double.NaN)).ToList();
            foreach (var tab in _dragTabs)
            {
                if (Cell(tab) is not { } cell) continue;
                if (cell.RenderTransform is TranslateTransform t) { t.BeginAnimation(TranslateTransform.XProperty, null); t.X = 0; }
                cell.ClearValue(Panel.ZIndexProperty);
                cell.ClearValue(CursorProperty);
            }
            _shiftTargets.Clear();
            LightChevron(false);
            long? fromList = _overflowId;
            _overflowId = null;
            if (commit && _dragTo != _dragFrom && _set != null)
                TabMoved?.Invoke(_dragId, _set.Tabs.IndexOf(_dragTabs[_dragTo]));
            if (fromList is long listed)
            {
                // Out of the list: the drop makes it the active tab, a cancel sends it back where it was.
                if (commit) TabSelected?.Invoke(listed);
                else { RestoreOverflowTab(listed); _dragTabs = new(); return; }
            }
            TabItems.UpdateLayout();
            // Each tab glides from where it was drawn into its place, the dropped one included.
            foreach (var (tab, x) in drawn)
            {
                if (double.IsNaN(x) || Cell(tab) is not { } cell) continue;
                // First, because it takes the kit's own slide for a tab that moved (TabGlide) off the cell.
                var mover = Mover(cell);
                double from = x - cell.TranslatePoint(new Point(), TabItems).X;
                if (Math.Abs(from) < 0.5) continue;
                mover.X = from;
                Slide(cell, 0, Controls.Anim.SettleMs, null);
            }
            _dragTabs = new();
        }

        // The cell's own translate, made once and kept (a frozen or shared transform can't animate).
        private static TranslateTransform Mover(UIElement cell)
        {
            if (cell.RenderTransform is TranslateTransform { IsFrozen: false } t) return t;
            t = new TranslateTransform();
            cell.RenderTransform = t;
            return t;
        }

        private void Slide(UIElement cell, double to, double ms, Action? done)
        {
            var t = Mover(cell);
            var glide = new System.Windows.Media.Animation.DoubleAnimation(to, Controls.Anim.Length(ms)) { EasingFunction = Controls.Anim.SlideEase };
            _sliding++;
            Repaint(true);
            glide.Completed += (_, _) => { if (--_sliding <= 0) { _sliding = 0; Repaint(_dragging); } done?.Invoke(); };
            t.BeginAnimation(TranslateTransform.XProperty, glide);
        }

        // The window paints parts of the strip itself (98SE's tab edges, the active tab's seal and foot) on its
        // LayoutUpdated, and a moving transform lays nothing out, so while tabs move the strip asks for an arrange
        // pass every frame.
        private int _sliding;
        private bool _repainting;
        private void Repaint(bool on)
        {
            on |= _sliding > 0;
            if (on == _repainting) { if (!on) TabItems.InvalidateArrange(); return; }
            _repainting = on;
            if (on) CompositionTarget.Rendering += OnRenderFrame;
            else { CompositionTarget.Rendering -= OnRenderFrame; TabItems.InvalidateArrange(); }
        }

        private void OnRenderFrame(object? sender, EventArgs e) => TabItems.InvalidateArrange();

        /// <summary>The same for a motion of the kit's (TabGlide), which doesn't say when it ends. The timer comes before
        /// drawing: at its usual priority it waits for a frame that leaves some time over. On a slow computer none does,
        /// because each one lays the window out again, and the frames would never end.</summary>
        private void RepaintFor(double ms)
        {
            if (!Controls.Anim.Enabled || !IsVisible) return;
            _sliding++;
            Repaint(true);
            var end = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Normal)
            { Interval = Controls.Anim.Length(ms).TimeSpan + TimeSpan.FromMilliseconds(60) };
            end.Tick += (_, _) =>
            {
                end.Stop();
                if (--_sliding > 0) return;
                _sliding = 0;
                Repaint(_dragging);
                // A new tab's fade waits for such time too, so on a slow computer it only starts now.
                foreach (var cell in VisibleCells(this))
                    if (cell.Opacity < 1)
                    {
                        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => RepaintFor(Controls.Anim.FadeMs)));
                        break;
                    }
            };
            end.Start();
        }
    }
}
