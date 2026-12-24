using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using KillerNotes.Documents;

namespace KillerNotes.Services
{
    internal static partial class NoteRtf
    {
        private const int LongestSpan = 1000;

        /// <summary>A Rich Text file as a note: the text with its formatting, lists, tables, links and pictures. What
        /// a note cannot have is left out, and a damaged file gives what could be read of it.</summary>
        internal static NoteNode Read(byte[] file)
        {
            if (file.Length < 5 || file[0] != '{' || file[1] != '\\' || file[2] != 'r' || file[3] != 't' || file[4] != 'f')
                throw new System.IO.InvalidDataException("The file is not Rich Text.");
            return new Reader(file).Read();
        }

        /// <summary>What a group is for. Nothing in a Skip group is shown.</summary>
        private enum Part { Text, Skip, Fonts, Colors, Marker, Field, Picture }

        /// <summary>What a group sets and the end of it takes back.</summary>
        private struct State
        {
            internal Part Part;
            internal bool Bold, Italic, Under, Strike, Hidden;
            internal int Size, Font, Ink, Behind, Raised, Skip;   // Size in half points, 0 until the file sets one
            internal string? Link;
            internal Field? Field;
            internal Line Line;
        }

        private sealed class Field { internal readonly StringBuilder Code = new(); }

        private struct Line
        {
            internal bool InTable, RightToLeft, Edge, OtherEdge, Rule, Boxed;
            internal string? Align;
            internal int Left, First, List, Level, RuleWidth, RuleInk, Shade;
            internal RulePattern Pattern;
        }

        /// <summary>A list that is being read, with one for each level inside it.</summary>
        private sealed class Items(string style, int start, int level, int id)
        {
            internal readonly List<List<NoteNode>> Each = [];
            internal string Style => style;
            internal int Level => level;
            internal int Id => id;

            internal NoteNode Node()
            {
                var list = NoteNode.Create(NodeKind.List, [.. Each.Select(item => NoteNode.Create(NodeKind.ListItem, [.. item]))]).With("MarkerStyle", style);
                return start > 1 ? list.With("StartIndex", start.ToString(CultureInfo.InvariantCulture)) : list;
            }
        }

        private struct CellShape { internal int Right, Shade; internal bool Starts, Continues, Joined; }

        private sealed class Reader
        {
            private readonly byte[] _file;
            private int _at;
            private readonly Stack<State> _outer = new();
            private State _now = new() { Skip = 1 };
            private ref Line _line => ref _now.Line;
            private int _page = 1252, _ignore;

            private readonly Dictionary<int, (string Name, int Page)> _fonts = [];
            private readonly StringBuilder _fontName = new();
            private int _fontRead, _fontPage;
            private readonly List<string?> _colors = [];
            private int _red = -1, _green = -1, _blue = -1;

            private readonly List<byte> _bytes = [];        // letters in the font's code page, not decoded yet
            private readonly StringBuilder _words = new();
            private readonly List<NoteNode> _inlines = [];
            private readonly StringBuilder _marker = new();
            private bool _listed;                           // the line has a marker, even if an empty one
            private int? _numbered;                         // the kind of number that the line itself names

            private readonly List<NoteNode> _blocks = [];
            private readonly Stack<Items> _lists = new();
            private List<NoteNode>? _listHome;              // the page or the cell that the open list goes into

            // The lists at the top of the file, by id, with the kind of number at each level
            private readonly Dictionary<int, List<int>> _kinds = [];
            private readonly Dictionary<int, int> _kindsOf = [];
            private List<int> _levels = [];
            private int _override = -1;

            private List<NoteNode> _cell = [];
            private readonly List<List<NoteNode>> _cells = [];
            private List<CellShape> _shape = [];
            private CellShape _next;
            private bool _rowsRightToLeft;
            private readonly List<(List<List<NoteNode>> Cells, List<CellShape> Shape)> _rows = [];

            private readonly List<byte> _picture = [];
            private int _half = -1, _wide, _high, _scaleX = 100, _scaleY = 100;
            private bool _drawable;
            private string _pictureKind = "";

            internal Reader(byte[] file)
            {
                _file = file;
#if !NET48
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif
            }

            internal NoteNode Read()
            {
                while (_at < _file.Length)
                {
                    byte c = _file[_at++];
                    if (c == '{') { Flush(); _outer.Push(_now); _ignore = 0; }
                    else if (c == '}')
                    {
                        Flush();
                        CloseGroup();
                        if (_outer.Count == 1) LastLine();
                        if (_outer.Count == 0) break;
                        _now = _outer.Pop();
                        _ignore = 0;
                        if (_outer.Count == 0) break;   // what follows the document is not part of it
                    }
                    else if (c == '\\') Control();
                    else if (c is (byte)'\r' or (byte)'\n' or 0) { }
                    else Letter(c);
                }
                Flush();
                LastLine();
                EndLists();
                if (_cell.Count > 0) _cells.Add(_cell);
                if (_cells.Count > 0) _rows.Add(([.. _cells], _shape));
                EndTable();
                return NoteNode.Create(NodeKind.Section, _blocks.Count > 0 ? [.. _blocks] : [NoteNode.Paragraph()]);
            }

            /// <summary>Ends a line that the file did not, also where it was cut off in the middle of something.</summary>
            private void LastLine()
            {
                while (_now.Part != Part.Text && _outer.Count > 0) _now = _outer.Pop();
                if (_inlines.Count > 0) EndLine();
            }

            // ---- Control words ----

            private void Control()
            {
                if (_at >= _file.Length) return;
                char c = (char)_file[_at++];
                if (c is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z'))
                {
                    switch (c)
                    {
                        case '\'':
                            if (_at + 1 < _file.Length && Digit(_file[_at]) is >= 0 and var high && Digit(_file[_at + 1]) is >= 0 and var low) { _at += 2; Letter((byte)(high << 4 | low)); }
                            break;
                        case '\\' or '{' or '}': Letter((byte)c); break;
                        case '~': Say("\u00A0"); break;
                        case '_': Say("\u2011"); break;
                        case '\r' or '\n': EndLine(); break;
                        case '*':   // the rest of the group is for a program that knows it
                            int from = _at;
                            while (from < _file.Length && _file[from] is (byte)' ' or (byte)'\r' or (byte)'\n') from++;
                            if (!(Follows(from, "\\fldinst") || Follows(from, "\\shppict") || Follows(from, "\\pntext") || Follows(from, "\\pn\\"))) { Flush(); _now.Part = Part.Skip; }
                            break;
                    }
                    return;
                }
                int start = _at - 1;
                while (_at < _file.Length && (char)_file[_at] is >= 'a' and <= 'z' or >= 'A' and <= 'Z') _at++;
                string word = Encoding.ASCII.GetString(_file, start, _at - start);
                bool minus = _at + 1 < _file.Length && _file[_at] == '-' && _file[_at + 1] is >= (byte)'0' and <= (byte)'9';
                if (minus) _at++;
                long number = 0;
                int digits = _at;
                for (; _at < _file.Length && _file[_at] is >= (byte)'0' and <= (byte)'9'; _at++) number = Math.Min(number * 10 + _file[_at] - '0', int.MaxValue);
                int? value = _at > digits ? (int)(minus ? -number : number) : null;
                if (_at < _file.Length && _file[_at] == ' ') _at++;
                if (word == "bin") { Raw(Math.Max(0, value ?? 0)); return; }
                if (word == "u") { Unicode(value ?? 0); return; }
                _ignore = 0;
                if (Sign(word) is { } sign) { Say(sign); return; }   // text like any other, so it stays in its run
                Flush();
                Word(word, value);
            }

            private static string? Sign(string word) => word switch
            {
                "tab" => "\t", "emdash" => "\u2014", "endash" => "\u2013", "bullet" => "\u2022", "lquote" => "\u2018", "rquote" => "\u2019",
                "ldblquote" => "\u201C", "rdblquote" => "\u201D", "emspace" => "\u2003", "enspace" => "\u2002",
                "zwj" => "\u200D", "zwnj" => "\u200C", "ltrmark" => "\u200E", "rtlmark" => "\u200F", _ => null,
            };

            private bool Follows(int at, string word) => at + word.Length <= _file.Length && Encoding.ASCII.GetString(_file, at, word.Length) == word;

            private static int Digit(byte c) => c is >= (byte)'0' and <= (byte)'9' ? c - '0' : (c | 32) is >= 'a' and <= 'f' ? (c | 32) - 'a' + 10 : -1;

            private void Word(string word, int? value)
            {
                bool on = value != 0;
                if (_now.Part == Part.Skip && !(word is "result" or "list" or "listoverride" or "listid" or "ls" || word.StartsWith("levelnfc", StringComparison.Ordinal) || word.StartsWith("pn", StringComparison.Ordinal))) return;
                switch (word)
                {
                    // What a group is for
                    case "fonttbl": _now.Part = Part.Fonts; return;
                    case "colortbl": _now.Part = Part.Colors; return;
                    case "stylesheet" or "info" or "header" or "headerl" or "headerr" or "headerf" or "footer" or "footerl" or "footerr" or "footerf"
                        or "footnote" or "nonshppict" or "nonesttables" or "listtable" or "listoverridetable" or "revtbl" or "themedata" or "colorschememapping" or "xe" or "tc" or "object" or "filetbl":
                        _now.Part = Part.Skip; return;
                    case "result": if (_outer.Count > 0 && _now.Part == Part.Skip) _now.Part = Part.Text; return;
                    case "listtext" or "pntext": if (_now.Part != Part.Skip) { _now.Part = Part.Marker; _marker.Clear(); _listed = true; } return;

                    // Lists. The numbers are the file format's own for the kinds.
                    case "list": (_levels, _override) = ([], -1); return;
                    case "listoverride": _override = 0; return;
                    case "levelnfc": if (_levels.Count < 9) _levels.Add(value ?? 0); return;
                    case "listid": if (_override >= 0) _override = value ?? 0; else _kinds[value ?? 0] = _levels; return;
                    case "ls" when _now.Part == Part.Skip: _kindsOf[value ?? 0] = _override; return;
                    case "pn": _now.Part = Part.Skip; _numbered = 0; return;
                    case "pnucrm": _numbered = 1; return;
                    case "pnlcrm": _numbered = 2; return;
                    case "pnucltr": _numbered = 3; return;
                    case "pnlcltr": _numbered = 4; return;
                    case "pnlvlblt": _numbered = 23; return;
                    case "field": _now.Field = new Field(); return;
                    case "fldinst": if (_now.Part != Part.Skip) _now.Part = Part.Field; return;
                    case "fldrslt": _now.Link = _now.Field == null ? _now.Link : Address(_now.Field.Code.ToString()); return;
                    case "pict" when _now.Part != Part.Skip:
                        _now.Part = Part.Picture;
                        _picture.Clear();
                        (_half, _wide, _high, _scaleX, _scaleY, _drawable, _pictureKind) = (-1, 0, 0, 100, 100, false, "");
                        return;
                    case "pngblip" or "jpegblip": (_drawable, _pictureKind) = (true, word == "pngblip" ? "PNG" : "JPEG"); return;
                    case "wmetafile": _pictureKind = "WMF"; return;
                    case "emfblip": _pictureKind = "EMF"; return;
                    case "dibitmap" or "wbitmap": _pictureKind = "BMP"; return;
                    case "macpict" or "pmmetafile": _pictureKind = "PICT"; return;
                    case "picwgoal": _wide = value ?? 0; return;
                    case "pichgoal": _high = value ?? 0; return;
                    case "picscalex": _scaleX = value ?? 100; return;
                    case "picscaley": _scaleY = value ?? 100; return;

                    // The tables at the top
                    case "ansicpg": _page = value ?? 1252; return;
                    case "mac": _page = 10000; return;
                    case "f" when _now.Part == Part.Fonts: (_fontRead, _fontPage) = (value ?? 0, 0); _fontName.Clear(); return;
                    case "fcharset": _fontPage = PageOf(value ?? 0); return;
                    case "red": _red = value ?? 0; return;
                    case "green": _green = value ?? 0; return;
                    case "blue": _blue = value ?? 0; return;

                    // Letters
                    case "plain": (_now.Bold, _now.Italic, _now.Under, _now.Strike, _now.Hidden, _now.Size, _now.Ink, _now.Behind, _now.Raised, _now.Font) = (false, false, false, false, false, 0, 0, 0, 0, -1); return;
                    case "b": _now.Bold = on; return;
                    case "i": _now.Italic = on; return;
                    case "ul" or "uld" or "uldash" or "uldashd" or "uldb" or "ulth" or "ulw" or "ulwave": _now.Under = on; return;
                    case "ulnone": _now.Under = false; return;
                    case "strike" or "striked": _now.Strike = on; return;
                    case "v": _now.Hidden = on; return;
                    case "fs": _now.Size = Math.Max(0, Math.Min(value ?? 24, 800)); return;
                    case "f": _now.Font = value ?? 0; return;
                    case "cf": _now.Ink = value ?? 0; return;
                    case "cb" or "highlight" or "chcbpat": _now.Behind = value ?? 0; return;
                    case "super": _now.Raised = on ? 1 : 0; return;
                    case "sub": _now.Raised = on ? -1 : 0; return;
                    case "nosupersub": _now.Raised = 0; return;
                    case "uc": _now.Skip = Math.Max(0, Math.Min(value ?? 1, 16)); return;

                    // Lines
                    case "line": if (_now.Part == Part.Text && !_now.Hidden) _inlines.Add(NoteNode.Create(NodeKind.LineBreak)); return;
                    case "par" or "sect" or "page": EndLine(); return;
                    case "pard": _line = default; return;
                    case "ql": _line.Align = "Left"; return;
                    case "qc": _line.Align = "Center"; return;
                    case "qr": _line.Align = "Right"; return;
                    case "qj": _line.Align = "Justify"; return;
                    case "li" or "lin": _line.Left = value ?? 0; return;
                    case "fi": _line.First = value ?? 0; return;
                    case "rtlpar": _line.RightToLeft = true; return;
                    case "ltrpar": _line.RightToLeft = false; return;
                    case "cbpat": _line.Shade = value ?? 0; return;
                    case "ls": _line.List = value ?? 0; return;
                    case "ilvl": _line.Level = Math.Max(0, Math.Min(value ?? 0, 8)); return;
                    // A line under nothing is a rule. With one on another side it is a box.
                    case "brdrb": (_line.Edge, _line.Rule, _line.OtherEdge) = (true, true, false); return;
                    case "brdrt" or "brdrl" or "brdrr" or "box": (_line.Edge, _line.OtherEdge) = (false, true); return;
                    case "clbrdrt" or "clbrdrl" or "clbrdrb" or "clbrdrr" or "trbrdrt" or "trbrdrl" or "trbrdrb" or "trbrdrr" or "trbrdrh" or "trbrdrv": _line.Edge = _line.OtherEdge = false; return;
                    case "brdrnone" or "brdrnil": if (_line.Edge) _line.Rule = false; return;
                    case "brdrs" or "brdrdot" or "brdrdash" or "brdrdashsm" or "brdrdashd":
                        _line.Boxed |= _line.OtherEdge;
                        if (_line.Edge) _line.Pattern = word switch { "brdrs" => RulePattern.Solid, "brdrdot" => RulePattern.Dotted, _ => RulePattern.Dashed };
                        return;
                    case "brdrw": if (_line.Edge) _line.RuleWidth = value ?? 0; return;
                    case "brdrcf": if (_line.Edge) _line.RuleInk = value ?? 0; return;

                    // Tables
                    case "intbl": _line.InTable = true; return;
                    case "trowd": (_shape, _next) = ([], default); return;
                    case "rtlrow": _rowsRightToLeft = true; return;
                    case "clvmgf": _next.Starts = true; return;
                    case "clvmrg": _next.Continues = true; return;
                    case "clmrg": _next.Joined = true; return;
                    case "clcbpat": _next.Shade = value ?? 0; return;
                    case "cellx": _next.Right = value ?? 0; if (_shape.Count < LongestSpan) _shape.Add(_next); _next = default; return;
                    case "nestcell": EndLine(); return;
                    case "cell" when _now.Part == Part.Text:
                        _line.InTable = true;
                        if (_inlines.Count > 0 || _listed || _cell.Count == 0 && !(_lists.Count > 0 && _listHome == _cell)) EndLine();
                        EndLists();
                        _cells.Add(_cell);
                        _cell = [];
                        return;
                    case "row" when _now.Part == Part.Text:
                        if (_cells.Count > 0) _rows.Add(([.. _cells], _shape));
                        _cells.Clear();
                        return;
                }
            }

            // ---- Letters ----

            private void Letter(byte c)
            {
                if (_now.Part == Part.Picture) { if (Digit(c) is >= 0 and var digit) { if (_half < 0) _half = digit; else { _picture.Add((byte)(_half << 4 | digit)); _half = -1; } } return; }
                if (_ignore > 0) { _ignore--; return; }
                _bytes.Add(c);
            }

            private void Raw(int count)
            {
                count = Math.Min(count, _file.Length - _at);
                if (_now.Part == Part.Picture) for (int i = 0; i < count; i++) _picture.Add(_file[_at + i]);
                _at += count;
            }

            private void Unicode(int code)
            {
                Decode();
                Say(((char)(ushort)code).ToString());
                _ignore = _now.Skip;   // the letters for readers without Unicode
            }

            /// <summary>Takes in the letters read since the last change of anything.</summary>
            private void Flush()
            {
                Decode();
                if (_now.Part == Part.Text) EndRun();
            }

            private void Decode()
            {
                if (_bytes.Count == 0) return;
                int page = _fonts.TryGetValue(_now.Font, out var font) && font.Page > 0 ? font.Page : _page;
                Encoding letters;
                try { letters = Encoding.GetEncoding(page); }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException) { letters = Encoding.GetEncoding(1252); }
                string text = letters.GetString([.. _bytes]);
                _bytes.Clear();
                Say(text);
            }

            private void Say(string text)
            {
                if (_bytes.Count > 0) Decode();
                switch (_now.Part)
                {
                    case Part.Text: if (!_now.Hidden) _words.Append(text); break;
                    case Part.Marker: _marker.Append(text); break;
                    case Part.Field: _now.Field?.Code.Append(text); break;
                    case Part.Fonts:
                        _fontName.Append(text);
                        if (text.IndexOf(';') < 0) break;
                        _fonts[_fontRead] = (_fontName.ToString().Split(';')[0].Trim(), _fontPage);
                        _fontName.Clear();
                        break;
                    case Part.Colors:
                        foreach (char c in text)
                            if (c == ';') { _colors.Add(_red < 0 && _green < 0 && _blue < 0 ? null : $"#FF{Byte(_red):X2}{Byte(_green):X2}{Byte(_blue):X2}"); _red = _green = _blue = -1; }
                        break;
                }
                static int Byte(int v) => Math.Max(0, Math.Min(255, v));
            }

            private static int PageOf(int charset) => charset switch
            {
                77 => 10000, 128 => 932, 129 => 949, 130 => 1361, 134 => 936, 136 => 950, 161 => 1253, 162 => 1254, 163 => 1258,
                177 => 1255, 178 => 1256, 186 => 1257, 204 => 1251, 222 => 874, 238 => 1250, _ => 0,
            };

            private void EndRun()
            {
                if (_words.Length == 0) return;
                var run = NoteNode.Run(_words.ToString());
                _words.Clear();
                if (_now.Bold) run = run.With("FontWeight", "Bold");
                if (_now.Italic) run = run.With("FontStyle", "Italic");
                if (_now.Under && _now.Link == null || _now.Strike)
                    run = run.With("TextDecorations", _now.Under && _now.Link == null ? _now.Strike ? "Underline, Strikethrough" : "Underline" : "Strikethrough");
                bool sized = _now.Size > 0 && Math.Abs(_now.Size / 1.5 - Headings.DefaultBase) > 0.4;
                double size = sized ? _now.Size / 1.5 : Headings.DefaultBase;
                // Raised and lowered letters keep the text's size in the file, and are two thirds of it in a note.
                if (_now.Raised != 0)
                    run = run.With("BaselineAlignment", _now.Raised > 0 ? "Superscript" : "Subscript").With("FontSize", Math.Round(size * 2 / 3, 4).ToString(CultureInfo.InvariantCulture));
                else if (sized) run = run.With("FontSize", Math.Round(size, 2).ToString(CultureInfo.InvariantCulture));
                if (_fonts.TryGetValue(_now.Font, out var font) && font.Name.Length > 0 && font.Name != "Segoe UI") run = run.With("FontFamily", font.Name);
                // The blue that programs give every link, WPF's two and Word's, is not a color somebody chose.
                if (ColorAt(_now.Ink) is { } ink && (_now.Link == null || ink is not (LinkInk or "#FF0000FF" or "#FF0563C1"))) run = run.With("Foreground", ink);
                if (ColorAt(_now.Behind) is { } behind) run = run.With("Background", behind);
                Add(run);
            }

            private string? ColorAt(int index) => index > 0 && index < _colors.Count ? _colors[index] : null;

            private void Add(NoteNode inline)
            {
                if (_now.Link == null) { _inlines.Add(inline); return; }
                // One link in pieces of different looks is still one link.
                if (_inlines.Count > 0 && _inlines[_inlines.Count - 1] is { Kind: NodeKind.Hyperlink } last && last["NavigateUri"] == _now.Link)
                    _inlines[_inlines.Count - 1] = last.WithChildren([.. last.Children, inline]);
                else _inlines.Add(NoteNode.Create(NodeKind.Hyperlink, inline).With("NavigateUri", _now.Link));
            }

            private static string? Address(string code)
            {
                code = code.Trim();
                if (!code.StartsWith("HYPERLINK", StringComparison.OrdinalIgnoreCase)) return null;
                code = code.Substring(9).Trim();
                var address = new StringBuilder();
                if (code.StartsWith("\"", StringComparison.Ordinal))
                    for (int i = 1; i < code.Length && code[i] != '"'; i++) address.Append(code[i] == '\\' && i + 1 < code.Length ? code[++i] : code[i]);
                else address.Append(code.Split(' ')[0]);
                return LinkPolicy.AllowedHref(Uri.TryCreate(address.ToString(), UriKind.Absolute, out var uri) ? uri : null);
            }

            private void CloseGroup()
            {
                // The group around the picture's may be the picture's too, when a property had one of its own.
                if (_now.Part != Part.Picture || _outer.Count == 0 || _outer.Peek().Part == Part.Picture || _now.Hidden) return;
                byte[] file = [.. _picture];
                _picture.Clear();
                string type = TypeOf(file);
                if (!_drawable || type.Length == 0)
                {
                    // Nothing here can draw it, so a mark says that the file had a picture in this place.
                    if (file.Length > 0 && _pictureKind.Length > 0) Place(NoteNode.Run("[" + _pictureKind + "]"));
                    return;
                }
                var picture = NoteNode.Image(new NotePicture(file, type == "pngblip" ? "png" : "jpg")).With("MaxWidth", "640").With("Stretch", "Uniform");
                double width = _wide * (double)_scaleX / 100 / TwipsPerPixel, height = _high * (double)_scaleY / 100 / TwipsPerPixel;
                if (width is >= 1 and < 20000 && height is >= 1 and < 20000)
                {
                    double fit = Math.Min(1, 640 / width);
                    picture = picture.With("Width", Math.Round(width * fit, 2).ToString(CultureInfo.InvariantCulture)).With("Height", Math.Round(height * fit, 2).ToString(CultureInfo.InvariantCulture));
                }
                Place(NoteNode.Create(NodeKind.InlineUIContainer, picture));
            }

            // Where the picture's group stands, with the link around it.
            private void Place(NoteNode inline)
            {
                var link = _now.Link;
                _now.Link = _outer.Peek().Link;
                Add(inline);
                _now.Link = link;
            }

            // ---- Lines, lists and tables ----

            private void EndLine()
            {
                if (_now.Part != Part.Text) return;
                Flush();
                EndRun();
                var line = NoteNode.Paragraph([.. _inlines]);
                bool empty = _inlines.Count == 0;
                _inlines.Clear();
                string marker = _marker.ToString().Trim();
                _marker.Clear();
                // The file names a side of the page. In a note, Left is where the line starts and Right is where it ends.
                string? align = _line.RightToLeft ? _line.Align switch { "Left" => "Right", "Right" => null, var other => other } : _line.Align == "Left" ? null : _line.Align;
                line = line.With("TextAlignment", align).With("FlowDirection", _line.RightToLeft ? "RightToLeft" : null);
                if (ColorAt(_line.Shade) is { } shade) line = line.With("Background", shade);
                bool listed = _listed || _line.List > 0 && !empty;
                int? kind = _numbered;
                (_listed, _numbered) = (false, null);

                if (empty && _line.Rule && !_line.Boxed && !listed)
                    line = new NoteRule(_line.Pattern, _line.RuleWidth >= 45 ? 4 : _line.RuleWidth >= 25 ? 2 : 1, NoteHtmlFile.Chosen(ColorAt(_line.RuleInk)) ?? NoteRule.Default.Color).Create();
                else if (!listed)
                {
                    if (_line.Left is >= 30 and < 14400) line = line.With("Margin", FormattableString.Invariant($"{Math.Round(_line.Left / TwipsPerPixel)},0,0,0"));
                    if (_line.First is >= 30 and < 14400) line = line.With("TextIndent", FormattableString.Invariant($"{Math.Round(_line.First / TwipsPerPixel)}"));
                }

                if (!listed || _listHome != Target) EndLists();
                if (!_line.InTable && _rows.Count + _cells.Count + _cell.Count > 0)
                {
                    // A line out of the table ends it, also when its last row was never closed.
                    if (_cell.Count > 0) { _cells.Add(_cell); _cell = []; }
                    if (_cells.Count > 0) { _rows.Add(([.. _cells], _shape)); _cells.Clear(); }
                    EndTable();
                }
                if (listed) Listed(line, marker, kind); else Target.Add(line);
            }

            private List<NoteNode> Target => _line.InTable ? _cell : _blocks;

            private void Listed(NoteNode line, string marker, int? kind)
            {
                if (kind == null && _kindsOf.TryGetValue(_line.List, out int id) && _kinds.TryGetValue(id, out var kinds) && _line.Level < kinds.Count) kind = kinds[_line.Level];
                while (_lists.Count > 0 && _lists.Peek().Level > _line.Level) EndList();
                string style = StyleOf(marker, kind, _lists.Count > 0 && _lists.Peek().Level == _line.Level ? _lists.Peek().Style : null, out int number);
                if (_lists.Count > 0 && _lists.Peek().Level == _line.Level && (_lists.Peek().Style != style || _lists.Peek().Id != _line.List)) EndList();
                if (_lists.Count == 0) _listHome = Target;
                if (_lists.Count == 0 || _lists.Peek().Level < _line.Level) _lists.Push(new Items(style, number, _line.Level, _line.List));
                _lists.Peek().Each.Add([line]);
            }

            private void EndLists()
            {
                while (_lists.Count > 0) EndList();
            }

            private void EndList()
            {
                var node = _lists.Pop().Node();
                if (_lists.Count > 0) _lists.Peek().Each[_lists.Peek().Each.Count - 1].Add(node);
                else _listHome!.Add(node);
            }

            /// <summary>The kind of list a marker comes from. One letter can be a number in two of them, and then what
            /// the file calls it decides, or else the list that is open.</summary>
            private static string StyleOf(string marker, int? kind, string? open, out int number)
            {
                number = 1;
                string bare = marker.Trim('.', ')', '(', ' ', '\t');
                string? named = kind switch { 0 => "Decimal", 1 => "UpperRoman", 2 => "LowerRoman", 3 => "UpperLatin", 4 => "LowerLatin", -1 or 255 => "None", _ => null };
                if (bare.Length == 0) return named ?? "None";
                if (named == "None") return named;
                open = named ?? open;
                if (bare.Length > 15) return named ?? "Disc";
                if (int.TryParse(bare, NumberStyles.None, CultureInfo.InvariantCulture, out int digits)) { number = Math.Max(1, digits); return named ?? "Decimal"; }
                // "1.2" is the second of its own level.
                if (bare.Split('.') is { Length: > 1 } parts && parts.All(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out _))) { number = Math.Max(1, int.Parse(parts[parts.Length - 1], CultureInfo.InvariantCulture)); return "Decimal"; }
                bool upper = bare.All(c => c is >= 'A' and <= 'Z'), lower = bare.All(c => c is >= 'a' and <= 'z');
                if (bare == marker || !upper && !lower) return marker switch { "\u25CB" or "o" => "Circle", "\u25A1" or "\u25AA" or "\u00A7" => "Square", "\u25A0" => "Box", _ => "Disc" };
                string latin = upper ? "UpperLatin" : "LowerLatin", roman = upper ? "UpperRoman" : "LowerRoman";
                int asRoman = Roman(bare.ToLowerInvariant());
                if (asRoman > 0 && open != latin && (open == roman || bare.Length > 1 || asRoman == 1)) { number = asRoman; return roman; }
                number = bare.Length > 3 ? 1 : bare.ToLowerInvariant().Aggregate(0, (n, c) => n * 26 + c - 'a' + 1);
                return latin;
            }

            private static int Roman(string letters)
            {
                static int One(char c) => c switch { 'i' => 1, 'v' => 5, 'x' => 10, 'l' => 50, 'c' => 100, 'd' => 500, 'm' => 1000, _ => 0 };
                int total = 0;
                for (int i = 0; i < letters.Length; i++)
                {
                    int one = One(letters[i]);
                    if (one == 0) return 0;
                    total += i + 1 < letters.Length && One(letters[i + 1]) > one ? -one : one;
                }
                return total;
            }

            private void EndTable()
            {
                if (_rows.Count == 0) return;
                // Cells end at distances from the margin, and the places of all the rows together are the columns.
                var edges = new List<int>();
                foreach (int right in _rows.SelectMany(r => r.Shape).Select(c => c.Right).OrderBy(r => r))
                    if (edges.Count == 0 || right - edges[edges.Count - 1] > 30) edges.Add(right);
                int ColumnsTo(int right) => edges.Count(e => e <= right + 30);

                var rows = new List<List<NoteNode>>();
                var tall = new Dictionary<int, (int Row, int Cell)>();   // by column, the cell that reaches down
                foreach (var (cells, shape) in _rows)
                {
                    var row = new List<NoteNode>();
                    bool shaped = shape.Count >= cells.Count;
                    int from = 0;
                    for (int i = 0; i < cells.Count; i++)
                    {
                        int to = shaped ? ColumnsTo(shape[i].Right) : from + 1, wide = Math.Max(1, Math.Min(to - from, LongestSpan));
                        if (shaped && shape[i].Continues && tall.TryGetValue(from, out var above))
                        {
                            var held = rows[above.Row][above.Cell];
                            rows[above.Row][above.Cell] = held.With("RowSpan", ((int)(TextLook.Number(held["RowSpan"]) ?? 1) + 1).ToString(CultureInfo.InvariantCulture));
                        }
                        else if (shaped && shape[i].Joined && row.Count > 0)
                        {
                            var held = row[row.Count - 1];
                            row[row.Count - 1] = held.With("ColumnSpan", ((int)(TextLook.Number(held["ColumnSpan"]) ?? 1) + wide).ToString(CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            tall.Remove(from);
                            if (shaped && shape[i].Starts) tall[from] = (rows.Count, row.Count);
                            var cell = NoteNode.Create(NodeKind.TableCell, cells[i].Count > 0 ? [.. cells[i]] : [NoteNode.Paragraph()])
                                .With("BorderThickness", "0,0,1,1").With("BorderBrush", "#FF808080").With("Padding", "6,3,6,3");
                            if (wide > 1) cell = cell.With("ColumnSpan", wide.ToString(CultureInfo.InvariantCulture));
                            if (shaped && ColorAt(shape[i].Shade) is { } shade) cell = cell.With("Background", shade);
                            row.Add(cell);
                        }
                        from = Math.Max(to, from + 1);
                    }
                    rows.Add(row);
                }
                _rows.Clear();
                // A row whose every cell belongs to the one above is not a row of its own in a note.
                var group = NoteNode.Create(NodeKind.TableRowGroup, [.. rows.Where(r => r.Count > 0).Select(r => NoteNode.Create(NodeKind.TableRow, [.. r]))]);
                if (group.Children.Count > 0)
                    _blocks.Add(NoteNode.Create(NodeKind.Table, group).With("CellSpacing", "0").With("Margin", "0,6,0,6").With("BorderThickness", "1,1,0,0").With("BorderBrush", "#FF808080")
                        .With("FlowDirection", _rowsRightToLeft ? "RightToLeft" : null));
                _rowsRightToLeft = false;
            }
        }
    }
}
