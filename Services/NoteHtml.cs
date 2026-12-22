using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using KillerNotes.Documents;

namespace KillerNotes.Services
{
    /// <summary>
    /// HTML as a note, for the preview and for a paste. It reads by the rules of HtmlConvert.cs, which makes a
    /// WPF document of it: the structure a note can have is kept and so is the text of everything else, nothing is
    /// run or fetched, and only links that may be opened are links.
    /// </summary>
    internal static class NoteHtml
    {
        private const string CodeFont = "Consolas", Line = "#60808080";
        private const int Deepest = 64;   // past this, what is nested further stays in the last one it fits in

        // Skipped together with everything inside them.
        private static readonly HashSet<string> SkipTags = new(StringComparer.OrdinalIgnoreCase)
        {
            "script", "style", "head", "title", "iframe", "frame", "frameset", "object", "embed",
            "applet", "noscript", "template", "svg", "math", "select", "textarea", "button",
        };

        // Tags that only separate paragraphs.
        private static readonly HashSet<string> BlockTags = new(StringComparer.OrdinalIgnoreCase)
        {
            "p", "div", "section", "article", "header", "footer", "main", "nav", "aside", "figure",
            "figcaption", "address", "dl", "dt", "dd", "form", "fieldset", "details", "summary",
            "center", "body", "html", "caption", "legend",
        };

        private static readonly Regex TagName = new("^[a-zA-Z][a-zA-Z0-9]*", RegexOptions.Compiled);
        private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);

        internal static NoteNode ToNote(string html)
        {
            var reader = new Reader();
            reader.Read(html ?? "");
            var note = reader.Root.Note();
            return note.Children.Count > 0 ? note : note.WithChildren([NoteNode.Paragraph()]);
        }

        private static string? Attr(string tag, string name)
        {
            // After whitespace, so "data-href" is not read as "href".
            var m = Regex.Match(tag, @"(?<=^|\s)" + name + @"\s*=\s*(""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            return WebUtility.HtmlDecode(m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Success ? m.Groups[3].Value : m.Groups[4].Value);
        }

        /// <summary>Takes off the line break at the very end, looking into the last part when that holds more (a link, bold).</summary>
        private static void DropLastBreak(List<Part> parts)
        {
            if (parts is not [.., var last]) return;
            if (last.Kind == NodeKind.LineBreak) parts.RemoveAt(parts.Count - 1);
            else DropLastBreak(last.Inside);
        }

        /// <summary>One part of the note while it is being read. A NoteNode cannot be added to.</summary>
        private sealed class Part(NodeKind kind, params (string Name, string Value)[] look)
        {
            internal readonly List<Part> Inside = [];
            internal NodeKind Kind => kind;
            internal string? Text { get; init; }
            internal int Across = 1, Down = 1;   // the columns and rows a table cell covers

            internal Part Add(Part part)
            {
                Inside.Add(part);
                return part;
            }

            internal NoteNode Note()
            {
                var node = kind == NodeKind.Run ? NoteNode.Run(Text ?? "") : NoteNode.Create(kind, [.. Inside.Where(p => !p.IsHollow).Select(p => p.Note())]);
                if (Across > 1) node = node.With("ColumnSpan", Across.ToString(CultureInfo.InvariantCulture));
                if (Down > 1) node = node.With("RowSpan", Down.ToString(CultureInfo.InvariantCulture));
                return look.Aggregate(node, (n, p) => n.With(p.Name, p.Value));
            }

            /// <summary>A list without items or a table without cells, which a note cannot have.</summary>
            private bool IsHollow => kind is NodeKind.List or NodeKind.Table or NodeKind.TableRowGroup or NodeKind.TableRow && Inside.All(p => p.IsHollow);
        }

        private sealed class TablePart(Part group)
        {
            internal readonly Part Group = group;
            internal readonly HtmlSpans<Part> Spans = new();
            internal Part? Row;

            internal void NextRow()
            {
                Row = Group.Add(new Part(NodeKind.TableRow));
                Spans.NextRow();
            }
        }

        private sealed class Reader
        {
            internal readonly Part Root = new(NodeKind.Section);

            // What is open below the note itself: quotes, list items and table cells. Depth says which list or
            // table an item or a cell belongs to.
            private readonly Stack<(Part Blocks, string Tag, int Depth)> _containers = new();
            private readonly Stack<Part> _lists = new();
            private readonly Stack<TablePart> _tables = new();
            private readonly List<TablePart> _read = [];   // every table, open or not

            private Part? _para, _link;
            private string? _href;
            private int _bold, _italic, _under, _strike, _code, _sub, _sup, _pre, _heading;

            private Part Container => _containers.Count > 0 ? _containers.Peek().Blocks : Root;

            // The size of the open paragraph's text against the body's.
            private double Scale => _pre > 0 ? 0.95 : _heading > 0 ? Headings.Scale[Math.Min(Headings.Scale.Length, _heading) - 1] : 1;

            private static string Size(double scale) => (NoteEditor.BodySize * scale).ToString(CultureInfo.InvariantCulture);

            internal void Read(string html)
            {
                for (int i = 0; i < html.Length;)
                {
                    int lt = html.IndexOf('<', i);
                    if (lt < 0) { Text(html[i..]); break; }
                    if (lt > i) Text(html[i..lt]);

                    if (string.CompareOrdinal(html, lt, "<!--", 0, 4) == 0)
                    {
                        int c = html.IndexOf("-->", lt + 4, StringComparison.Ordinal);
                        i = c < 0 ? html.Length : c + 3;
                        continue;
                    }
                    // A less-than sign followed by whitespace is text, not a tag ("if x < y").
                    if (lt + 1 < html.Length && char.IsWhiteSpace(html[lt + 1])) { Text("<"); i = lt + 1; continue; }
                    int gt = html.IndexOf('>', lt + 1);
                    if (gt < 0) { Text(html[lt..]); break; }
                    string tag = html.Substring(lt + 1, gt - lt - 1).Trim();
                    i = gt + 1;
                    if (tag.Length == 0 || tag[0] == '!' || tag[0] == '?') continue;

                    bool closing = tag[0] == '/';
                    string name = TagName.Match(closing ? tag[1..].TrimStart() : tag).Value.ToLowerInvariant();
                    if (name.Length == 0) { Text("<" + tag + ">"); continue; }

                    if (!closing && SkipTags.Contains(name))
                    {
                        // These two have no closing tag; hunting for one would eat the rest of the page.
                        if (tag.EndsWith("/", StringComparison.Ordinal) || name is "embed" or "frame") continue;
                        int end = html.IndexOf("</" + name, i, StringComparison.OrdinalIgnoreCase);
                        int after = end < 0 ? -1 : html.IndexOf('>', end);
                        i = after < 0 ? html.Length : after + 1;
                        continue;
                    }

                    if (closing) Close(name); else Open(name, tag);
                }
                while (_containers.Count > 0) FillEmpty(_containers.Pop().Blocks);
                foreach (var table in _read) table.Spans.Settle((cell, across, down) => (cell.Across, cell.Down) = (across, down));
            }

            private void Open(string name, string tag)
            {
                switch (name)
                {
                    case "b" or "strong": _bold++; break;
                    case "i" or "em" or "cite" or "var": _italic++; break;
                    case "u" or "ins": _under++; break;
                    case "s" or "strike" or "del": _strike++; break;
                    case "code" or "kbd" or "samp" or "tt": _code++; break;
                    case "sub": _sub++; break;
                    case "sup": _sup++; break;

                    case "a":
                        _href = LinkPolicy.AllowedHref(Uri.TryCreate(Attr(tag, "href")?.Trim(), UriKind.Absolute, out var uri) ? uri : null);
                        _link = null;
                        break;

                    case "br":
                        Target().Add(new Part(NodeKind.LineBreak));
                        break;

                    case "img":
                        string? alt = Attr(tag, "alt");
                        AddRun(string.IsNullOrWhiteSpace(alt) ? "[image]" : "[" + alt!.Trim() + "]");
                        break;

                    case "input":
                        if (string.Equals(Attr(tag, "type"), "checkbox", StringComparison.OrdinalIgnoreCase))
                            AddRun((Regex.IsMatch(tag, @"\bchecked\b", RegexOptions.IgnoreCase) ? NoteEditor.CheckedBox : NoteEditor.EmptyBox) + " ");
                        break;

                    case "hr":
                        ClosePara();
                        Container.Add(new Part(NodeKind.Paragraph, ("FontSize", "2"), ("Margin", "0,4,0,12"), ("BorderThickness", "0,0,0,1"), ("BorderBrush", Line)));
                        break;

                    case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                        ClosePara();
                        _heading = name[1] - '0';
                        break;

                    case "pre":
                        ClosePara();
                        _pre++;
                        break;

                    case "blockquote":
                        ClosePara();
                        if (_containers.Count >= Deepest) break;
                        _containers.Push((Container.Add(new Part(NodeKind.Section, ("Margin", "0,0,0,8"), ("Padding", "10,0,0,0"), ("BorderThickness", "3,0,0,0"), ("BorderBrush", Line))), "blockquote", 0));
                        break;

                    case "ul" or "ol":
                        ClosePara();
                        if (_containers.Count >= Deepest) break;
                        bool counts = name == "ol";
                        _lists.Push(Container.Add(counts && int.TryParse(Attr(tag, "start"), out int start) && start > 1
                            ? new Part(NodeKind.List, ("MarkerStyle", "Decimal"), ("Margin", "0,0,0,8"), ("Padding", "24,0,0,0"), ("StartIndex", start.ToString(CultureInfo.InvariantCulture)))
                            : new Part(NodeKind.List, ("MarkerStyle", counts ? "Decimal" : "Disc"), ("Margin", "0,0,0,8"), ("Padding", "24,0,0,0"))));
                        break;

                    case "li":
                        ClosePara();
                        if (_lists.Count == 0) break;   // a stray item reads as a paragraph
                        PopOpen("li", _lists.Count);
                        _containers.Push((_lists.Peek().Add(new Part(NodeKind.ListItem)), "li", _lists.Count));
                        break;

                    case "table":
                        ClosePara();
                        if (_containers.Count >= Deepest) break;
                        _tables.Push(new TablePart(Container.Add(new Part(NodeKind.Table, ("CellSpacing", "0"), ("Margin", "0,0,0,8"), ("BorderBrush", Line), ("BorderThickness", "1,1,0,0")))
                            .Add(new Part(NodeKind.TableRowGroup))));
                        _read.Add(_tables.Peek());
                        break;

                    case "thead" or "tbody" or "tfoot":
                        ClosePara();
                        if (_tables.Count == 0) break;
                        PopOpen("td", _tables.Count);
                        _tables.Peek().Row = null;
                        _tables.Peek().Spans.EndSection();
                        break;

                    case "tr":
                        ClosePara();
                        if (_tables.Count == 0) break;
                        PopOpen("td", _tables.Count);
                        _tables.Peek().NextRow();
                        break;

                    case "td" or "th":
                        ClosePara();
                        if (_tables.Count == 0) break;
                        var table = _tables.Peek();
                        PopOpen("td", _tables.Count);
                        if (table.Row == null) table.NextRow();
                        var cell = table.Row!.Add(name == "th"
                            ? new Part(NodeKind.TableCell, ("BorderBrush", Line), ("BorderThickness", "0,0,1,1"), ("Padding", "8,3,8,3"), ("FontWeight", "Bold"))
                            : new Part(NodeKind.TableCell, ("BorderBrush", Line), ("BorderThickness", "0,0,1,1"), ("Padding", "8,3,8,3")));
                        table.Spans.Add(cell, Attr(tag, "colspan"), Attr(tag, "rowspan"));
                        _containers.Push((cell, "td", _tables.Count));
                        break;

                    default:
                        if (BlockTags.Contains(name)) ClosePara();
                        break;
                }
            }

            private void Close(string name)
            {
                switch (name)
                {
                    case "b" or "strong": if (_bold > 0) _bold--; break;
                    case "i" or "em" or "cite" or "var": if (_italic > 0) _italic--; break;
                    case "u" or "ins": if (_under > 0) _under--; break;
                    case "s" or "strike" or "del": if (_strike > 0) _strike--; break;
                    case "code" or "kbd" or "samp" or "tt": if (_code > 0) _code--; break;
                    case "sub": if (_sub > 0) _sub--; break;
                    case "sup": if (_sup > 0) _sup--; break;
                    case "a": _href = null; _link = null; break;

                    case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                        ClosePara();
                        _heading = 0;
                        break;

                    case "pre":
                        // The newline that ends the last line of code is not another, empty line, even inside a link.
                        if (_para != null) DropLastBreak(_para.Inside);
                        ClosePara();
                        if (_pre > 0) _pre--;
                        break;

                    case "blockquote":
                        ClosePara();
                        if (_containers.All(c => c.Tag != "blockquote")) break;
                        string closed;
                        do
                        {
                            (var blocks, closed, _) = _containers.Pop();
                            FillEmpty(blocks);
                        } while (closed != "blockquote");
                        break;

                    case "li":
                        ClosePara();
                        PopOpen("li", _lists.Count);
                        break;

                    case "ul" or "ol":
                        ClosePara();
                        if (_lists.Count == 0) break;
                        PopOpen("li", _lists.Count);
                        _lists.Pop();
                        break;

                    case "td" or "th":
                        ClosePara();
                        PopOpen("td", _tables.Count);
                        break;

                    case "tr":
                        ClosePara();
                        PopOpen("td", _tables.Count);
                        if (_tables.Count > 0) _tables.Peek().Row = null;
                        break;

                    case "table":
                        ClosePara();
                        if (_tables.Count == 0) break;
                        PopOpen("td", _tables.Count);
                        _tables.Pop();
                        break;

                    default:
                        if (BlockTags.Contains(name)) ClosePara();
                        break;
                }
            }

            /// <summary>Closes an open list item or table cell that belongs to the list or table
            /// at this depth, the way a browser closes an unclosed li or td.</summary>
            private void PopOpen(string tag, int depth)
            {
                if (_containers.Count > 0 && _containers.Peek().Tag == tag && _containers.Peek().Depth == depth) FillEmpty(_containers.Pop().Blocks);
            }

            // The caret has to have somewhere to stand in every item, cell and quote.
            private static void FillEmpty(Part blocks)
            {
                if (blocks.Inside.Count == 0) blocks.Add(new Part(NodeKind.Paragraph));
            }

            private void ClosePara() => _para = _link = null;

            private Part Target()
            {
                if (_para == null)
                {
                    string margin = _containers.Count > 0 && _containers.Peek().Tag is "li" or "td" ? "0,0,0,2" : "0,0,0,8";
                    var look = new List<(string, string)>();
                    if (_heading > 0)
                    {
                        margin = _heading == 1 ? "0,2,0,4" : "0,8,0,4";
                        look.Add(("FontWeight", "Bold"));
                        if (_pre == 0) look.Add(("FontSize", Size(Scale)));
                    }
                    look.Add(("Margin", margin));
                    if (_pre > 0) look.AddRange([("FontFamily", CodeFont), ("FontSize", Size(Scale)), ("Padding", "8,6,8,6")]);
                    _para = Container.Add(new Part(NodeKind.Paragraph, [.. look]));
                }
                if (_href == null) return _para;
                return _link ??= _para.Add(new Part(NodeKind.Hyperlink, ("NavigateUri", _href)));
            }

            private void Text(string raw)
            {
                if (raw.Length == 0) return;
                string t = WebUtility.HtmlDecode(raw);
                if (_pre > 0)
                {
                    // Preformatted text keeps its spacing; the newline right after <pre> is not content.
                    t = t.Replace("\r\n", "\n").Replace('\r', '\n');
                    if (_para == null && t.StartsWith("\n", StringComparison.Ordinal)) t = t[1..];
                    if (t.Length == 0) return;
                    string[] lines = t.Split('\n');
                    for (int i = 0; i < lines.Length; i++)
                    {
                        if (i > 0) Target().Add(new Part(NodeKind.LineBreak));
                        if (lines[i].Length > 0) AddRun(lines[i]);
                    }
                    return;
                }

                t = Whitespace.Replace(t, " ");
                if (_para == null || _para.Inside.Count == 0 || _para.Inside[_para.Inside.Count - 1].Kind == NodeKind.LineBreak)
                {
                    t = t.TrimStart();
                    if (t.Length == 0) return;
                }
                AddRun(t);
            }

            private void AddRun(string text)
            {
                var look = new List<(string, string)>();
                if (_bold > 0) look.Add(("FontWeight", "Bold"));
                if (_italic > 0) look.Add(("FontStyle", "Italic"));
                if (_code > 0) look.Add(("FontFamily", CodeFont));
                if (_under > 0 || _strike > 0) look.Add(("TextDecorations", _strike == 0 ? "Underline" : _under == 0 ? "Strikethrough" : "Underline, Strikethrough"));
                // As the editor stores them (NoteEditor.ToggleSubscript): two thirds of the size of the text they are in.
                if (_sub > 0 || _sup > 0)
                    look.AddRange([("BaselineAlignment", _sup > 0 ? "Superscript" : "Subscript"),
                        ("FontSize", Math.Round(NoteEditor.BodySize * Scale * 2 / 3, 4).ToString(CultureInfo.InvariantCulture))]);
                Target().Add(new Part(NodeKind.Run, [.. look]) { Text = text });
            }
        }
    }
}
