using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using KillerFamily.Controls;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    // The editor card (1.7.0, KillerUI tiles in 1.7.1): the editor's right-click menu as one tile grid
    // (MainWindow.xaml EditorCard, built here each time it opens). Every tile calls the handler its old
    // menu row called, so Ctrl+X, Alt+Shift+A, F4 and the rest still reach the same code, and every tile
    // shows that key on its second line. A tile closes the card BEFORE it acts (the kit's tile Click):
    // Link, Edit recording and Table style open dialogs, and a card left open under a modal dialog keeps
    // its popup on screen.
    public partial class MainWindow
    {
        /// <summary>The Preview gate: visible while the open note is a detected markdown note. Preview.cs owns
        /// it and F4 (Shortcuts.cs) reads it; it is not on the card, the card shows a Preview tile for it.</summary>
        private readonly MenuItem PreviewMenuItem = new() { Visibility = Visibility.Collapsed };

        /// <summary>Kept for InitEditor's call order; the card wires each tile as it builds it.</summary>
        private void InitEditorCard() { }

        /// <summary>The tiles for what was right-clicked: the clipboard always, Link and List on text, the
        /// markdown tools on a markdown note, the recording tiles on a recording, the table tiles in a table
        /// cell, the view tiles on text. Called from Editor_ContextMenuOpening after UpdateTableMenu.</summary>
        private void FillEditorCard(bool onObject, bool hasText, bool onRecording)
        {
            NoteCards.Prepare(EditorCard);
            CardTile Act(string id, string glyph, string caption, string? keys, Action run, bool enabled = true) =>
                new(glyph, Loc(caption), keys, run, false, enabled) { Id = id };
            CardTile Click(string id, string glyph, string caption, string? keys, RoutedEventHandler run, bool enabled = true) =>
                Act(id, glyph, caption, keys, () => run(this, new RoutedEventArgs()), enabled);

            var groups = new List<IEnumerable<CardTile>>
            {
                new[]
                {
                    // Cut and Copy need something to act on: a selection, or for Copy the image under the pointer.
                    // With nothing selected they sit dimmed.
                    Act("cut", "\uE8C6", "Str_Ctx_Cut", "Ctrl+X", () => ApplicationCommands.Cut.Execute(null, Editor),
                        !Editor.IsReadOnly && !Editor.Selection.IsEmpty),
                    Click("copy", "\uE8C8", "Str_Ctx_Copy", "Ctrl+C", EditorCopyMenuItem_Click,
                        PictureClicked || !Editor.Selection.IsEmpty),
                    Act("paste", "\uE77F", "Str_Ctx_Paste", "Ctrl+V", () => ApplicationCommands.Paste.Execute(null, Editor),
                        ApplicationCommands.Paste.CanExecute(null, Editor)),
                },
            };
            var text = new List<CardTile>();
            if (!onObject)
                text.AddRange(new[]
                {
                    Click("link","\uE71B", "Str_Card_Link", "Ctrl+K", LinkMenu_Click),
                    Click("list", "\uE8FD", "Str_Card_List", "Ctrl+Shift+J", (s, e) => { SelectCaretLine(); ConvertToList_Click(s, e); }),
                });
            var markdown = !onObject && UsesMarkdownTools ? MarkdownTiles().ToList() : new List<CardTile>();
            var recording = new List<CardTile>();
            if (onRecording)
                recording.AddRange(new[]
                {
                    Click("play", "\uE768", "Str_Card_Play", "Alt+Shift+P", RecPlayPause_Click),
                    Click("louder", "\uE995", "Str_Card_Louder", "Alt+Shift+Up", RecVolumeUp_Click),
                    Click("quieter", "\uE993", "Str_Card_Quieter", "Alt+Shift+Down", RecVolumeDown_Click),
                    Click("editrec", "\uE70F", "Str_Card_EditRec", "Ctrl+Shift+F9", RecEdit_Click),
                    Click("saverec", "\uE792", "Str_Card_SaveAs", "Ctrl+Shift+F10", RecSaveAs_Click),
                    Click("copyrec", "\uE8C8", "Str_Card_CopyFile", "Ctrl+Shift+F11", RecCopyFile_Click),
                });
            var table = new List<CardTile>();
            if (_tblMenuCell != null)
                table.AddRange(new[]
                {
                    Click("rowabove", "\uE74A", "Str_Card_RowAbove", "Alt+Shift+A", TableRowAbove_Click),
                    Click("rowbelow", "\uE74B", "Str_Card_RowBelow", "Alt+Shift+B", TableRowBelow_Click),
                    Click("colleft", "\uE72B", "Str_Card_ColLeft", "Alt+Shift+L", TableColLeft_Click),
                    Click("colright", "\uE72A", "Str_Card_ColRight", "Alt+Shift+R", TableColRight_Click),
                    Click("tablestyle", "\uE790", "Str_Card_TableStyle", "Alt+Shift+S", TableStyle_Click),
                    Click("delrow", "\uE738", "Str_Ctx_TblDelRow", "Alt+Shift+D", TableDelRow_Click),
                    Click("delcol", "\uE738", "Str_Ctx_TblDelCol", "Alt+Shift+C", TableDelCol_Click),
                    Click("deltable", "\uE74D", "Str_Ctx_TblDelete", "Alt+Shift+X", TableDelete_Click),
                });
            // Each row of the table card acts on one thing: the whole table (two wide tiles), then rows, then columns.
            string[] tableOrder = ["tablestyle", "deltable", "rowabove", "rowbelow", "delrow", "colleft", "colright", "delcol"];
            table = [.. table.OrderBy(t => Array.IndexOf(tableOrder, t.Id))];
            var view = new List<CardTile>();
            if (!onObject)
            {
                view.AddRange(new[]
                {
                    Click("wrap", "\uE751", "Str_Card_Wrap", "Ctrl+Shift+W", WordWrap_Click) with { Checked = _wordWrap },
                    Click("syntax", "\uE943", "Str_Card_Syntax", "Ctrl+Shift+E", SyntaxHighlight_Click) with { Checked = _syntaxHighlight, Icon = "code" },
                    Click("spell", "\uF87B", "Str_Card_Spelling", "Ctrl+Shift+P", Spell_Click) with { Checked = Editor.SpellCheck.IsEnabled, Drawing = IconDrawing.Spelling },
                    NoteCards.Flyout("\uE9A6", Loc("Str_Card_Width"), null, PageWidthRows(), id: "width") with { Icon = "page-width" },
                });
                if (PreviewMenuItem.Visibility == Visibility.Visible)
                    view.Add(NoteCards.Flyout("\uF19D", Loc("Str_Card_Preview"), "F4", PreviewRows(), id: "preview"));
            }

            // Plain text keeps the one customizable grid. A right-click on a thing (an image, a recording, a table
            // cell) gets a card for that thing, the way KillerPDF's cards read (1.8.0): its name as the header and its
            // own tiles first, then a divider and a dim heading over each later section.
            var sections = new List<(string Title, List<CardTile> Tiles)>();
            if (recording.Count > 0) sections.Add((Loc("Str_Dict_Chip"), recording));
            if (table.Count > 0) sections.Add((Loc("Str_Ctx_Table"), table));
            if (sections.Count == 0 && !onObject && markdown.Count == 0)
            {
                groups.Add(text);
                groups.Add(view);
                EditorCard.Items.Add(NoteCards.Editable(EditorCard, "Editor", ["cut", "copy", "paste"], [], groups.ToArray()));
                return;
            }
            var clipboard = groups.SelectMany(g => g).ToList();
            if (onObject)
            {
                // An image has only the clipboard; a recording chip's clipboard joins its own tiles (nine, three rows).
                string title = sections.Count > 0 ? sections[0].Title : Loc("Str_SketchCard_Image");
                EditorCard.Items.Add(NoteCards.Header(EditorCard, title));
                EditorCard.Items.Add(NoteCards.Grid(EditorCard, sections.Count > 0 ? sections[0].Tiles : new(), clipboard));
                return;
            }
            if (sections.Count > 0)
            {
                EditorCard.Items.Add(NoteCards.Header(EditorCard, sections[0].Title));
                EditorCard.Items.Add(sections[0].Tiles == table && table.Count == 8
                    ? NoteCards.RowGrid(EditorCard, table, 2, 3, 3)
                    : NoteCards.EvenGrid(EditorCard, sections[0].Tiles));
                foreach (var (title, tiles) in sections.Skip(1)) NoteCards.Section(EditorCard, title, tiles, even: true);
            }
            if (markdown.Count > 0)
            {
                // A markdown note's card in sections (1.8.0): the clipboard, then Format, Insert and View, each row
                // full. Bulleted list stands in for List here, since on markdown both write the same dashes.
                if (sections.Count > 0) NoteCards.Section(EditorCard, Loc("Str_SketchCard_Text"), clipboard, even: true);
                else EditorCard.Items.Add(NoteCards.EvenGrid(EditorCard, clipboard));
                string[] format = ["bold", "italic", "strike", "mono", "heading"];
                string[] inserts = ["link", "table", "rule", "bullets", "numbered", "checkbox"];
                var insert = text.Concat(markdown).Where(t => Array.IndexOf(inserts, t.Id) >= 0)
                    .OrderBy(t => Array.IndexOf(inserts, t.Id)).ToList();
                NoteCards.Section(EditorCard, Loc("Str_Card_Format"), markdown.Where(t => Array.IndexOf(format, t.Id) >= 0), false, 3, 2);
                NoteCards.Section(EditorCard, Loc("Str_Btn_Insert"), insert, false, 3, insert.Count - 3);
                NoteCards.Section(EditorCard, Loc("Str_Sec_View"), view, false, 3, view.Count - 3);
                return;
            }
            // Text and view share one section, so its rows come out full: clipboard, then Link, List and Width,
            // then the view toggles.
            var width = view.Where(t => t.Id == "width").ToList();
            NoteCards.Section(EditorCard, Loc("Str_SketchCard_Text"),
                clipboard.Concat(text).Concat(width).Concat(view.Except(width)), even: true);
        }

        /// <summary>With nothing selected, List acts on the line the caret is on (1.8.0).</summary>
        private void SelectCaretLine()
        {
#if NET48
            if (!Editor.Selection.IsEmpty || Editor.CaretPosition.Paragraph is not Paragraph line) return;
            Editor.Selection.Select(line.ContentStart, line.ContentEnd);
#else
            if (Editor.Selection.IsEmpty && Editor.CaretLine is { } line) Editor.Engine.Select(new(line.Block, 0), new(line.Block, line.Text.Length));
#endif
        }

#if NET48
        /// <summary>The right-click was on an image, which Copy then copies as one.</summary>
        private bool PictureClicked => _ctxObject is Image;
#endif

        /// <summary>The markdown tools a markdown note's card carries, writable notes only.</summary>
        private CardTile[] MarkdownTiles()
        {
            bool writable = CanEditCurrentNote(explain: false);
            CardTile Md(string id, string glyph, string label, string keys, Action run) =>
                new(glyph, Loc(label), keys, run, false, writable) { Id = id };
            return
            [
                Md("bold", "\uE8DD", "Str_Kb_Bold", "Ctrl+B", () => EditingCommands.ToggleBold.Execute(null, Editor)),
                Md("italic", "\uE8DB", "Str_Kb_Italic", "Ctrl+I", () => EditingCommands.ToggleItalic.Execute(null, Editor)),
                Md("strike", "\uEDE0", "Str_KS_Strike", "Ctrl+Shift+S", () => Strike_Click(this, new RoutedEventArgs())) with { Drawing = IconDrawing.Strikethrough },
                Md("mono", "\uE943", "Str_KS_Mono", "Ctrl+Shift+M", () => Mono_Click(this, new RoutedEventArgs())) with { Shown = Loc("Str_Card_Code") },
                Md("heading", "\uE8D2", "Str_Kb_Heading", "Alt+1", () => Heading_Click(this, new RoutedEventArgs())) with { Icon = "heading" },
                Md("bullets", "\uE8FD", "Str_Kb_Bullets", "Ctrl+Shift+L", () => EditingCommands.ToggleBullets.Execute(null, Editor)),
                Md("numbered", "\uEA37", "Str_Kb_Numbered", "Ctrl+Shift+N", () => EditingCommands.ToggleNumbering.Execute(null, Editor)) with { Drawing = IconDrawing.NumberedLines },
                Md("checkbox", "\uE73A", "Str_Kb_Checkbox", "Alt+C", () => Checkbox_Click(this, new RoutedEventArgs())) with { Icon = "checklist" },
                Md("table", "\uE8A9", "Str_KS_Table", "Ctrl+Shift+T", () => TableBtn_Click(this, new RoutedEventArgs())),
                Md("rule", "\uE738", "Str_Kb_Rule", "Ctrl+Shift+R", () => InsertRule_Click(this, new RoutedEventArgs())) with { Icon = "rule" },
            ];
        }

        /// <summary>
        /// The Width tile's flyout (1.8.0): the four page widths as one row of four tiles with no header, the current
        /// one on, opening below the tile. A tile closes the editor card and the flyout with it, then sets the width.
        /// </summary>
        private List<object> PageWidthRows()
        {
            var tiles = new[]
            {
                (PageWidthMode.Full, "\uE740", "fit-width"), (PageWidthMode.Wide, "\uE9A6", "space-more-across"),
                (PageWidthMode.Medium, "\uE8E3", "page-width"), (PageWidthMode.Narrow, "\uE799", "space-less-across"),
            }.Select(w => new CardTile(w.Item2, Loc(PageWidthLabel(w.Item1)), PageWidthGesture(w.Item1), () => ApplyPageWidth(w.Item1))
            { Checked = w.Item1 == _pageWidth, Icon = w.Item3,Id = "width" + w.Item1.ToString().ToLowerInvariant() });
            var slot = CardBuilder.Slot(CardBuilder.TileStrip(EditorCard, Loc("Str_Card_Width"), 4, tiles), new Thickness(0));
            // The kit opens a flyout to the right of its tile; this one drops below it instead, and goes when the card
            // goes. The card's Closed hook lives only while the flyout is open, so rebuilt cards never pile them up.
            RoutedEventHandler? closeWithCard = null;
            slot.Loaded += (_, _) =>
            {
                if (slot.Parent is not ContextMenu flyout) return;
                flyout.Placement = PlacementMode.Bottom;
                if (closeWithCard != null) return;
                closeWithCard = (_, _) => flyout.IsOpen = false;
                EditorCard.Closed += closeWithCard;
                RoutedEventHandler? release = null;
                release = (_, _) => { EditorCard.Closed -= closeWithCard; closeWithCard = null; flyout.Closed -= release; };
                flyout.Closed += release;
            };
            return [slot];
        }

        /// <summary>Source, Rendered and Split as checkable rows, the current mode checked.</summary>
        private List<object> PreviewRows()
        {
            var rows = new List<object>();
            foreach (var (mode, label, keys) in new[]
            {
                (PreviewMode.Source, "Str_Preview_Source", "Ctrl+Shift+F6"),
                (PreviewMode.Rendered, "Str_Preview_Rendered", "Ctrl+Shift+F7"),
                (PreviewMode.Split, "Str_Preview_Split", "Ctrl+Shift+F8"),
            })
            {
                var row = new MenuItem { Header = Loc(label), InputGestureText = keys, IsCheckable = true, IsChecked = mode == _previewMode };
                var chosen = mode;
                row.Click += (_, _) => SetPreviewMode(chosen);
                rows.Add(row);
            }
            return rows;
        }
    }
}
