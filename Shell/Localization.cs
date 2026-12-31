using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using KillerNotes.Controls;

namespace KillerNotes.Shell
{
    // The language menu's window half (KillerUI's Shell/Language.cs): the handler the XAML binds to,
    // and putting the strings that were set from code back after a live language change. Static
    // {DynamicResource Str_*} XAML updates itself on a dictionary swap; everything assembled in code
    // (shortcut rows, keyboard map, status line, tooltips set from code) is re-applied by
    // RelocalizeDynamicUi. The menu itself is the kit's Controls/LanguageMenu.cs.
    public partial class MainWindow
    {
        /// <summary>Look up a localized string; falls back to the key name if missing.</summary>
        private string Loc(string key) => Application.Current?.TryFindResource(key) as string ?? key;

        private LanguageMenu _languageMenu = null!;
        private FlowDirection _languageDirection;

        /// <summary>Called from the constructor once the rail exists.</summary>
        private void InitLanguageMenu()
        {
            _languageDirection = Services.LayoutDirection.Current;
            _languageMenu = new LanguageMenu(LangMenu, LangButton, ContentPane, LanguageChanged);
            // The kit rebuilds the rows on every open and on a turn; name them as they arrive.
            ((System.Collections.Specialized.INotifyCollectionChanged)LangMenu.Items).CollectionChanged += (_, _) => NameLanguageRows();
            // In a short window they scroll. They open at the top, or further down where the row in use would be out of sight.
            foreach (var menu in new[] { LangMenu, ThemeMenu })
            {
                menu.Opened += (_, _) =>
                {
                    FindDescendant<ScrollViewer>(menu)?.ScrollToTop();
                    Dispatcher.BeginInvoke(new System.Action(() => PickedRow(menu)?.BringIntoView()), System.Windows.Threading.DispatcherPriority.Loaded);
                };
#if !NET48
                // WPF scrolls to a row the arrow keys reach. Not for a click, which would lose the row under the mouse.
                menu.AddHandler(Avalonia.Input.InputElement.GotFocusEvent, (_, e) =>
                {
                    if (e.NavigationMethod != Avalonia.Input.NavigationMethod.Pointer && e.Source is FrameworkElement row and not MenuItem) row.BringIntoView();
                }, handledEventsToo: true);
#endif
            }
            // Translator test mode (--lang-file): a saved edit re-applies the strings, so rebuild
            // the code-built ones the same way a language switch does.
            Services.LocaleManager.ExternalReloaded += LanguageChanged;
            // The event is static, so a closed window would stay subscribed and alive.
            Closed += (_, _) => Services.LocaleManager.ExternalReloaded -= LanguageChanged;
        }

        /// <summary>The language or theme in use, in its open menu.</summary>
        private static RadioButton? PickedRow(DependencyObject root)
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
                if (child is RadioButton { IsChecked: true } row) return row;
                if (PickedRow(child) is { } deeper) return deeper;
            }
            return null;
        }

        private void LangButton_Click(object sender, RoutedEventArgs e) => _languageMenu.Open();

        /// <summary>The kit builds each row's content as a grid, so a screen reader would hear nothing.
        /// Every open names each row after its language and the panel after the button (issue 22's
        /// screen reader work), without touching the kit's file.</summary>
        private void NameLanguageRows()
        {
            if (LangMenu.Items.Count == 0 || LangMenu.Items[0] is not MenuItem { Header: StackPanel columns } panel) return;
            panel.SetResourceReference(AutomationProperties.NameProperty, "Str_TT_Language");
            foreach (var column in columns.Children.OfType<StackPanel>())
                foreach (var row in column.Children.OfType<RadioButton>())
                    if (row.Content is Grid grid && grid.Children.OfType<TextBlock>().FirstOrDefault() is { } name)
                        AutomationProperties.SetName(row, name.Text);
        }

        /// <summary>After a language change: the code-built strings, and on a switch across reading
        /// directions every row, whose titles and chevrons follow the interface's direction
        /// (Controls/RightToLeftConverters.cs), and every empty line of the open note, which starts
        /// on the interface's side (TextDirection.cs).</summary>
        private void LanguageChanged()
        {
            RelocalizeDynamicUi();
            var direction = Services.LayoutDirection.Current;
            if (direction == _languageDirection) return;
            _languageDirection = direction;
            RefreshList(preserveScroll: true);
            ApplyNoteTextDirection();
        }

        /// <summary>Re-applies strings to UI assembled in code, so a live language switch
        /// updates them. Static {DynamicResource Str_*} XAML updates itself.</summary>
        private void RelocalizeDynamicUi()
        {
            RenewShortcutViews();                    // KeyboardMap.cs (the list and the keyboard map)
            InitLockOptions();                       // LockNow.cs (idle choices are built in code)
            InitQuickNoteOptions();                  // QuickNote.cs (shortcut choices)
            ApplyJumpList();                         // QuickNote.cs (the taskbar's Quick note task)
            RefreshQuickNoteState();
            if (_overlayFocus.ActiveOverlay == ShortcutsOverlay) FocusKeyboardOverlay();

            // Sidebar collapse tooltip is set from code (Sidebar.cs).
            ApplySidebarState();
            WrapSidebarToolbar();   // "New note" has another width now
            FitSearchHint();        // TitleSearch.cs
            UpdateSortButtons();
            if (NoteCard.IsOpen) FillNoteCard(_cardNotes);
            if (GroupCard.IsOpen && _ctxGroup != null) FillGroupCard(_ctxGroup);

            // Lock/preview tooltips and the status line refresh on their next change;
            // reset the status line to the neutral count now.
            if (NotesList.ItemsSource != null)
                StatusText.Text = DefaultStatus();
            UpdateGlobalSearchCount();
            WriteSaveState();       // SaveState.cs
            RefreshBacklinks();     // Backlinks.cs
            UpdateBackupHealth();   // Backup.cs
            ShowSyncState();        // NoteSyncing.cs
            if (Services.NoteStore.IsOpen)
            {
                // The tab of a note without a title says so in the app's language (NoteTabs.cs).
                RenameActiveTab(TitleBox.Text ?? "");
                SyncTabsWithList();
            }
        }
    }
}
