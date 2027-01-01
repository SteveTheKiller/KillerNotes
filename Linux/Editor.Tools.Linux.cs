// The format bar, links, checklists, rules and tables over Surface. The Windows app's are in Shell/Editor.Format.cs,
// FormatBarState.cs, Checklist.cs, Links.cs, LineNumbers.cs and Editor.TableEdit.cs.
using System.Globalization;
using System.Text.RegularExpressions;
using KillerNotes.Controls;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Shell;

public partial class MainWindow
{
    // In the order of InitEditor on Windows: the docked title reads the padding that the page width sets.
    private void InitEditorTools()
    {
        Editor.PreviewKeyDown += Editor_ToolKeys;
        // Save works wherever the keyboard is, as the command binding in Shell\Editor.cs does.
        KeyDown += (_, e) =>
        {
            if (e.Handled || e.Key != Key.S || e.KeyModifiers != KeyModifiers.Control) return;
            e.Handled = true;
            if (SaveCurrentNote()) StatusText.Text = Loc("Str_St_Saved");
        };
        InitLinks();   // a tilted wheel, and Shift with a plain one, already scroll sideways in Avalonia
        InitEditorFade();
        InitTableSizePicker();
        InitRuleFlyout();
        InitTableEditing();
        InitFormatBar();
        FmtBoldBtn.Click += (_, _) => ToggleBold();
        FmtItalicBtn.Click += (_, _) => ToggleItalic();
        FmtUnderlineBtn.Click += (_, _) => ToggleUnderline();
        FmtBulletsBtn.Click += (_, _) => ToggleList(numbered: false);
        FmtNumberingBtn.Click += (_, _) => ToggleList(numbered: true);
        InitEditorView();
        InitWordWrap();
        InitPageWidth();
        InitDockedTitle();
        InitWikiLinks();
        InitWikiLinkComplete();
        InitChecklist();
        InitObjects();   // Editor.Objects.Linux.cs
    }

    // The surface has these keys for a rich note. In one that keeps markdown they type the signs, and the list keys
    // are the RichTextBox's own on Windows.
    private void Editor_ToolKeys(object? sender, KeyEventArgs e)
    {
        Action? run = (e.KeyModifiers, e.Key) switch
        {
            (KeyModifiers.Control, Key.B) => ToggleBold,
            (KeyModifiers.Control, Key.I) => ToggleItalic,
            (KeyModifiers.Control, Key.U) => ToggleUnderline,
            (KeyModifiers.Control | KeyModifiers.Shift, Key.L) => () => ToggleList(numbered: false),
            (KeyModifiers.Control | KeyModifiers.Shift, Key.N) => () => ToggleList(numbered: true),
            (KeyModifiers.Control, Key.L) => () => Align("Left"),
            (KeyModifiers.Control, Key.E) => () => Align("Center"),
            (KeyModifiers.Control, Key.R) => () => Align("Right"),
            (KeyModifiers.Control, Key.J) => () => Align("Justify"),
            (KeyModifiers.Control, Key.OemCloseBrackets) => () => EditingCommands.IncreaseFontSize.Execute(null, Editor),
            (KeyModifiers.Control, Key.OemOpenBrackets) => () => EditingCommands.DecreaseFontSize.Execute(null, Editor),
            _ => null,
        };
        if (run == null) return;
        e.Handled = true;
        run();
    }

    // ---- Formats ----

    /// <summary>Runs one of the tools on a note that can be edited.</summary>
    private void Edit(Action<NoteEditor> edit, bool focusEditor = true)
    {
        if (!CanEditCurrentNote()) return;
        edit(Editor.Engine);
        if (focusEditor) Editor.Focus();
    }

    private void ToggleBold() => Edit(editor => { if (UsesMarkdownTools) MarkdownSource.ToggleInline(editor, "**"); else editor.ToggleBold(); });
    private void ToggleItalic() => Edit(editor => { if (UsesMarkdownTools) MarkdownSource.ToggleInline(editor, "*"); else editor.ToggleItalic(); });

    /// <summary>Markdown has no underline, so there it does nothing, as on Windows.</summary>
    private void ToggleUnderline() => Edit(editor => { if (!UsesMarkdownTools) editor.ToggleDecoration("Underline"); });

    /// <summary>Markdown has no alignment either.</summary>
    private void Align(string side) => Edit(editor => { if (!UsesMarkdownTools) editor.SetParagraphFormat("TextAlignment", side); });

    private void ToggleList(bool numbered) => Edit(editor =>
    {
        if (UsesMarkdownTools) MarkdownSource.ToggleList(editor, numbered); else editor.ToggleList(numbered ? "Decimal" : "Disc");
    });

    private void Strike_Click(object? sender, RoutedEventArgs e) => Edit(editor =>
    {
        if (UsesMarkdownTools) MarkdownSource.ToggleInline(editor, "~~"); else editor.ToggleDecoration("Strikethrough");
    });

    private void Mono_Click(object? sender, RoutedEventArgs e) => Edit(editor =>
    {
        if (UsesMarkdownTools) MarkdownSource.ToggleInline(editor, "`");
        else editor.SetFormat("FontFamily", IsMono(editor.FormatAtStart("FontFamily")) ? null : "Consolas");
    });

    private static bool IsMono(string? family) => family?.Contains("Consolas", StringComparison.OrdinalIgnoreCase) == true;

    private void TextColorBtn_Click(object? sender, RoutedEventArgs e)
    {
        if (ColorPopup.IsOpen) { ColorPopup.IsOpen = false; return; }
        FillColorCard();   // FormatBarCards.cs
        ColorPopup.PlacementTarget = TextColorBtn;
        ColorPopup.IsOpen = true;
        Anim.FadeIn(ColorPopup);
    }

    /// <summary>Sets a character format the shared cards name by its WPF property. The theme's own text color takes
    /// the color off, so the text follows the theme.</summary>
    private void ApplyToSelection(AvaloniaProperty property, object? value, bool focusEditor = true)
    {
        string? stored = value switch
        {
            null => null,
            double size => size.ToString(CultureInfo.InvariantCulture),
            ISolidColorBrush brush when property == TextElement.ForegroundProperty && KillerFamily.Theming.PaneColors.Find("TextBrush") is ISolidColorBrush text && text.Color == brush.Color => null,
            ISolidColorBrush brush => Hex(brush.Color),
            _ => throw new NotSupportedException(property.Name),
        };
        Edit(editor => editor.SetFormat(property.Name, stored), focusEditor);
    }

    private static string Hex(Color color) => $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";

    // ---- Which formats are on (FormatBarState.cs) ----

    private bool _formatStateQueued;

    // A bold with nothing selected raises SelectionChanged too, so this needs no hook of its own.
    private void InitFormatBarState() => Editor.SelectionChanged += (_, _) => QueueFormatBarState();

    private void QueueFormatBarState()
    {
        if (_formatStateQueued) return;
        _formatStateQueued = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            _formatStateQueued = false;
            UpdateFormatBarState();
        }, Avalonia.Threading.DispatcherPriority.Input);
    }

    /// <summary>Puts the on face on each format bar button whose format all of the selected text has.</summary>
    internal void UpdateFormatBarState()
    {
        bool markdown = UsesMarkdownTools, rich = !markdown && _currentId >= 0;
        var editor = Editor.Engine;
        string? Shown(string property) => rich && editor.FormatAcross(property, out string? value) ? value : null;
        var decorations = rich ? editor.DecorationsAcross() : [];

        Set(FmtBoldBtn, Shown("FontWeight") is "Bold" or "ExtraBold" or "Black" or "ExtraBlack" or "UltraBold" or "Heavy" or "UltraBlack");
        Set(FmtItalicBtn, Shown("FontStyle") is "Italic" or "Oblique");
        Set(FmtUnderlineBtn, decorations.Contains("Underline"));
        Set(FmtStrikeBtn, decorations.Contains("Strikethrough"));
        Set(FmtMonoBtn, IsMono(Shown("FontFamily")));

        string? marker = rich ? ListMarkerAt(editor.Start) : null;
        bool numbered = marker is "Decimal" or "LowerLatin" or "UpperLatin" or "LowerRoman" or "UpperRoman";
        Set(FmtBulletsBtn, marker is not (null or "None") && !numbered);
        Set(FmtNumberingBtn, numbered);

        var lines = _currentId >= 0 ? ParagraphsInSelection() : [];
        Set(FmtCheckBtn, lines.Count > 0 && lines.All(l => Checklist.Of(l.Text, markdown) != Checklist.State.None));
        Set(FmtHeadingBtn, lines.Count > 0 && lines.All(l => HeadingLevelOf(l) > 0));

        static void Set(Button button, bool on) => button.Tag = on ? "on" : null;
    }

    // The marker of the list a line is in, not counting one around the table it is in.
    private string? ListMarkerAt(NotePosition at)
    {
        var note = Editor.Engine.Note;
        var path = Editor.Engine.Blocks[at.Block].Path;
        int list = NoteTree.DepthOf(note, path, NodeKind.List);
        return list < 1 || list < NoteTree.DepthOf(note, path, NodeKind.TableCell) ? null : NoteTree.At(note, path, list)["MarkerStyle"] ?? "Disc";
    }

    // ---- Lines, for Headings.cs and the outline ----

    private NoteLine? CaretLine => Editor.CaretLine;
    private IEnumerable<NoteLine> NoteLines => Editor.Lines;
    private List<NoteLine> ParagraphsInSelection() => [.. Editor.SelectedLines];
    private int RichHeadingLevel(NoteLine line) => Editor.Engine.HeadingAt(line.Block);
    private static string TextOf(NoteLine line) => line.Text;

    // ---- Checklists (Checklist.cs) ----

    private bool _hand;

    /// <summary>The hand over a box, and with Ctrl over a link (WikiLinkNav.cs). Taking it off leaves every other pointer,
    /// such as the one over a recording, as it is.</summary>
    private void ShowHand(bool on)
    {
        if (on) Editor.Cursor = Cursors.Hand;
        else if (_hand) Editor.Cursor = null;
        _hand = on;
    }

    private bool CanTick => _currentId >= 0 && !_currentInTrash && !NoteStore.IsReadOnly && !Editor.IsReadOnly;

    private void InitChecklist()
    {
        Editor.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.None || e.ClickCount != 1 || !CanTick) return;
            if (Editor.BoxAt(e.GetPosition(Editor), UsesMarkdownTools) is not { } line) return;
            e.Handled = true;   // the caret stays where it was
            FlipBox(line);
        };
        Editor.PreviewMouseMove += (_, e) =>
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) return;   // the hand over a link
            ShowHand(Keyboard.Modifiers == ModifierKeys.None && CanTick && Editor.BoxAt(e.GetPosition(Editor), UsesMarkdownTools) != null);
        };
        Editor.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && CanTick && !WikiPopupOpen)
                e.Handled = MarkdownSource.ContinueChecklist(Editor.Engine, UsesMarkdownTools);
        };
    }

    private void FlipBox(NoteLine line)
    {
        var editor = Editor.Engine;
        if (!UsesMarkdownTools) { editor.FlipBox(line.Block); return; }
        var (anchor, caret) = (editor.Anchor, editor.Caret);
        var (from, to) = Checklist.BoxSpan(markdown: true);
        bool ticked = Checklist.Of(line.Text, true) == Checklist.State.Checked;
        editor.Select(new(line.Block, from), new(line.Block, to));
        editor.Insert(ticked ? "[ ]" : "[x]");
        editor.Select(anchor, caret);
    }

    private void Checkbox_Click(object? sender, RoutedEventArgs e) => ToggleChecklist();

    /// <summary>Adds a box to every selected line without one, or takes them off when all of them have one.</summary>
    private void ToggleChecklist() => Edit(editor =>
    {
        if (!UsesMarkdownTools) { editor.ToggleChecklist(); return; }
        bool add = Editor.SelectedLines.Any(l => Checklist.Of(l.Text, true) == Checklist.State.None);
        MarkdownSource.EachLine(editor, line => !add ? line[Checklist.PrefixLength(line, true)..]
            : Checklist.Of(line, true) == Checklist.State.None ? Checklist.MdEmpty + line : line);
    });

    // ---- Links (Links.cs) ----

    private void LinkShortcut()
    {
        if (!CanEditCurrentNote()) return;
        var editor = Editor.Engine;
        bool markdown = UsesMarkdownTools;
        var typed = markdown ? MarkdownSource.LinkAt(editor) : null;
        var existing = markdown ? null : editor.LinkAtCaret();
        bool edits = typed != null || existing != null;
        var (note, before) = (_currentId, editor.Note);

        var dialog = new InputDialog(Loc(edits ? "Str_Dlg_LinkEdit" : "Str_Dlg_LinkAdd"),
            typed?.Address ?? existing?["NavigateUri"] ?? GuessClipboardUrl(), Loc("Str_Btn_Link")) { Owner = this };
        dialog.ShowDialog();
        if (!dialog.Confirmed) return;
        if (!IsStillOpen(note, editor, before)) { FlashStatus(Loc("Str_St_LinkNoteChanged")); return; }

        string raw = dialog.Value.Trim();
        if (raw.Length == 0 && !edits) return;
        Uri? address = ParseUrl(raw);
        if (raw.Length > 0 && address == null) { FlashStatus(Loc("Str_St_LinkBad")); return; }
        if (!markdown && existing != null)
        {
            editor.Group(() =>
            {
                var (anchor, caret) = (editor.Anchor, editor.Caret);
                editor.SelectLinkAtCaret();
                editor.SetLink(address?.AbsoluteUri);
                editor.Select(anchor, caret);
            });
        }
        else if (editor.HasSelection && (editor.Start.Block != editor.End.Block || !editor.Blocks[editor.Start.Block].IsParagraph))
        {
            FlashStatus(Loc("Str_St_LinkNotText"));
            return;
        }
        else if (markdown)
        {
            string label = typed?.Label ?? Regex.Replace(editor.HasSelection ? editor.SelectedText : raw, @"[\\\[\]]", @"\$0");
            if (typed != null) editor.Select(new(typed.Block, typed.Start), new(typed.Block, typed.Start + typed.Length));
            editor.Insert(address == null ? label : $"[{label}]({address.AbsoluteUri.Replace("(", "%28").Replace(")", "%29")})");
        }
        else
        {
            editor.Group(() =>
            {
                if (!editor.HasSelection)
                {
                    var from = editor.Caret;
                    editor.Insert(raw);
                    editor.Select(from, editor.Caret);
                }
                var end = editor.End;
                editor.SetLink(address!.AbsoluteUri);
                editor.MoveTo(end);
            });
        }
        Editor.Focus();
    }

    /// <summary>Makes the address just typed a link, before the space or the Enter that ends it goes in.</summary>
    private void AutoLinkWordBeforeCaret()
    {
        var editor = Editor.Engine;
        if (UsesMarkdownTools || _currentId < 0 || editor.HasSelection || !CanEditCurrentNote(explain: false)) return;
        if (Editor.CaretLine is not { } line || editor.LinkAtCaret() != null) return;
        var caret = editor.Caret;
        var word = Regex.Match(line.Text[..caret.Offset], @"(https?://\S+|www\.\S+)$", RegexOptions.IgnoreCase);
        // The punctuation that ends a sentence is not part of the address in it.
        string url = word.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')');
        if (url.Length < 5 || ParseUrl(url) is not { } address) return;
        editor.Group(() =>
        {
            editor.Select(new(caret.Block, word.Index), new(caret.Block, word.Index + url.Length));
            editor.SetLink(address.AbsoluteUri);
            editor.MoveTo(caret);
        });
    }

    // ---- Rules (Editor.Format.cs, Editor.RuleFlyout.cs) ----

    private void InsertRule_Click(object? sender, RoutedEventArgs e)
    {
        RulePopup.IsOpen = false;
        Edit(editor =>
        {
            if (UsesMarkdownTools) MarkdownSource.InsertBlock(editor, "---"); else editor.InsertRule(Stored(CurrentRuleStyle()));
        });
    }

    // Both enums list solid, dotted and dashed in that order.
    private static NoteRule Stored(RuleAppearance style) => new((RulePattern)style.Pattern, style.Thickness, Hex(style.Color));

    private RuleAppearance? SelectedRuleStyle() => Editor.Engine.SelectedRules is [var rule, ..] && Color.TryParse(rule.Color, out var color)
        ? new((TableLinePattern)rule.Pattern, rule.Thickness, color) : null;

    private int RestyleSelectedRules(RuleAppearance style) => Editor.Engine.StyleRules(Stored(style));

    // ---- Tables (Editor.TableEdit.cs) ----

    private NotePosition? _tblPressCell;   // the line in a cell that was right-clicked last
    private NotePosition? _tblMenuCell;    // the one the open card's table tiles act on

    private void InitTableEditing() =>
        Editor.PreviewMouseRightButtonDown += (_, e) => _tblPressCell = CellAt(Editor.PositionAt(e.GetPosition(Editor)));

    private NotePosition? CellAt(NotePosition at) =>
        NoteTree.DepthOf(Editor.Engine.Note, Editor.Engine.Blocks[at.Block].Path, NodeKind.TableCell) > 0 ? at : null;

    private void UpdateTableMenu(bool onObject)
    {
        _tblMenuCell = onObject || CurrentIsMarkdown ? null : _tblPressCell ?? CellAt(Editor.Selection.Start);
        _tblPressCell = null;
    }

    private void RunTableAction(RoutedEventHandler action)
    {
        if (Keyboard.FocusedElement is not MenuItem || _tblMenuCell == null) _tblMenuCell = CurrentIsMarkdown ? null : CellAt(Editor.Selection.Start);
        if (_tblMenuCell != null) action(this, new RoutedEventArgs());
    }

    private void TableEdit(Func<NoteEditor, bool> edit)
    {
        var cell = _tblMenuCell;
        _tblMenuCell = null;
        if (cell is not { } at) return;
        Edit(editor =>
        {
            if (!editor.HasSelection || editor.Caret.Block != at.Block) editor.MoveTo(at);
            edit(editor);
        });
    }

    private void TableRowAbove_Click(object? sender, RoutedEventArgs e) => TableEdit(editor => editor.InsertRow(below: false));
    private void TableRowBelow_Click(object? sender, RoutedEventArgs e) => TableEdit(editor => editor.InsertRow(below: true));
    private void TableColLeft_Click(object? sender, RoutedEventArgs e) => TableEdit(editor => editor.InsertColumn(after: false));
    private void TableColRight_Click(object? sender, RoutedEventArgs e) => TableEdit(editor => editor.InsertColumn(after: true));
    private void TableDelRow_Click(object? sender, RoutedEventArgs e) => TableEdit(editor => editor.DeleteRow());
    private void TableDelCol_Click(object? sender, RoutedEventArgs e) => TableEdit(editor => editor.DeleteColumn());
    private void TableDelete_Click(object? sender, RoutedEventArgs e) => TableEdit(editor => editor.DeleteTable());

    // ---- Line numbers: the surface draws them (LineNumbers.cs) ----

    private bool _lineNumbers;

    private void InitLineNumbers() => ApplyLineNumbers(App.GetSetting("LineNumbers") == "1");

    private void LineNumbers_Click(object? sender, RoutedEventArgs e)
    {
        ApplyLineNumbers(!_lineNumbers);
        App.SetSetting("LineNumbers", _lineNumbers ? "1" : "0");
        FlashStatus(Loc(_lineNumbers ? "Str_St_LineNumOn" : "Str_St_LineNumOff"));
    }

    private void ApplyLineNumbers(bool on)
    {
        _lineNumbers = on;
        LineNumBtn.Tag = on ? "on" : null;
        RebuildLineNumbers();
    }

    /// <summary>They follow edits and scrolling by themselves; only their color has to be looked up again.</summary>
    internal void RebuildLineNumbers() => Editor.Surface.LineNumbers = _lineNumbers ? KillerFamily.Theming.PaneColors.Find("DimTextBrush") as IBrush : null;
}
