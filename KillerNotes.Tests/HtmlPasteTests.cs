using System;
using System.Linq;
using System.Threading;
using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// A web paste is cleaned up on the UI thread (WebPaste.cs), so every malformed fragment must finish promptly. A
    /// script or style close tag missing its final '>' once reset the scan to the start of the input and looped
    /// forever. This file is shared: the Linux tests compile it too.
    /// </summary>
    public sealed class HtmlPasteTests
    {
        [Theory]
        [InlineData("<a href=\"https://example.com\">x</a><script>bad()</script")]
        [InlineData("<style>p{}</style")]
        [InlineData("text<script>")]
        [InlineData("<script></")]
        [InlineData("<!-- open comment")]
        [InlineData("<b><i><a href='https://a'>a")]
        [InlineData("<table><tr><td><table><tr><td>a")]
        [InlineData("</table></td></tr><td>stray")]
        [InlineData("<")]
        [InlineData("")]
        public void MalformedFragmentsFinishPromptly(string html)
        {
            ConvertWithin(html, TimeSpan.FromSeconds(3));
        }

        [Fact]
        public void TextAroundAnUnterminatedScriptCloseIsKept()
        {
            var (links, text) = ConvertWithin("<a href=\"https://example.com\">site</a> before<script>x</script", TimeSpan.FromSeconds(3));
            Assert.Equal(1, links);
            Assert.Contains("before", text);
            Assert.DoesNotContain("x", text.Replace("before", ""));
        }

        /// <summary>Cleans up on another thread with a deadline: the link count and the words.</summary>
        private static (int Links, string Text) ConvertWithin(string html, TimeSpan limit)
        {
            (int, string) result = default;
            Exception? failure = null;
            var t = new Thread(() =>
            {
                try
                {
                    var note = WebPaste.ToNote(html);
                    result = (note.Descendants().Count(n => n.Kind == NodeKind.Hyperlink),
                        string.Concat(note.Descendants().Where(n => n.Kind == NodeKind.Run).Select(n => n.Text)));
                }
                catch (Exception ex) { failure = ex; }
            }) { IsBackground = true };
            t.Start();
            Assert.True(t.Join(limit), $"Web paste cleanup did not finish within {limit.TotalSeconds:0}s for: {html}");
            if (failure != null) throw failure;
            return result;
        }
    }
}
