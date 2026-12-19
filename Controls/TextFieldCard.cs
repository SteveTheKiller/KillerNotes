using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KillerFamily.Controls;
using KillerNotes.Services;
using KillerNotes.Shell;

namespace KillerNotes.Controls
{
    /// <summary>
    /// Every text box's right-click card: Cut, Copy, Paste, Undo, Redo and Select all as tiles (family card rules, NoteCards),
    /// in place of WPF's stock menu or plain rows. Class handlers reach every TextBox and PasswordBox, the ones
    /// built in code and in dialogs too. A box gets the card when it has no menu of its own or carries the
    /// app's TextInputContextMenu (AppStyles.xaml, tagged here); the editor's own card (EditorCard.cs) is a
    /// RichTextBox and is left alone. The card is filled as it opens, so a tile is dimmed when its command
    /// can't run, and a tile hands the caret back to its box before it acts.
    /// </summary>
    internal static class TextFieldCard
    {
        /// <summary>The Tag on a menu this class fills (AppStyles.xaml TextInputContextMenu carries it too).</summary>
        internal const string Tag = "TextFieldCard";

        private static bool _registered;

        internal static void Register()
        {
            if (_registered) return;
            _registered = true;
#if NET48
            foreach (var type in new[] { typeof(TextBox), typeof(PasswordBox) })
            {
                // Before the stock editor menu: a pointer or keyboard request assigns the card first.
                EventManager.RegisterClassHandler(type, UIElement.PreviewMouseRightButtonDownEvent,
                    new MouseButtonEventHandler((sender, _) => Assign(sender)), handledEventsToo: true);
                EventManager.RegisterClassHandler(type, Keyboard.PreviewKeyDownEvent,
                    new KeyEventHandler((sender, e) =>
                    {
                        if (OpensCard(e.Key, e.SystemKey, Keyboard.Modifiers)) Assign(sender);
                    }), handledEventsToo: true);
                EventManager.RegisterClassHandler(type, FrameworkElement.ContextMenuOpeningEvent,
                    new ContextMenuEventHandler((sender, _) => Fill(sender)), handledEventsToo: true);
            }
#else
            // One request covers the right button, the Apps key and Shift+F10, and it reaches the box before its menu opens.
            Avalonia.Input.InputElement.ContextRequestedEvent.AddClassHandler<Avalonia.Controls.TextBox>((box, _) =>
            {
                Assign(box);
                Fill(box);
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
#endif
        }

        /// <summary>The Apps key or Shift+F10. WPF reports F10 as Key.System with the F10 in SystemKey, so a check
        /// on e.Key alone never saw Shift+F10 and the box got WPF's stock menu. Ctrl+Shift+F10 is Save as, not the card.</summary>
        internal static bool OpensCard(Key key, Key systemKey, ModifierKeys modifiers) =>
            key == Key.Apps || (key == Key.System ? systemKey : key) == Key.F10 && modifiers == ModifierKeys.Shift;

        private static void Assign(object sender)
        {
            if (sender is Control box && box.ContextMenu == null) box.ContextMenu = new ContextMenu { Tag = Tag };
        }

        private static void Fill(object sender)
        {
            if (sender is Control { ContextMenu: { Tag: Tag } menu } box) Fill((ContextMenu)menu, box);
        }

        /// <summary>Fills a text box's card for the box as it is now, for the opening card and for tests.</summary>
        internal static ContextMenu Fill(ContextMenu menu, Control box)
        {
            CardTile Act(string id, string glyph, string caption, string keys, RoutedUICommand command) =>
                new(glyph, LocaleManager.Loc(caption), keys, () => { box.Focus(); command.Execute(null, box); },
                    Enabled: command.CanExecute(null, box)) { Id = id };
            NoteCards.Prepare(menu).Tag = Tag;
            // Every tile keeps its spot; one whose command can't run sits dimmed, like the editor card's Cut and Copy
            // with nothing selected (1.8.1). Undo and Redo light up once the box has an edit to take back or redo.
            menu.Items.Add(NoteCards.Grid(menu, new[]
            {
                Act("cut", "", "Str_Ctx_Cut", "Ctrl+X", ApplicationCommands.Cut),
                Act("copy", "", "Str_Ctx_Copy", "Ctrl+C", ApplicationCommands.Copy),
                Act("paste", "", "Str_Ctx_Paste", "Ctrl+V", ApplicationCommands.Paste),
                Act("undo", "", "Str_Kb_Undo", "Ctrl+Z", ApplicationCommands.Undo),
                Act("redo", "", "Str_Kb_Redo", "Ctrl+Y", ApplicationCommands.Redo),
                Act("selectall", "", "Str_Ctx_SelectAll", "Ctrl+A", ApplicationCommands.SelectAll),
            }));
            return menu;
        }
    }
}
