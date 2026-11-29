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
            double available = Math.Max(0, (TabBar.ActualWidth > 0 ? TabBar.ActualWidth : ActualWidth) - 26);
            bool overflow = available / 160 < tabs.Count;
            int count = overflow ? Math.Max(1, (int)((available - 26) / 160)) : tabs.Count;
            count = Math.Min(count, tabs.Count);
            TabOverflowButton.Visibility = overflow ? Visibility.Visible : Visibility.Collapsed;
            double stripAvailable = Math.Max(0, available - (overflow ? 26 : 0));
            // KillerPDF's 165px tab (#528), matching the tab face's MaxWidth in NoteTabStrip.xaml.
            TabStripHost.Width = Math.Max(0, Math.Min(stripAvailable, count * 165));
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
                tab.IsFirst = i == _tabWindow;
                tab.IsLast = fills && i == _tabWindow + count - 1;
                tab.BeforeActive = !retroTabs && i + 1 == active && i >= _tabWindow;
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
            // 98SE keeps Win98's single light source below the card, as KillerPDF does: RetroTabBorder
            // draws the tabs' edges instead of flipping the top strip's bevels.
            bool retroBottom = bottom && Services.ThemeManager.Current == Services.Theme.SE98;
            // The kit's bottom tab fills with MenuBackgroundBrush, which is KillerPDF's page. Here the
            // page is the note card, so the tabs read that key as the card's face. Set before the edges
            // flip on, so the first frame already paints it.
            if (retroBottom && Application.Current?.TryFindResource("ContentPaneBrush") is Brush page)
                TabStripHost.Resources["MenuBackgroundBrush"] = page;
            else TabStripHost.Resources.Remove("MenuBackgroundBrush");
            if (retroBottom) TabBar.Resources["TabRetroBottomEdges"] = true;
            else TabBar.Resources.Remove("TabRetroBottomEdges");
            foreach (string key in TabPlacementMargins)
            {
                if (bottom && Application.Current?.TryFindResource(key) is Thickness margin)
                {
                    var reversed = new Thickness(margin.Left, margin.Bottom, margin.Right, margin.Top);
                    if (!Equals(TabBar.Resources[key], reversed)) TabBar.Resources[key] = reversed;
                }
                else TabBar.Resources.Remove(key);
            }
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

        private void TabBar_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            e.Handled = true;
            long? id = null;
            for (var node = e.OriginalSource as DependencyObject; node != null && !ReferenceEquals(node, TabBar);
                 node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
                if (node is FrameworkElement { DataContext: NoteTab tab }) { id = tab.NoteId; break; }
            // From the keyboard (Shift+F10 or the menu key) there is no pointer, so the card opens under what has focus.
            bool keyboard = e.CursorLeft < 0 || e.CursorTop < 0;
            var target = keyboard && e.OriginalSource is UIElement source ? source : TabBar;
            CardRequested?.Invoke(id, target, keyboard);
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
