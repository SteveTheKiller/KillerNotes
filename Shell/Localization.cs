using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerNotes.Controls;

namespace KillerNotes.Shell
{
    // Language picker + live-relocalization glue (KillerScan pattern). Static
    // {DynamicResource Str_*} XAML updates itself on a dictionary swap; everything
    // assembled in code (shortcut rows, keyboard map, status line, tooltips set from
    // code) is re-applied by RelocalizeDynamicUi.
    public partial class MainWindow
    {
        /// <summary>Look up a localized string; falls back to the key name if missing.</summary>
        private string Loc(string key) => Application.Current?.TryFindResource(key) as string ?? key;

        // ---- Language menu (rail button next to the theme picker) ----

        private void LangButton_Click(object sender, RoutedEventArgs e)
        {
            if (LangMenu.IsOpen) { LangMenu.IsOpen = false; return; }
            BuildLanguageMenu(LangMenu);
            FlyoutPlacement.UsePane(ContentPane);
            FlyoutPlacement.Attach(LangMenu, null);   // a big menu: always the pane corner
            LangMenu.IsOpen = true;
            Anim.FadeIn(LangMenu);
        }

        // English pinned on top; the rest alphabetical by locale code (the file name).
        private static readonly (Services.Locale Loc, string Name, string Code)[] Languages =
        [
            (Services.Locale.EnUS, "English",    "en-US"),
            (Services.Locale.Ar,   "العربية", "ar"),
            (Services.Locale.Bn,   "বাংলা",       "bn"),
            (Services.Locale.CsCZ, "Čeština",    "cs-CZ"),
            (Services.Locale.De,   "Deutsch",    "de-DE"),
            (Services.Locale.Es,   "Español",    "es"),
            (Services.Locale.FaIR, "فارسی", "fa-IR"),
            (Services.Locale.Fr,   "Français",   "fr-FR"),
            (Services.Locale.HeIL, "עברית", "he-IL"),
            (Services.Locale.HiIN, "हिन्दी",     "hi-IN"),
            (Services.Locale.HuHU, "Magyar",      "hu-HU"),
            (Services.Locale.IdID, "Bahasa Indonesia", "id-ID"),
            (Services.Locale.ItIT, "Italiano",    "it-IT"),
            (Services.Locale.JaJP, "日本語",      "ja-JP"),
            (Services.Locale.KkKZ, "Қазақша",     "kk-KZ"),
            (Services.Locale.KoKR, "한국어",      "ko-KR"),
            (Services.Locale.NbNO, "Norsk bokmål",      "nb-NO"),
            (Services.Locale.PlPL, "Polski",      "pl-PL"),
            (Services.Locale.PtBR, "Português (Brasil)",     "pt-BR"),
            (Services.Locale.RuRU, "Русский",     "ru-RU"),
            (Services.Locale.SlSI, "Slovenščina", "sl-SI"),
            (Services.Locale.SvSE, "Svenska",     "sv-SE"),
            (Services.Locale.TrTR, "Türkçe",     "tr-TR"),
            (Services.Locale.UkUA, "Українська", "uk-UA"),
            (Services.Locale.UrPK, "اردو", "ur-PK"),
            (Services.Locale.ViVN, "Tiếng Việt", "vi-VN"),
            (Services.Locale.ZhCN, "中文 (简体)", "zh-CN"),
            (Services.Locale.ZhTW, "中文 (繁體)", "zh-TW"),
        ];

        private void BuildLanguageMenu(ContextMenu menu)
        {
            menu.Items.Clear();
            var current = Services.LocaleManager.Current;
            // KillerUI's language menu: each hover row sits 8px from the card's outer edge, and the
            // divider sits 8px from the hover boxes on both sides.
            var columns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(15, 7, 5, 7) };
            // 226 = the old 200 plus the 18px flag and its 8px gap, so long names keep their room.
            var left = new StackPanel { Width = 226 };
            var right = new StackPanel { Width = 226 };
            var divider = new Border
            {
                Width = 1,
                Margin = new Thickness(6, 8, 16, 8),
                Opacity = 0.18,
                IsHitTestVisible = false,
                OpacityMask = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
                    GradientStops =
                    {
                        new GradientStop(Colors.Transparent, 0),
                        new GradientStop(Colors.Black, 0.15),
                        new GradientStop(Colors.Black, 0.85),
                        new GradientStop(Colors.Transparent, 1),
                    },
                },
            };
            divider.SetResourceReference(Border.BackgroundProperty, "TextBrush");
            columns.Children.Add(left);
            columns.Children.Add(divider);
            columns.Children.Add(right);
            // Only the languages this app builds in, so no row leaves it on English (ShippedLanguages.cs).
            var shipped = Array.FindAll(Languages, l => Services.ShippedLanguages.Ships(Services.LocaleManager.FileFor(l.Loc)));
            int half = (shipped.Length + 1) / 2;
            int index = 0;

            foreach (var (loc, name, code) in shipped)
            {
                // The row's height comes from the label plus an even pad, never from the 18px flag:
                // a flag taller than the text centered the label on a half pixel, which knocked the
                // radio ring 1.5px off its capitals in 98SE. The pad keeps the rows as roomy as before.
                var grid = new Grid { MinWidth = 138, Margin = new Thickness(0, 2, 0, 2) };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var flag = KillerNotes.Controls.LanguageFlags.Badge(loc);
                flag.Margin = new Thickness(0, -4, 8, -4);
                var nameBlock = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center };
                // Each name reads in its own language's direction, so the Brazilian Portuguese name keeps
                // its parentheses in a right-to-left menu and the Arabic name keeps its order in a left-to-right one.
                nameBlock.FlowDirection = Services.LayoutDirection.For(new System.Globalization.CultureInfo(code));
                Grid.SetColumn(nameBlock, 1);
                var codeBlock = new TextBlock
                {
                    Text = code,
                    Margin = new Thickness(12, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Right,
                };
                codeBlock.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
                Grid.SetColumn(codeBlock, 2);
                grid.Children.Add(flag);
                grid.Children.Add(nameBlock);
                grid.Children.Add(codeBlock);

                var item = new RadioButton
                {
                    Content = grid,
                    Tag = loc.ToString(),
                    GroupName = "LangGroup",
                    Style = (Style)FindResource("ThemeRadio"),
                    IsChecked = loc == current,
                };
                // The content is a grid, so a screen reader would hear nothing; it reads the language.
                System.Windows.Automation.AutomationProperties.SetName(item, name);
                item.Checked += Lang_Click;
                (index++ < half ? left : right).Children.Add(item);
            }
            // The rows' 8px gap is for between rows; under the last one it would double the bottom edge.
            foreach (var column in new[] { left, right })
                if (column.Children.Count > 0 && column.Children[column.Children.Count - 1] is FrameworkElement last)
                    last.Margin = new Thickness(last.Margin.Left, last.Margin.Top, last.Margin.Right, 0);

            // PanelMenuItem is the gutter-free container for custom menu panels, as in KillerUI.
            var panel = new MenuItem
            {
                Header = columns,
                StaysOpenOnClick = true,
                Style = (Style)FindResource("PanelMenuItem"),
            };
            panel.SetResourceReference(System.Windows.Automation.AutomationProperties.NameProperty, "Str_TT_Language");
            menu.Items.Add(panel);
        }

        private void Lang_Click(object sender, RoutedEventArgs e)
        {
            if (sender is RadioButton mi && mi.Tag is string tag
                && Enum.TryParse<Services.Locale>(tag, out var loc))
            {
                var direction = Services.LayoutDirection.Current;
                Services.LocaleManager.Apply(loc);
                RelocalizeDynamicUi();
                // A switch across reading directions re-reads every row, whose titles and chevrons
                // follow the interface's direction (Controls/RightToLeftConverters.cs), and every
                // empty line of the open note, which starts on the interface's side (TextDirection.cs).
                if (Services.LayoutDirection.Current != direction)
                {
                    RefreshList(preserveScroll: true);
                    ApplyNoteTextDirection();
                }
                LangMenu.IsOpen = false;
            }
        }

        /// <summary>Re-applies strings to UI assembled in code, so a live language switch
        /// updates them. Static {DynamicResource Str_*} XAML updates itself.</summary>
        private void RelocalizeDynamicUi()
        {
            // Shortcut rows (list view) are built from KsTable into two columns - clear both and rebuild.
            BuildShortcutRows();                     // Shortcuts.cs (clears both columns itself)
            InitLockOptions();                       // LockNow.cs (idle choices are built in code)
            InitQuickNoteOptions();                  // QuickNote.cs (shortcut choices)
            ApplyJumpList();                         // QuickNote.cs (the taskbar's Quick note task)
            RefreshQuickNoteState();
            if (_overlayFocus.ActiveOverlay == ShortcutsOverlay) FocusKeyboardOverlay();

            // Keyboard map: rebuilt lazily on next open; if already built, repaint the
            // current layer so keycap captions pick up the new language.
            if (_kbBuilt)
            {
                _kbBuilt = false;                    // force a rebuild (hint text etc.)
                if (ShortcutKeyboardHost.Visibility == Visibility.Visible)
                    ApplyShortcutView(keyboard: true);
            }

            // Sidebar collapse tooltip is set from code (Sidebar.cs).
            ApplySidebarState();
            UpdateNewNoteLabel();   // re-pick the "New note" wording for the new language
            UpdateSortButtons();
            if (NoteCard.IsOpen) FillNoteCard(_cardNotes);
            if (GroupCard.IsOpen && _ctxGroup != null) FillGroupCard(_ctxGroup);

            // Lock/preview tooltips and the status line refresh on their next change;
            // reset the status line to the neutral count now.
            if (NotesList.ItemsSource != null)
                StatusText.Text = DefaultStatus();
            UpdateGlobalSearchCount();
        }
    }
}
