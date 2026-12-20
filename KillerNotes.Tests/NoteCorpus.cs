using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerNotes.Services;

namespace KillerNotes.Tests
{
    /// <summary>
    /// Rich notes as WPF saves them: the app's demo notes, converted Markdown and HTML, and notes
    /// built to use every feature a note can hold. The engine's document code is checked against
    /// what WPF makes of these. Everything here needs an STA thread (Sta.Run).
    /// </summary>
    internal static class NoteCorpus
    {
        internal static byte[] Save(FlowDocument d)
        {
            using var ms = new MemoryStream();
            new TextRange(d.ContentStart, d.ContentEnd).Save(ms, DataFormats.XamlPackage);
            return ms.ToArray();
        }

        internal static FlowDocument Load(byte[] blob)
        {
            var d = new FlowDocument();
            using var ms = new MemoryStream(blob);
            new TextRange(d.ContentStart, d.ContentEnd).Load(ms, DataFormats.XamlPackage);
            return d;
        }

        internal static string Text(FlowDocument d) => new TextRange(d.ContentStart, d.ContentEnd).Text;

        /// <summary>The document XAML inside a stored note.</summary>
        internal static string Xaml(byte[] blob)
        {
            using var p = Package.Open(new MemoryStream(blob), FileMode.Open, FileAccess.Read);
            using var r = new StreamReader(p.GetParts().Single(x => x.Uri.OriginalString.EndsWith(".xaml")).GetStream());
            return r.ReadToEnd();
        }

        // The same font CreateNoteFromDocument puts on a note before saving it.
        private static byte[] SaveAsNote(FlowDocument d)
        {
            d.FontFamily = new FontFamily("Segoe UI");
            d.FontSize = 13;
            return Save(d);
        }

        // What an open editor writes: theme color, font and language come from the control.
        private static byte[] SaveFromEditor(byte[] blob)
        {
            var box = new RichTextBox
            {
                FontFamily = new FontFamily("Consolas"), FontSize = 15,
                Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xE6, 0xE6)), Document = Load(blob),
            };
            return Save(box.Document);
        }

        internal static Dictionary<string, byte[]> Build()
        {
            var notes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var m in typeof(KillerNotes.Shell.MainWindow).GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
                         .Where(m => m.Name.StartsWith("Demo") && m.ReturnType == typeof(FlowDocument) && m.GetParameters().Length == 0))
                notes["demo-" + m.Name.Substring(4)] = SaveAsNote((FlowDocument)m.Invoke(null, null)!);
            notes["text"] = SaveAsNote(TextNote());
            notes["blocks"] = SaveAsNote(BlockNote());
            notes["odd"] = SaveAsNote(OddNote());
            notes["media"] = SaveAsNote(MediaNote());
            notes["empty"] = SaveAsNote(new FlowDocument(new Paragraph()));
            notes["noblocks"] = SaveAsNote(new FlowDocument());
            notes["markdown"] = SaveAsNote(MarkdownConvert.ToDocument(MarkdownSource, 13, true));
            notes["html"] = SaveAsNote(HtmlConvert.ToDocument(HtmlSource, 13));
            notes["variants"] = SaveAsNote(VariantNote());
            foreach (var pair in notes.ToList()) notes["editor-" + pair.Key] = SaveFromEditor(pair.Value);
            notes["long"] = SaveAsNote(Long(5000));
            return notes;
        }

        private const string MarkdownSource =
            "# Heading\n\nSome **bold**, *italic*, ~~gone~~ and `code`.\n\n- one\n  - nested\n- two\n\n1. first\n2. second\n\n- [ ] open\n- [x] done\n\n" +
            "> quoted\n\n```\nindented   spaces\n\ttab\n```\n\n[link](https://example.com/a?b=1&c=2)\n\n| A | B |\n|---|---|\n| 1 | <two> |\n\n  leading and trailing  \n{Binding} {}braces";

        private const string HtmlSource =
            "<h2>Title</h2><p>Text with <b>bold</b> <i>italic</i> <u>under</u> <a href=\"https://example.com/?x=1&amp;y=2\">link</a><br>second line</p>" +
            "<ul><li>a<ul><li>b</li></ul></li><li>c</li></ul><table><tr><th>H</th><th>I</th></tr><tr><td colspan=\"2\">wide</td></tr></table>";

        private static SolidColorBrush B(string hex) => new((Color)ColorConverter.ConvertFromString(hex));

        internal static byte[] Png(int w, int h, bool alpha)
        {
            var px = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    px[i] = (byte)(x * 5); px[i + 1] = (byte)(y * 7); px[i + 2] = (byte)(x * y);
                    px[i + 3] = alpha ? (byte)(x * 255 / w) : (byte)255;
                }
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4)));
            using var ms = new MemoryStream();
            enc.Save(ms);
            return ms.ToArray();
        }

        private static Image Picture(int w, int h, bool alpha)
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = new MemoryStream(Png(w, h, alpha));
            bmp.EndInit();
            bmp.Freeze();
            return new Image { Source = bmp };
        }

        private static FlowDocument TextNote()
        {
            var d = new FlowDocument();
            void P(params Inline[] inlines) { var p = new Paragraph(); p.Inlines.AddRange(inlines); d.Blocks.Add(p); }

            P(new Run("plain "), new Bold(new Run("bold ")), new Italic(new Run("italic ")), new Underline(new Run("under ")),
              new Run("strike ") { TextDecorations = TextDecorations.Strikethrough },
              new Run("both ") { TextDecorations = [.. TextDecorations.Underline, .. TextDecorations.Strikethrough] },
              new Run("semi") { FontWeight = FontWeights.SemiBold });
            P(new Run("E=mc"), new Run("2") { BaselineAlignment = BaselineAlignment.Superscript, FontSize = 9 },
              new Run(" H"), new Run("2") { BaselineAlignment = BaselineAlignment.Subscript, FontSize = 9 }, new Run("O"));
            P(new Run("highlight") { Background = B("#80FFE45C"), Foreground = B("#FF101010") }, new Run(" red") { Foreground = B("#DD504B") });
            P(new Run("   leading, trailing   "), new Run("a  b\tc d"));
            P(new Run("line one"), new LineBreak(), new Run("line two"), new LineBreak(), new LineBreak(), new Run("after blank"));
            P(new Run("emoji \U0001F525\U0001F469‍\U0001F4BB combining é cjk 日本語 bullet • �"));
            P(new Run("<xml attr=\"v\"> & 'quotes' ]]> {Binding X} {}"));
            P(new Run("{StaticResource nope}"));
            P(new Run("{}already escaped"));
            P(new Run("☐ open task"));
            P(new Run("☑ done task"));
            P(new Run("See [[Another note]] and "), new Hyperlink(new Run("a link")) { NavigateUri = new Uri("https://example.com/p?a=1&b=%20x#frag") },
              new Run(" or "), new Hyperlink(new Run("mail")) { NavigateUri = new Uri("mailto:someone@example.com") });
            d.Blocks.Add(new Paragraph(new Run("مرحبا שלום")) { FlowDirection = FlowDirection.RightToLeft });
            d.Blocks.Add(new Paragraph(new Run("centered")) { TextAlignment = TextAlignment.Center });
            d.Blocks.Add(new Paragraph(new Run("indented")) { TextIndent = 24, Margin = new Thickness(40, 2, 0, 2), LineHeight = 22 });
            d.Blocks.Add(new Paragraph(new Span(new Run("nested ") { FontSize = 20 }) { FontFamily = new FontFamily("Georgia, Times New Roman"), Foreground = B("#3f9b56") }));
            d.Blocks.Add(new Paragraph());
            d.Blocks.Add(new Paragraph(new Run("last")));
            return d;
        }

        private static FlowDocument BlockNote()
        {
            var d = new FlowDocument();
            ListItem Item(string t, params Block[] more) { var li = new ListItem(new Paragraph(new Run(t))); li.Blocks.AddRange(more); return li; }
            static List L(TextMarkerStyle s, int start, params ListItem[] items) { var l = new List { MarkerStyle = s, StartIndex = start }; l.ListItems.AddRange(items); return l; }
            foreach (TextMarkerStyle style in Enum.GetValues(typeof(TextMarkerStyle)))
            {
                var inner = L(TextMarkerStyle.LowerRoman, 4, Item("inner 1"), Item("inner 2"));
                d.Blocks.Add(L(style, 3, Item(style + " one", inner), Item("two", new Paragraph(new Run("second paragraph")))));
            }
            d.Blocks.Add(new Paragraph { FontSize = 2, Margin = new Thickness(0, 8, 0, 8), BorderBrush = B("#5a5a5a"), BorderThickness = new Thickness(0, 0, 0, 1) });

            var t = new Table { CellSpacing = 0, Margin = new Thickness(0, 6, 0, 6), BorderBrush = B("#5a5a5a"), BorderThickness = new Thickness(1, 1, 0, 0) };
            t.Columns.Add(new TableColumn { Width = new GridLength(120) });
            t.Columns.Add(new TableColumn { Width = new GridLength(2, GridUnitType.Star) });
            t.Columns.Add(new TableColumn { Background = B("#223344") });
            var g = new TableRowGroup();
            TableCell Cell(string s) => new(new Paragraph(new Run(s))) { BorderBrush = B("#5a5a5a"), BorderThickness = new Thickness(0, 0, 1, 1), Padding = new Thickness(6, 3, 6, 3) };
            var r1 = new TableRow { Background = B("#101820") };
            var wide = Cell("spans two"); wide.ColumnSpan = 2; r1.Cells.Add(wide); r1.Cells.Add(Cell("c"));
            var r2 = new TableRow(); var tall = Cell("spans rows"); tall.RowSpan = 2; r2.Cells.Add(tall); r2.Cells.Add(Cell("b2")); r2.Cells.Add(Cell(""));
            var r3 = new TableRow(); r3.Cells.Add(Cell("b3"));
            var nested = Cell("has list"); nested.Background = B("#40DD504B"); nested.Blocks.Add(new List(Item("in cell"))); r3.Cells.Add(nested);
            g.Rows.Add(r1); g.Rows.Add(r2); g.Rows.Add(r3); t.RowGroups.Add(g);
            d.Blocks.Add(t);

            d.Blocks.Add(new Section(new Paragraph(new Run("in a section"))) { Background = B("#FFEFEFEF"), Padding = new Thickness(8), BorderBrush = B("#CC0000"), BorderThickness = new Thickness(3, 0, 0, 0) });
            d.Blocks.Add(new Paragraph(new Run("tail")));
            return d;
        }

        /// <summary>Shapes the editor rarely makes: long numbered lists, cells holding more than one
        /// block, a table inside a table, empty items and a list as the very first thing.</summary>
        /// <summary>Subscript and superscript as Ctrl+= and Ctrl+Shift+= leave them in WPF's editor.</summary>
        private static FlowDocument VariantNote()
        {
            Run Shifted(string text, FontVariants variant) { var run = new Run(text); Typography.SetVariants(run, variant); return run; }
            var p = new Paragraph();
            p.Inlines.Add(new Run("H"));
            p.Inlines.Add(Shifted("2", FontVariants.Subscript));
            p.Inlines.Add(new Run("O and x"));
            p.Inlines.Add(Shifted("n", FontVariants.Superscript));
            // And as 2.0.1 stores them.
            Run Stored(string text, BaselineAlignment shift) => new(text) { BaselineAlignment = shift, FontSize = 8 };
            var q = new Paragraph();
            q.Inlines.Add(new Run("CO"));
            q.Inlines.Add(Stored("2", BaselineAlignment.Subscript));
            q.Inlines.Add(new Run(" and E=mc"));
            q.Inlines.Add(Stored("2", BaselineAlignment.Superscript));
            var d = new FlowDocument(p);
            d.Blocks.Add(q);
            return d;
        }

        private static FlowDocument OddNote()
        {
            var d = new FlowDocument();
            static Paragraph P(string s) => new(new Run(s));
            static List L(TextMarkerStyle style, int start, int count)
            {
                var l = new List { MarkerStyle = style, StartIndex = start };
                for (int i = 0; i < count; i++) l.ListItems.Add(new ListItem(P("item " + i)));
                return l;
            }
            static Table T(params Block[][] cells)
            {
                var g = new TableRowGroup();
                var r = new TableRow();
                foreach (var blocks in cells) { var c = new TableCell(); c.Blocks.AddRange(blocks); r.Cells.Add(c); }
                g.Rows.Add(r);
                var t = new Table();
                t.RowGroups.Add(g);
                return t;
            }
            d.Blocks.Add(L(TextMarkerStyle.Disc, 1, 2));
            d.Blocks.Add(L(TextMarkerStyle.LowerLatin, 24, 6));
            d.Blocks.Add(L(TextMarkerStyle.UpperLatin, 701, 3));
            d.Blocks.Add(L(TextMarkerStyle.LowerRoman, 3998, 3));
            d.Blocks.Add(L(TextMarkerStyle.UpperRoman, 39, 11));
            var gaps = new List();
            gaps.ListItems.Add(new ListItem(new Paragraph()));
            gaps.ListItems.Add(new ListItem { Blocks = { new Section(P("in a section")) } });
            gaps.ListItems.Add(new ListItem { Blocks = { L(TextMarkerStyle.Decimal, 1, 2) } });
            d.Blocks.Add(gaps);
            d.Blocks.Add(T([P("one"), P("two")], [new Paragraph()], [L(TextMarkerStyle.Square, 1, 2)], [P("last")]));
            d.Blocks.Add(T([T([P("inner a")], [P("inner b")])], [new BlockUIContainer(Picture(8, 8, false))], [new Section(P("boxed"))], [new BlockUIContainer(Picture(8, 8, false))]));
            d.Blocks.Add(new Paragraph(new Run("before ")) { Inlines = { new Figure(P("in a figure")), new Run("between"), new Floater(P("in a floater")) { }, new Run(" after") } });
            return d;
        }

        private static FlowDocument MediaNote()
        {
            var d = new FlowDocument();
            static Image Img(bool alpha, double w) { var i = Picture(40, 30, alpha); i.Width = w; i.MaxWidth = 640; i.Stretch = Stretch.Uniform; return i; }
            d.Blocks.Add(new Paragraph(new Run("inline ")) { Inlines = { new InlineUIContainer(Img(false, 80)), new Run(" after") } });
            var sketch = Img(true, 120); sketch.ToolTip = "kn-sk:" + new string('a', 64);
            d.Blocks.Add(new BlockUIContainer(sketch));
            var rec = Img(true, 60); rec.ToolTip = "kn-rec:" + new string('b', 64);
            d.Blocks.Add(new Paragraph(new InlineUIContainer(rec)));
            // The shape Editor.Float.cs makes.
            var floated = new Paragraph();
            floated.Inlines.Add(new Floater(new BlockUIContainer(Img(false, 100)))
            { Width = 116, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 12, 0), Padding = new Thickness(8), BorderThickness = new Thickness(0) });
            floated.Inlines.Add(new Run("text that wraps beside the picture"));
            d.Blocks.Add(floated);
            // A different picture, so two of them cannot be swapped without being noticed.
            var other = Picture(17, 9, false); other.Stretch = Stretch.None;
            d.Blocks.Add(new Paragraph(new InlineUIContainer(other)));
            d.Blocks.Add(new Paragraph(new Run("end")));
            return d;
        }

        private static FlowDocument Long(int paragraphs)
        {
            var d = new FlowDocument();
            for (int i = 0; i < paragraphs; i++)
                d.Blocks.Add(new Paragraph(new Run("Line " + i + " with ")) { Inlines = { new Bold(new Run("bold")), new Run(" and some ordinary words after it.") } });
            return d;
        }
    }
}
