using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows.Media;

namespace KillerNotes.Shell
{
    /// <summary>A note on the tab strip. The tab holds no text of its own: the one editor loads the
    /// active tab's note from the database, so a background tab can never go stale.</summary>
    public sealed class NoteTab : INotifyPropertyChanged
    {
        internal NoteTab(long noteId) => NoteId = noteId;

        public long NoteId { get; }
        private string _title = "";
        public string Title { get => _title; internal set { if (_title == value) return; _title = value; Notify(); } }
        public bool IsActive { get; internal set; }
        public bool IsFirst { get; internal set; }
        public bool IsLast { get; internal set; }
        /// <summary>The tab just left of the active one. The active tab is the divider on its own
        /// sides, so this one drops its right divider (KillerPDF's BeforeActive).</summary>
        public bool BeforeActive { get; internal set; }
        /// <summary>98SE: the tab just left of the active one, whose right corner sits under the active
        /// tab's white edge and so drops its cut corner (NoteTabStrip.xaml, RetroTabCorners).</summary>
        public bool RetroBeforeActive { get; internal set; }
        /// <summary>False while the tab sits past the strip's width and is reached from the overflow list.</summary>
        public bool IsStripVisible { get; internal set; } = true;
        public bool UseRetroTabChrome => Services.ThemeManager.Current == Services.Theme.SE98;
        public string CloseLabel => $"{Services.LocaleManager.Loc("Str_TT_CloseTab")}: {Title}";

        private string _titleColor = "";
        /// <summary>The note's title color ("" for none), so the tab's label matches its sidebar row.</summary>
        public string TitleColor { get => _titleColor; internal set { value ??= ""; if (_titleColor == value) return; _titleColor = value; Notify(); } }
        public bool HasTitleColor => TitleColor.Length > 0;
        public Brush? TitleBrush
        {
            get
            {
                if (!HasTitleColor) return null;
                try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(TitleColor)); }
                catch { return null; }
            }
        }

        /// <summary>The open tab of a note with a color is filled by a stroke in it, the one behind its name in the list. A theme
        /// with a pencil rings the name instead, in the pencil's own color, and the name has the note's.</summary>
        public string StrokeOwner => "note " + NoteId;
        public Brush? StrokeBrush => TitleBrush is not SolidColorBrush own ? null : Pencil ?? new SolidColorBrush(Stroke(own).Color);
        public Brush? StrokeLetters => System.Windows.SystemParameters.HighContrast ? System.Windows.SystemColors.WindowTextBrush
            : TitleBrush is not SolidColorBrush own ? null
            : Pencil != null ? (Brush)new Controls.SelectedTitleConverter().Convert([own, Ground!], typeof(Brush), null!, System.Globalization.CultureInfo.InvariantCulture)
            : Stroke(own).Dark ? Controls.NameOnStroke.Dark : Controls.NameOnStroke.Light;
        private static Brush? Ground => System.Windows.Application.Current?.TryFindResource("TitleGroundBrush") as Brush;
        private static SolidColorBrush? Pencil => System.Windows.Application.Current?.TryFindResource("PencilBrush") as SolidColorBrush;
        private static (Color Color, bool Dark) Stroke(SolidColorBrush own) => Controls.NameOnStroke.Shade(own.Color, Ground);

        private bool _isMarkdown;
        public bool IsMarkdown { get => _isMarkdown; internal set { if (_isMarkdown == value) return; _isMarkdown = value; Notify(); } }
        /// <summary>The tab's hover text: the whole title, which the tab may cut off, and the note's format.</summary>
        public string TabTip => $"{Title}\n{Services.LocaleManager.Loc(IsMarkdown ? "Str_Card_Markdown" : "Str_Card_Rich")}";

        public event PropertyChangedEventHandler? PropertyChanged;
        internal void Notify() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }

    /// <summary>The open notes, in strip order, with one tab per note.</summary>
    public sealed class NoteTabSet
    {
        private readonly ObservableCollection<NoteTab> _tabs = new();

        public NoteTabSet() => Tabs = new ReadOnlyObservableCollection<NoteTab>(_tabs);

        public ReadOnlyObservableCollection<NoteTab> Tabs { get; }

        /// <summary>The active tab's note, or -1 with no tabs open.</summary>
        public long ActiveId { get; private set; } = -1;

        public bool Contains(long noteId) => Find(noteId) is not null;

        public NoteTab? Find(long noteId) => _tabs.FirstOrDefault(t => t.NoteId == noteId);

        /// <summary>Makes the note's tab active, adding it at the end of the strip if it has none.</summary>
        public NoteTab Open(long noteId)
        {
            var tab = Find(noteId);
            if (tab is null)
            {
                tab = new NoteTab(noteId);
                _tabs.Add(tab);
            }
            ActiveId = noteId;
            Relayout();
            return tab;
        }

        /// <summary>Removes the note's tab. Returns the note to show next when the active tab
        /// closed and another is left, otherwise null.</summary>
        public long? Close(long noteId)
        {
            var tab = Find(noteId);
            if (tab is null) return null;
            int index = _tabs.IndexOf(tab);
            _tabs.Remove(tab);
            long? next = null;
            if (noteId == ActiveId)
            {
                ActiveId = -1;
                if (_tabs.Count > 0) next = _tabs[Math.Min(index, _tabs.Count - 1)].NoteId;
            }
            Relayout();
            return next;
        }

        /// <summary>Drops every tab whose note no longer exists. When the active one went, NextId
        /// names its neighbor, or -1 when nothing is left.</summary>
        public (bool ActiveRemoved, long NextId) Prune(Func<long, bool> exists)
        {
            int activeIndex = _tabs.IndexOf(Find(ActiveId)!);
            bool activeRemoved = false;
            int keptBeforeActive = 0;
            for (int i = 0; i < _tabs.Count; i++)
            {
                if (exists(_tabs[i].NoteId))
                {
                    if (i < activeIndex) keptBeforeActive++;
                    continue;
                }
                if (_tabs[i].NoteId == ActiveId) activeRemoved = true;
                _tabs.RemoveAt(i);
                if (i < activeIndex) activeIndex--;
                i--;
            }
            long next = -1;
            if (activeRemoved)
            {
                ActiveId = -1;
                if (_tabs.Count > 0) next = _tabs[Math.Min(keptBeforeActive, _tabs.Count - 1)].NoteId;
            }
            Relayout();
            return (activeRemoved, next);
        }

        public void Clear()
        {
            _tabs.Clear();
            ActiveId = -1;
        }

        /// <summary>Puts back a saved strip with no tab active. Opening a note then activates its tab.</summary>
        public void Restore(IEnumerable<long> noteIds)
        {
            Clear();
            foreach (long id in noteIds)
                if (!Contains(id)) _tabs.Add(new NoteTab(id));
            Relayout();
        }

        public void Move(long noteId, int index)
        {
            var tab = Find(noteId);
            if (tab is null || index < 0 || index >= _tabs.Count) return;
            _tabs.Move(_tabs.IndexOf(tab), index);
            Relayout();
        }

        /// <summary>Refreshes the strip flags after the set or the active tab changed.</summary>
        public void Relayout()
        {
            int active = _tabs.IndexOf(Find(ActiveId)!);
            bool retro = Services.ThemeManager.Current == Services.Theme.SE98;
            for (int i = 0; i < _tabs.Count; i++)
            {
                var tab = _tabs[i];
                tab.IsActive = i == active;
                tab.IsFirst = i == 0;
                tab.IsLast = i == _tabs.Count - 1;
                tab.BeforeActive = !retro && i + 1 == active;
                tab.RetroBeforeActive = retro && i + 1 == active;
                tab.Notify();
            }
        }

        /// <summary>The strip as "database|id,id,id". Note ids only: titles stay in the database,
        /// which may be encrypted, and never reach the plain settings.</summary>
        public string Serialize(string databaseFile) =>
            databaseFile + "|" + string.Join(",", _tabs.Select(t => t.NoteId));

        /// <summary>The saved note ids when they belong to this database, otherwise none.</summary>
        public static IReadOnlyList<long> Parse(string? saved, string databaseFile)
        {
            if (string.IsNullOrEmpty(saved)) return Array.Empty<long>();
            int bar = saved!.LastIndexOf('|');
            if (bar <= 0 || !string.Equals(saved.Substring(0, bar), databaseFile, StringComparison.OrdinalIgnoreCase))
                return Array.Empty<long>();
            var ids = new List<long>();
            foreach (string part in saved.Substring(bar + 1).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                if (long.TryParse(part, out long id) && !ids.Contains(id)) ids.Add(id);
            return ids;
        }
    }
}
