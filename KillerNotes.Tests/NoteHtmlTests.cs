using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using KillerNotes.Documents;
using KillerNotes.Services;
using Markdig;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>The preview and an HTML paste have to show the same note on Windows, where HtmlConvert makes a WPF
    /// document, and on Linux, where NoteHtml makes the note itself.</summary>
    public class NoteHtmlTests
    {
        private static readonly string[] Pages =
        [
            "<p>above</p><hr><p>below</p>",
            "<a data-href=\"https://other.example/\" href=\"https://shown.example/a b\">label</a> and <a href='javascript:alert(1)'>not</a>",
            "<ol data-start=\"9\" start=\"3\"><li>x<li>y<ul><li>in</li></ul></ol>",
            "<p>if x &lt; y and y > 3 then</p><p>or x < y and y > 3</p>",
            "<p>before</p><embed src=\"x.swf\"><p>after</p><frame src=\"y\"><p>last</p>",
            "<script>var a = '<p>no</p>';</script><style>p { }</style>shown<script src=x />still<!-- <b>not</b> -->, <!doctype html>yes",
            "<h1>One</h1><h3>Three <i>slanted</i></h3><h6>Six</h6>text",
            "<b>bold <i>both</i></b> <u>under</u> <s>struck</s> <u><del>two</del></u> <code>x = 1</code>",
            "<pre>\nline one\n\n  line three\r\nfour</pre>after",
            "<h2><pre>odd</pre></h2>",
            "<blockquote>quote<blockquote>deeper<ul><li>item</li></ul></blockquote></blockquote>out",
            "<table><tr><th>a</th><th>b</th></tr><tr><td>1<td><table><tr><td>in</td></tr></table></td></tr></table>end",
            "<table><caption>name</caption><td>no row</td></table><tr><td>no table</td></tr>",
            "<table><tr><th colspan=100>a</th></tr><tr><td rowspan=2>b</td><td>c</td></tr><tr><td>d</td></tr><tr></tr><tbody><tr><td rowspan=0>e</td><td>f</td></tr></table>",
            "<ul><li></li><li><input type=checkbox checked> done</li><li><input type='checkbox'> open</li></ul>",
            "<div>a  b\n c</div><br><div>  d<br>  e</div><img src=x alt=' a cat '><img src=y>",
            "<li>stray</li></ul></blockquote></table></td>more", "<3 is a heart, a<b is not", "", "   ", "<p></p>", "cut off <b",
            "<ul></ul><table></table><p>x</p>",
            "H<sub>2</sub>O and <b>x<sup>2<sub>3</sub></sup></b> y</sub><h2>a<sup>b</sup></h2><pre>c<sub>d</sub></pre>",
        ];

        [Fact]
        public void EveryPageGivesTheSameNote() => Sta.Run(() =>
        {
            var wrong = new List<string>();
            foreach (string page in Pages) Compare(page, page, wrong);
            foreach (string source in new[]
            {
                "# One\n\ntext *a* **b** ~~c~~ `d`\n\n- [ ] x\n- [x] y\n\n1. one\n2. two\n   - in\n\n> quote\n\n| a | b |\n|---|---|\n| 1 | 2 |\n\n---\n\n```\ncode\n  more\n```",
                "see [docs](https://example.com) and <https://example.com>, note[^1]\n\n[^1]: foot",
            })
                Compare(source, Markdown.ToHtml(source, new MarkdownPipelineBuilder().UseAdvancedExtensions().Build()), wrong);
            Assert.True(wrong.Count == 0, string.Join("\n\n", wrong));
        });

        [Fact]
        public void APageNestedWithoutEndIsStillRead()
        {
            foreach (string tag in new[] { "blockquote", "ul><li", "table><tr><td", "b", "div" })
            {
                string page = string.Concat(Enumerable.Repeat("<" + tag + ">", 20000)) + "the end";

                Assert.Contains("the end", NoteText.Of(NoteHtml.ToNote(page)));
            }
        }

        private static void Compare(string name, string html, List<string> wrong)
        {
            var want = NotePackage.Read(NoteCorpus.Save(HtmlConvert.ToDocument(html, 13)));
            var got = NotePackage.Read(NotePackage.Write(NoteHtml.ToNote(html)));
            string a = Show(want), b = Show(got);
            if (a != b) wrong.Add($"{name}\n  want {a}\n  got  {b}");
        }

        // The blocks with the space and the lines around them, and the text with the formats it shows.
        private static string Show(NoteNode note)
        {
            var editor = new NoteEditor(note);
            var lines = editor.Blocks.Select((block, i) =>
            {
                var at = block.Path.Aggregate((Node: note, Kinds: ""), (walk, step) =>
                {
                    var node = walk.Node.Children[step];
                    return (node, walk.Kinds + "/" + node.Kind + Look(node, "MarkerStyle", "StartIndex", "BorderThickness", "Margin", "ColumnSpan", "RowSpan"));
                });
                editor.Select(new(i, 0), new(i, block.Length));
                string across = string.Join(",", new[] { "FontWeight", "FontStyle", "FontSize", "FontFamily" }.Select(p => Value(p, editor.FormatAtStart(p))));
                return at.Kinds + " " + across + " " + string.Concat(Runs(block.Node));
            });
            return string.Join("\n       ", lines);
        }

        private static string Look(NoteNode node, params string[] names) =>
            "(" + string.Join(" ", names.Select(n => Value(n, node[n]))) + ")";

        // What a property is when nothing says it, so that saying the default and leaving it out are the same.
        private static string Value(string name, string? value) => (name, value) switch
        {
            ("FontWeight" or "FontStyle", "Normal") or ("FontSize", "13") or ("FontFamily", "Georgia") => "",   // what a WPF document writes on itself
            ("StartIndex" or "ColumnSpan" or "RowSpan", "1") or ("Margin" or "BorderThickness", "0,0,0,0" or "0" or "Auto") => "",
            // .NET Framework writes 20.15 as 20.150000000000002.
            ("FontSize", { } size) => Math.Round(double.Parse(size, CultureInfo.InvariantCulture), 4).ToString(CultureInfo.InvariantCulture),
            _ => value ?? "",
        };

        private static IEnumerable<string> Runs(NoteNode node) => node.Children.Select(inline => inline.Kind switch
        {
            NodeKind.Run => $"[{inline.Text}{(inline["FontWeight"] == "Bold" ? "*" : "")}{(inline["FontStyle"] == "Italic" ? "/" : "")}{string.Join("", NoteFormat.DecorationsOf(inline))}{(inline["BaselineAlignment"] is "Subscript" or "Superscript" ? inline["BaselineAlignment"] + Value("FontSize", inline["FontSize"]) : "")}]",
            NodeKind.LineBreak => "|",
            NodeKind.Hyperlink => "<" + new Uri(inline["NavigateUri"]!).AbsoluteUri + " " + string.Concat(Runs(inline)) + ">",
            _ => string.Concat(Runs(inline)),
        });
    }
}
