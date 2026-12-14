using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using KillerNotes.Documents;
using KillerNotes.Services;
using NotePicture = KillerNotes.Documents.NotePicture;

namespace KillerNotes.Screens
{
    /// <summary>One row of tools right above the keyboard, in the Windows app's order. It scrolls sideways.</summary>
    internal sealed class FormatBar : Border
    {
        internal const double Tall = 48;
        internal static readonly string[] TextColors= ["#DD504B", "#E8962C", "#1EA54C", "#50AEE8", "#9A9A9A"];
        internal static readonly string[] Highlights = ["#7A6A00", "#0A5E2A", "#084D6E", "#6E1414"];
        private static readonly double[] Sizes = [9, 10, 11, 12, 13, 14, 16, 18, 20, 24, 28, 36, 48];

        private readonly AppView _app;
        private readonly NotePane _pane;
        private readonly Dictionary<string, Tap> _tools = [];
        private readonly Dictionary<string, Func<IBrush, Control>> _faces = [];
        private readonly TextBlock _size;
        private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, Margin = new(3, 0) };
        private bool _isMarkdown;

        internal FormatBar(AppView app, NotePane pane)
        {
            (_app, _pane) = (app, pane);
            Background = K.Ground("MenuBackgroundBrush");
            BorderBrush = K.P["MenuBorderBrush"];
            BorderThickness = new(0, 1, 0, 0);
            _size = K.Text("13", 16, "MenuTextBrush");
            Fill();
            Child = new ScrollViewer { Content = _row, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
        }

        private Kit K => _app.Kit;
        private Words W => _app.Kit.W;
        private NoteEditor? Editor => _pane.Editor;

        private void Fill()
        {
            _row.Children.Clear();
            _tools.Clear();
            _faces.Clear();
            Letter("bold", "B", "TT_Bold", () => Mark("**", e => e.ToggleBold()), t => t.FontWeight = FontWeight.Bold);
            Letter("italic", "I", "TT_Italic", () => Mark("*", e => e.ToggleItalic()), t => t.FontStyle = FontStyle.Italic);
            if (!_isMarkdown) Letter("underline", "U", "TT_Underline", () => Editor?.ToggleDecoration("Underline"), t => t.TextDecorations = TextDecorations.Underline);
            Letter("strike", "S", "TT_Strike", () => Mark("~~", e => e.ToggleDecoration("Strikethrough")), t => t.TextDecorations = TextDecorations.Strikethrough);
            Tool("mono", "braces", "TT_Mono", () => Mark("`", e => e.SetFormat("FontFamily", IsMono(e) ? null : "Consolas")));
            if (!_isMarkdown)
            {
                Line();
                _size.Foreground = K.P.Flat("MenuTextBrush");
                (_size.Parent as Panel)?.Children.Remove(_size);
                Add("size", "TT_FontSize", _ => new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Children = { _size, K.Icon("down", 9, "MenuTextBrush") } }, ChooseSize, fixedFace: true);
                Line();
                Add("color", "TT_TextColor", _ => new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Children = { new TextBlock { Text = "A", FontSize = 18, LineHeight = 20, Foreground = K.P.Flat("MenuTextBrush"), HorizontalAlignment = HorizontalAlignment.Center }, new Rectangle { Width = 16, Height = 3, Fill = K.P.Flat("PrimaryBrush") } },
                }, ChooseColor, fixedFace: true);
            }
            Line();
            Tool("bullets", "bullets", "TT_Bullets", () => Lines("- ", e => e.ToggleList("Disc")));
            Tool("numbers", "numbers", "TT_Numbering", () => Lines("1. ", e => e.ToggleList("Decimal")));
            Tool("check", "check", "TT_Checkbox", () => Lines("- [ ] ", e => e.ToggleChecklist()));
            Tool("heading", "heading", "TT_Heading", NextHeading);
            Line();
            Tool("rule", "rule", "TT_Rule", () => Insert("\n---\n", e => e.InsertRule()));
            if (!_isMarkdown) Tool("table", "table", "TT_Table", ChooseTable);
            Tool("link", "link", "Card_Link", () => _ = EditLink());
            if (!_isMarkdown) Tool("image", "image", "TT_InsertImage", () => _ = InsertPicture());
            Line();
            // A phone has no Ctrl+Z.
            Tool("undo", "undo", "Phone_Undo", () => Editor?.Undo());
            Tool("redo", "redo", "Phone_Redo", () => Editor?.Redo());
            Follow();
        }

        private void Letter(string id, string letter, string key, Action action, Action<TextBlock> style) =>
            Add(id, key, brush =>
            {
                var text = new TextBlock { Text = letter, FontSize = 18, Foreground = brush, VerticalAlignment = VerticalAlignment.Center, Padding = new(5, 0) };   // a slanted letter is wider than it says
                style(text);
                return text;
            }, action);

        private void Tool(string id, string icon, string key, Action action) => Add(id, key, brush => Kit.Icon(icon, 19, brush), action);

        private void Add(string id, string key, Func<IBrush, Control> face, Action action, bool fixedFace = false)
        {
            var tap = K.Button(face(K.P.Flat("MenuTextBrush")), W.Name(key), () => { action(); Follow(); }, 44);
            tap.Focusable = false;   // the note keeps the keyboard
            tap.MinHeight = 36;
            tap.Height = 38;
            tap.Margin = new(1, 0);
            tap.Padding = new(8, 0);
            _tools[id] = tap;
            if (!fixedFace) _faces[id] = face;
            _row.Children.Add(tap);
        }

        private void Line() => _row.Children.Add(new Rectangle { Width = 1, Height = 22, Margin = new(4, 0), Fill = K.P.Flat("CardBorderBrush"), VerticalAlignment = VerticalAlignment.Center });

        private readonly HashSet<string> _lit = [];

        /// <summary>Lights the tools whose formatting the caret stands in.</summary>
        internal void Follow()
        {
            if (Editor is not { } editor || _pane.Current is not { } note) return;
            if (note.IsMarkdown != _isMarkdown) { _isMarkdown = note.IsMarkdown; Fill(); return; }
            var on = new HashSet<string>();
            if (!_isMarkdown)
            {
                if (editor.FormatAtStart("FontWeight") == "Bold") on.Add("bold");
                if (editor.FormatAtStart("FontStyle") == "Italic") on.Add("italic");
                var lines = editor.DecorationsAtStart();
                if (lines.Contains("Underline")) on.Add("underline");
                if (lines.Contains("Strikethrough")) on.Add("strike");
                if (IsMono(editor)) on.Add("mono");
                var path = editor.Blocks[editor.Start.Block].Path;
                int list = NoteTree.DepthOf(editor.Note, path, NodeKind.List), cell = NoteTree.DepthOf(editor.Note, path, NodeKind.TableCell);
                if (list > 0 && list > cell) on.Add(NoteTree.At(editor.Note, path, list)["MarkerStyle"] is null or "Disc" or "Circle" or "Square" or "Box" ? "bullets" : "numbers");
                if (editor.Blocks[editor.Start.Block].IsParagraph && NoteInlines.Text(editor.Blocks[editor.Start.Block].Node) is [NoteEditor.EmptyBox or NoteEditor.CheckedBox, ..]) on.Add("check");
                if (editor.HeadingAt(editor.Start.Block) > 0) on.Add("heading");
                if (editor.LinkAtCaret() != null) on.Add("link");
                _size.Text = Math.Round(SizeNow(editor)).ToString(CultureInfo.InvariantCulture);
            }
            foreach (var (id, face) in _faces)
            {
                bool lit = on.Contains(id);
                if (lit == _lit.Contains(id)) continue;
                var tool = _tools[id];
                tool.Content = face(K.P.Flat(lit ? K.OnPrimary : "MenuTextBrush"));
                tool.BorderThickness = default;
                if (lit) K.MakePrimary(tool); else tool.Colors(null, K.P.Flat("RowHoverBrush"));
            }
            _lit.Clear();
            _lit.UnionWith(on);
            _tools["undo"].IsEnabled = editor.CanUndo;
            _tools["redo"].IsEnabled = editor.CanRedo;
        }

        internal bool IsLit(string id) => _lit.Contains(id);
        internal Tap this[string id] => _tools[id];

        private static bool IsMono(NoteEditor editor) => editor.FormatAtStart("FontFamily")?.Contains("Consolas", StringComparison.OrdinalIgnoreCase) == true;

        private static double SizeNow(NoteEditor editor) =>
            double.TryParse(editor.FormatAtStart("FontSize"), NumberStyles.Float, CultureInfo.InvariantCulture, out double size) ? size : NoteEditor.BodySize;

        // ---- What the tools do: formatting in a rich note, signs in a markdown one ----

        private void Mark(string sign, Func<NoteEditor, bool> rich)
        {
            if (Editor is not { } editor) return;
            if (!_isMarkdown) { rich(editor); return; }
            MarkdownTyping.Around(editor, sign);
        }

        private void Lines(string sign, Func<NoteEditor, bool> rich)
        {
            if (Editor is not { } editor) return;
            if (!_isMarkdown) { rich(editor); return; }
            MarkdownTyping.Before(editor, sign);
        }

        private void Insert(string text, Func<NoteEditor, bool> rich)
        {
            if (Editor is not { } editor) return;
            if (!_isMarkdown) { rich(editor); return; }
            editor.Insert(text);
        }

        private void NextHeading()
        {
            if (Editor is not { } editor) return;
            if (_isMarkdown) { MarkdownTyping.Heading(editor); return; }
            int next = (editor.HeadingAt(editor.Start.Block) + 1) % (NoteEditor.HeadingLevels + 1);
            editor.SetHeading(next);
            _app.Toast(next == 0 ? W["St_HeadingOff"] : W.Of("St_Heading", next));
        }

        private void ChooseSize()
        {
            if (Editor is not { } editor) return;
            double now = SizeNow(editor);
            Dialogs.List(_app, W.Name("TT_FontSize"), Sizes.Select(size => (size.ToString(CultureInfo.InvariantCulture), (string?)null, Math.Abs(size - now) < 0.5,
                (Action)(() => { editor.SetFormat("FontSize", size.ToString(CultureInfo.InvariantCulture)); BackToNote(); }))));
        }

        private void ChooseColor()
        {
            if (Editor is not { } editor) return;
            Dialog dialog = null!;
            Tap Swatch(string property, string? color, string name)
            {
                string? now = editor.FormatAtStart(property);
                bool chosen = color == null ? now == null : now != null && Color.TryParse(now, out var c) && Color.TryParse(color, out var d) && c == d;
                Control face = color == null
                    ? new Border { Width = 30, Height = 30, CornerRadius = new(15), BorderBrush = K.P.Flat("DimTextBrush"), BorderThickness = new(2), Child = K.Icon(property == "Background" ? "close" : "title", 14) }
                    : new Border { Width = 30, Height = 30, CornerRadius = new(15), Background = new SolidColorBrush(Color.Parse(color)), BorderThickness = new(chosen ? 3 : 0), BorderBrush = K.P.Flat("MenuTextBrush") };
                return K.Button(face, name, () => { editor.SetFormat(property, color == null ? null : Argb(color)); _app.Close(dialog); BackToNote(); }, 46);
            }
            var text = new WrapPanel { Children = { Swatch("Foreground", null, W["TT_Auto"]) } };
            foreach (string color in (string[])[Hex(K.P.Color("PrimaryBrush")), .. TextColors]) text.Children.Add(Swatch("Foreground", color, color));
            var ground = new WrapPanel { Children = { Swatch("Background", null, W["TT_None"]) } };
            foreach (string color in Highlights) ground.Children.Add(Swatch("Background", color, color));
            dialog = Dialogs.Custom(_app, W.Name("TT_TextColor"), new StackPanel { Children = { text, ground } });
        }

        private static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        private static string Argb(string color) => "#FF" + color[1..];   // how WPF writes a color

        private void ChooseTable()
        {
            if (Editor is not { } editor) return;
            if (NoteTree.DepthOf(editor.Note, editor.Blocks[editor.Caret.Block].Path, NodeKind.TableCell) > 0) { ChangeTable(editor); return; }
            int rows = 3, columns = 3;
            Control Stepper(string name, int start, int most, Action<int> set)
            {
                int value = start;
                var number = K.Text(value.ToString(CultureInfo.InvariantCulture), 18);
                number.Width = 34;
                number.TextAlignment = TextAlignment.Center;
                void Step(int by) { value = Math.Clamp(value + by, 1, most); number.Text = value.ToString(CultureInfo.InvariantCulture); set(value); }
                var label = K.Text(name);
                var less = K.Button(K.Text("−", 22), name + " −", () => Step(-1));
                var more = K.Button(K.Text("+", 22), name + " +", () => Step(1));
                foreach (var one in new Control[] { more, number, less }) DockPanel.SetDock(one, Dock.Right);
                return new DockPanel { Children = { more, number, less, label } };
            }
            Dialog dialog = null!;
            dialog = Dialogs.Custom(_app, W.Name("TT_Table"), new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    Stepper(W["TT_Rows"], rows, 50, v => rows = v), Stepper(W["TT_Columns"], columns, 12, v => columns = v),
                    K.Primary(W["Btn_Insert"], () => { editor.InsertTable(rows, columns); _app.Close(dialog); BackToNote(); }),
                },
            });
        }

        private void ChangeTable(NoteEditor editor) => Dialogs.List(_app, W["Ctx_Table"], new (string, string?, bool, Action)[]
        {
            (W["Ctx_TblRowAbove"], null, false, () => { editor.InsertRow(below: false); BackToNote(); }),
            (W["Ctx_TblRowBelow"], null, false, () => { editor.InsertRow(below: true); BackToNote(); }),
            (W["Ctx_TblColLeft"], null, false, () => { editor.InsertColumn(after: false); BackToNote(); }),
            (W["Ctx_TblColRight"], null, false, () => { editor.InsertColumn(after: true); BackToNote(); }),
            (W["Ctx_TblDelRow"], null, false, () => { editor.DeleteRow(); BackToNote(); }),
            (W["Ctx_TblDelCol"], null, false, () => { editor.DeleteColumn(); BackToNote(); }),
            (W["Ctx_TblDelete"], null, false, () => { editor.DeleteTable(); BackToNote(); }),
        });

        private void BackToNote()
        {
            if (_pane.Surface is { } surface) Kit.Focus(surface);
        }

        private async Task EditLink()
        {
            if (Editor is not { } editor) return;
            var link = editor.LinkAtCaret();
            string old = link?["NavigateUri"] ?? "";
            string? address = await Dialogs.Line(_app, W[link == null ? "Dlg_LinkAdd" : "Dlg_LinkEdit"], old, W["Btn_Link"],
                text => text.Length == 0 && link != null || Address(text) != null ? null : W["St_LinkBad"], placeholder: "https://");
            BackToNote();
            if (address == null) return;
            if (address.Length == 0) { editor.SetLink(null); return; }
            string href = Address(address)!;
            if (_isMarkdown) { MarkdownTyping.Link(editor, href); return; }
            editor.Group(() =>
            {
                if (link != null) SelectLink(editor, link);
                else if (!editor.HasSelection)
                {
                    // Nothing selected: the address itself becomes the text.
                    var start = editor.Caret;
                    editor.Insert(address);
                    editor.Select(start, editor.Caret);
                }
                editor.SetLink(href);
                editor.MoveTo(editor.End);
            });
        }

        // Changing a link's address sets it again over all of its text.
        private static void SelectLink(NoteEditor editor, NoteNode link)
        {
            int block = editor.Start.Block, at = 0;
            foreach (var node in editor.Blocks[block].Node.Children)
            {
                int length = NoteInlines.Length(node);
                if (ReferenceEquals(node, link)) { editor.Select(new(block, at), new(block, at + length)); return; }
                at += length;
            }
        }

        internal static string? Address(string text)
        {
            text = text.Trim();
            if (text.Length == 0 || text.Contains(' ')) return null;
            if (!text.Contains("://") && !text.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
                text = text.Contains('@') && !text.Contains('/') ? "mailto:" + text : "https://" + text;
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)) return null;
            if (uri.Scheme != Uri.UriSchemeMailto && !uri.Host.Contains('.') && uri.Host != "localhost") return null;
            return LinkPolicy.AllowedHref(uri);
        }

        private async Task InsertPicture()
        {
            if (Editor is not { } editor || TopLevel.GetTopLevel(this)?.StorageProvider is not { } files) return;
            var picked = await files.OpenFilePickerAsync(new FilePickerOpenOptions { Title = W.Name("TT_InsertImage"), FileTypeFilter = [FilePickerFileTypes.ImageAll] });
            if (picked.Count == 0 || !ReferenceEquals(editor, Editor)) return;
            try
            {
                byte[] bytes;
                await using (var from = await picked[0].OpenReadAsync())
                {
                    var all = new MemoryStream();
                    await from.CopyToAsync(all);
                    bytes = all.ToArray();
                }
                var (data, extension) = await Task.Run(() => _app.Host.PreparePicture(bytes));
                using var picture = new Avalonia.Media.Imaging.Bitmap(new MemoryStream(data));
                double width = Math.Min(picture.Size.Width, 560), height = picture.Size.Height * width / picture.Size.Width;
                string Number(double v) => Math.Round(v, 2).ToString(CultureInfo.InvariantCulture);
                editor.InsertInline(NoteNode.Image(new NotePicture(data, extension)).With("Width", Number(width)).With("Height", Number(height)).With("Stretch", "Uniform"));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _app.Host.Log(ex);
                _app.Toast(W["St_OnlyImages"]);
            }
            BackToNote();
        }
    }

    /// <summary>The format bar in a markdown note: it types the signs.</summary>
    internal static class MarkdownTyping
    {
        internal static void Around(NoteEditor editor, string sign)
        {
            if (!editor.HasSelection)
            {
                editor.Insert(sign + sign);
                editor.MoveTo(new(editor.Caret.Block, editor.Caret.Offset - sign.Length));
                return;
            }
            if (editor.Start.Block != editor.End.Block) return;
            var (start, end) = (editor.Start, editor.End);
            string line = NoteInlines.Text(editor.Blocks[start.Block].Node), text = line[start.Offset..end.Offset];
            bool isMarked = text.Length > 2 * sign.Length && text.StartsWith(sign, StringComparison.Ordinal) && text.EndsWith(sign, StringComparison.Ordinal);
            string now = isMarked ? text[sign.Length..^sign.Length] : sign + text + sign;
            editor.Insert(now);
            editor.Select(start, new(start.Block, start.Offset + now.Length));
        }

        internal static void Link(NoteEditor editor, string address)
        {
            string text = editor.HasSelection && editor.Start.Block == editor.End.Block
                ? NoteInlines.Text(editor.Blocks[editor.Start.Block].Node)[editor.Start.Offset..editor.End.Offset] : address;
            if (editor.Start.Block == editor.End.Block) editor.Insert($"[{text}]({address})");
        }

        internal static void Before(NoteEditor editor, string sign) => EachLine(editor, line => line.StartsWith(sign, StringComparison.Ordinal) ? line[sign.Length..] : sign + line);

        internal static void Heading(NoteEditor editor) => EachLine(editor, line =>
        {
            int level = line.TakeWhile(c => c == '#').Count();
            string text = line[level..].TrimStart();
            return level >= 3 ? text : new string('#', level + 1) + " " + text;
        });

        private static void EachLine(NoteEditor editor, Func<string, string> change)
        {
            int first = editor.Start.Block, last = editor.LastSelected;
            int fromEnd = editor.Blocks[editor.Caret.Block].Length - editor.Caret.Offset, caret = editor.Caret.Block;
            editor.Group(() =>
            {
                for (int i = first; i <= last; i++)
                {
                    if (!editor.Blocks[i].IsParagraph) continue;
                    string line = NoteInlines.Text(editor.Blocks[i].Node), now = change(line);
                    editor.Select(new(i, 0), new(i, line.Length));
                    if (now.Length == 0) editor.DeleteSelection(); else editor.Insert(now);
                }
                editor.MoveTo(new(caret, Math.Max(0, editor.Blocks[caret].Length - fromEnd)));
            });
        }
    }
}
