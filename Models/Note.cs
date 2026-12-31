using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;

namespace KillerNotes.Models
{
    /// <summary>What the notes list's row draws beside its content, whichever of the three kinds of row it is (the
    /// ListBoxItem style in MainWindow.xaml). The Linux app's native build can only bind to a type it knows.</summary>
    public interface ISidebarRow
    {
        string AutomationName { get; }
        List<GroupRail> Rails { get; }
        bool ShowGroupStripe { get; }
        bool HasGroupColor { get; }
        Brush? GroupColorBrush { get; }
        bool IsFirstInGroup { get; }
        bool IsLastInGroup { get; }
        bool IsNested { get; }
    }

    // One sidebar row: a row of the notes table (Engine/NoteRecord.cs, metadata only) plus what
    // the list draws and the change notices that keep it current. The content blob (a FlowDocument
    // saved as a XamlPackage, which carries pasted images and tables inside one zip stream) is
    // loaded separately by NoteStore.LoadContent so the sidebar list stays light.
    public class Note : NoteRecord, INotifyPropertyChanged, ISidebarRow
    {
        // Title/Snippet/Modified are notifying: SaveCurrentNote updates the live sidebar row
        // object in place, and without notification the row's {Binding Title} kept showing the old
        // value until a restart - the 2s autosave's in-place update also matched the rebuilt list,
        // so ReconcileSidebar saw no change and never regenerated the row (#13).
        private string _title = "";
        public override string Title
        {
            get => _title;
            set
            {
                if (_title == value) return;
                _title = value;
                OnChanged(nameof(Title));
                OnChanged(nameof(IsUnnamed));
                OnChanged(nameof(AutomationName));
            }
        }
        public string AutomationName => Title;
        private DateTime _modified;
        public override DateTime Modified
        {
            get => _modified;
            set { if (_modified == value) return; _modified = value; OnChanged(nameof(Modified)); OnChanged(nameof(ModifiedDisplay)); }
        }
        private string _snippet = "";
        public override string Snippet
        {
            get => _snippet;
            set { if (_snippet == value) return; _snippet = value; OnChanged(nameof(Snippet)); }
        }
        private string _titleColor = "";
        // Notifying so the color picker's live preview repaints the sidebar row as the color
        // changes (mirrors GroupColor).
        public override string TitleColor
        {
            get => _titleColor;
            set
            {
                if (_titleColor == value) return;
                _titleColor = value;
                OnChanged(nameof(TitleColor));
                OnChanged(nameof(HasTitleColor));
                OnChanged(nameof(TitleBrush));
            }
        }
        // The note has a tab on the strip (NoteTabs.cs). The row draws a dot at its right side while
        // the tab is open in the background; the open note's row keeps the selection fill instead.
        // Notifying, because opening and closing tabs edit the displayed rows in place (#13 rule),
        // and part of RowSig so a rebuilt row carries it too.
        private bool _isOpenInTab;
        public bool IsOpenInTab
        {
            get => _isOpenInTab;
            set
            {
                if (_isOpenInTab == value) return;
                _isOpenInTab = value;
                OnChanged(nameof(IsOpenInTab));
                OnChanged(nameof(OpenDotVisibility));
                OnChanged(nameof(OpenDotInlineVisibility));
            }
        }
        // The open-tab dot sits centered down the row's right side, under the M↓ badge. A Minimal
        // row is a single line with no room below the badge, so its dot docks beside it instead.
        // Density is part of RowSig, so a density change rebuilds the rows and these with them.
        public Visibility OpenDotVisibility => IsOpenInTab && Density < 2 ? Visibility.Visible : Visibility.Collapsed;
        public Visibility OpenDotInlineVisibility => IsOpenInTab && Density >= 2 ? Visibility.Visible : Visibility.Collapsed;
        // A medium row is the title and one short line, so the row's center falls on the badge itself;
        // there the dot sits on that second line instead, still under the badge.
        public bool OpenDotOnSecondLine => Density == 1;

        // Pinned (1.3.1): sorts to the top of its sidebar section and shows a pin glyph on the
        // row. Notifying because the toggle edits the displayed row in place (#13 rule).
        private bool _pinned;
        public override bool Pinned
        {
            get => _pinned;
            set
            {
                if (_pinned == value) return;
                _pinned = value;
                OnChanged(nameof(Pinned));
                OnChanged(nameof(PinVisibility));
            }
        }
        public Visibility PinVisibility => Pinned ? Visibility.Visible : Visibility.Collapsed;

        // Trash (1.3.1): trashed rows render dimmed under the Trash header and open read-only
        // until restored.
        public double RowOpacity => IsDeleted ? 0.55 : 1.0;

        // Content type (1.3.0): 0 = rich text, the content blob is a XamlPackage; 1 = markdown,
        // the blob is UTF-8 markdown text. Notifying because converting a note edits the live
        // sidebar row in place, and a non-notifying property changed that way never repaints
        // when the rebuilt list carries a matching RowSig (#13).
        private int _format;
        public override int Format
        {
            get => _format;
            set
            {
                if (_format == value) return;
                _format = value;
                OnChanged(nameof(Format));
                OnChanged(nameof(IsMarkdown));
                OnChanged(nameof(FormatBadgeVisibility));
            }
        }
        private bool _detectedMarkdown;
        public override bool DetectedMarkdown
        {
            get => _detectedMarkdown;
            set
            {
                if (_detectedMarkdown == value) return;
                _detectedMarkdown = value;
                OnChanged(nameof(DetectedMarkdown));
                OnChanged(nameof(FormatBadgeVisibility));
            }
        }
        public Visibility FormatBadgeVisibility => IsMarkdown || DetectedMarkdown ? Visibility.Visible : Visibility.Collapsed;

        public string ModifiedDisplay => Modified.ToString("yyyy-MM-dd HH:mm");

        // Sidebar row density (1.1.0): 0 = Comfortable (title, snippet, date, tags),
        // 1 = Compact (title + tags, or title + date when the note has no tags, so an
        // untagged row never collapses to the Minimal look), 2 = Minimal (title only).
        // Set on every note by RefreshList from the app-wide setting after ApplyChips;
        // the row template binds the visibilities.
        public int Density { get; set; }
        public Visibility SnippetVisibility => Density == 0 ? Visibility.Visible : Visibility.Collapsed;
        public Visibility DateVisibility => Density == 0 || (Density == 1 && Chips.Count == 0)
            ? Visibility.Visible : Visibility.Collapsed;
        public Visibility ChipsVisibility => Density <= 1 ? Visibility.Visible : Visibility.Collapsed;

        // Sidebar binding helpers: the row title's DataTrigger switches to TitleBrush only
        // when a color is set, so uncolored titles keep the theme-reactive TextBrush.
        public bool HasTitleColor => TitleColor.Length > 0;
        /// <summary>Whose stroke stands behind the title (Controls/NameOnStroke.cs): the same shape under every name the note gets.</summary>
        public string StrokeOwner => "note " + Id;
        /// <summary>The title is still what a new note starts with.</summary>
        public bool IsUnnamed => HasNoName(Title);
        internal static bool HasNoName(string? title) => string.IsNullOrWhiteSpace(title) || title == Services.LocaleManager.Loc("Str_Untitled");
        public Brush? TitleBrush
        {
            get
            {
                if (!HasTitleColor) return null;
                try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(TitleColor)); }
                catch { return null; }
            }
        }

        // Group-membership cue (#8): notes filed in a group get an indented left stripe in the
        // sidebar so they read as nested under the group header. InGroup drives the indent + stripe
        // visibility; GroupColor is set by BuildSidebarItems from the parent group, so the stripe
        // matches a colored group, else the template falls back to a muted theme stripe.
        // A trashed note keeps its group in the database (restore puts it straight back) but
        // renders under the Trash header, so it must not draw that group's stripe there.
        public bool InGroup => Notebook.Length > 0 && !IsDeleted;
        public bool ShowGroupStripe => InGroup;
        // First/last member of the group (set by BuildSidebarItems) so the connector line can cap
        // its top and bottom cleanly - the segment is bounded to this group instead of running on.
        public bool IsFirstInGroup { get; set; }
        public bool IsLastInGroup { get; set; }
        // Subgroup nesting (1.1.0): depth of this note's owning group (0 = top-level group or
        // ungrouped). GutterWidth reserves the left indent (aligned with the group header);
        // Rails are the ancestor guide lines drawn in that gutter. Set by BuildSidebarItems.
        public int GroupDepth { get; set; }
        public bool IsNested => GroupDepth > 0;   // shared spine style binds this; only headers act on it
        public double GutterWidth => GroupDepth * 14;
        public List<GroupRail> Rails { get; set; } = [];
        private string _groupColor = "";
        public string GroupColor
        {
            get => _groupColor;
            set
            {
                if (_groupColor == value) return;
                _groupColor = value;
                OnChanged(nameof(GroupColor));
                OnChanged(nameof(HasGroupColor));
                OnChanged(nameof(GroupColorBrush));
            }
        }
        public bool HasGroupColor => InGroup && GroupColor.Length > 0;
        public Brush? GroupColorBrush
        {
            get
            {
                if (!HasGroupColor) return null;
                try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(GroupColor)); }
                catch { return null; }
            }
        }

        /// <summary>Colored tag pills for the sidebar card, rebuilt by MainWindow
        /// (Tags.cs BuildChips) from the Tags CSV + the per-database definitions.</summary>
        public List<TagChip> Chips { get; } = [];

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>One rendered tag pill (background = tag color, foreground by luminance).</summary>
    public class TagChip
    {
        public string Name { get; set; } = "";
        public Brush Background { get; set; } = Brushes.Gray;
        public Brush Foreground { get; set; } = Brushes.White;
    }

    /// <summary>One ancestor guide line drawn in a sidebar row's left gutter: a thin vertical
    /// rule in an ancestor group's color, so a parent's line runs down the left of its child
    /// subgroups (containment). One per nesting level above the row. Built by BuildSidebarItems.</summary>
    public class GroupRail
    {
        public int Level { get; set; }           // nesting level of the ancestor this rail represents
        public bool HasColor { get; set; }       // false = uncolored ancestor, template uses the muted theme line
        public Brush? Brush { get; set; }
        public bool IsLast { get; set; }          // this row is the bottom of the ancestor's subtree, where its line ends
    }

    /// <summary>Sidebar group header row (#4). Lives in the composite sidebar list next
    /// to Note items; the implicit DataTemplate keys off the type. Not selectable - a
    /// header click toggles collapse instead (Groups.cs).</summary>
    public class GroupHeader : INotifyPropertyChanged, ISidebarRow
    {
        // Subgroups (1.1.0): Path is the group's full identity (top-level = its name; a child =
        // parentPath + GroupSep + leaf). Name is the LEAF only, shown in the sidebar; every
        // NoteStore call keys off Path. Depth (0 = top-level) drives the row's left indent;
        // GutterWidth reserves it and Rails are the ancestor guide lines drawn in that gutter.
        public string Path { get; set; } = "";
        public int Depth { get; set; }
        public bool IsNested => Depth > 0;   // a subgroup: its own spine starts just above its header text (see the spine style in MainWindow.xaml)
        public double GutterWidth => Depth * 14;
        public List<GroupRail> Rails { get; set; } = [];
        public string Name { get; set; } = "";
        public string AutomationName => Name;
        public int Count { get; set; }
        public bool Collapsed { get; set; }
        private string _nameColor = "";
        public string NameColor   // "#RRGGBB", "" = follow the theme
        {
            get => _nameColor;
            set
            {
                if (_nameColor == value) return;
                _nameColor = value;
                OnChanged(nameof(NameColor));
                OnChanged(nameof(HasColor));
                OnChanged(nameof(NameBrush));
                OnChanged(nameof(HasGroupColor));
                OnChanged(nameof(GroupColorBrush));
            }
        }
        public string Chevron => ((char)(Collapsed ? 0xE76C : 0xE70D)).ToString();   // MDL2 ChevronRight / ChevronDown
        public string CountDisplay => Count == 0 ? "" : Count.ToString();

        // Sidebar density (set by BuildSidebarItems from the app-wide setting): the compact
        // modes trim the header's breathing room too, not just the note rows. The header
        // template binds these instead of hardcoding its Padding/Margin.
        public int Density { get; set; }
        public Thickness HeaderPadding => new(0);
        // Leave a small, density-aware breath below the name before its first child.
        // The old values over-collapsed the header row and made the first note appear
        // attached to the label (especially obvious with brightly colored groups).
        public Thickness HeaderMargin => Density switch
        {
            0 => new Thickness(0, 0, 0, -2),
            1 => new Thickness(0, 0, 0, -4),
            _ => new Thickness(0, -2, 0, -5),
        };

        // Header-name binding helpers, mirroring Note.HasTitleColor / TitleBrush: the
        // DataTrigger switches to NameBrush only when a color is set, else theme TextBrush.
        public bool HasColor => NameColor.Length > 0;
        /// <summary>Whose stroke stands behind the name (Controls/NameOnStroke.cs).</summary>
        public string StrokeOwner => "group " + Path;
        /// <summary>How high that is. The rows of the denser lists are closer, and 4 stay free between two strokes.</summary>
        public double StrokeHeight => Density switch { 0 => 28, 1 => 26, _ => 23 };
        public Brush? NameBrush
        {
            get
            {
                if (!HasColor) return null;
                try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(NameColor)); }
                catch { return null; }
            }
        }

        // The group's colored spine (the shared container line). It's always on the header and caps
        // the top; when collapsed the header IS the whole line so it caps the bottom too (a short
        // pill), and when expanded the line runs on down through the notes. This replaces the
        // chevron - the line growing to reveal the notes is the expand/collapse affordance.
        public bool ShowGroupStripe => true;
        public bool IsFirstInGroup => true;
        public bool IsLastInGroup => Collapsed;
        public bool HasGroupColor => HasColor;
        public Brush? GroupColorBrush => NameBrush;

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>The Trash section header at the bottom of the sidebar (1.3.1). One per
    /// database, present only while the trash holds something. Not selectable: a click
    /// toggles collapse, right-click offers Empty trash (Trash.cs). Carries the same
    /// binding surface as GroupHeader so the shared row container template finds every
    /// property it asks for, with the stripe and rails switched off.</summary>
    public class TrashHeader : ISidebarRow
    {
        public string AutomationName => Application.Current?.TryFindResource("Str_Trash")?.ToString() ?? "Trash";
        public int Count { get; set; }
        public bool Collapsed { get; set; }
        public int Density { get; set; }
        public string CountDisplay => Count == 0 ? "" : Count.ToString();
        public Thickness HeaderPadding => new(0);
        public Thickness HeaderMargin => Density switch
        {
            0 => new Thickness(0, 6, 0, -2),
            1 => new Thickness(0, 4, 0, -4),
            _ => new Thickness(0, 2, 0, -5),
        };

        // Row container bindings (see the ListBoxItem template in MainWindow.xaml).
        public int Depth => 0;
        public bool IsNested => false;
        public double GutterWidth => 0;
        public List<GroupRail> Rails { get; } = [];
        public bool ShowGroupStripe => false;
        public bool IsFirstInGroup => false;
        public bool IsLastInGroup => false;
        public bool HasGroupColor => false;
        public Brush? GroupColorBrush => null;
    }
}
