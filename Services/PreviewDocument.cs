using System.Net;
using System.Text.RegularExpressions;
#if NET48
using System.Windows.Documents;
#else
using KillerNotes.Documents;
#endif
using Markdig;

namespace KillerNotes.Services
{
    internal static class PreviewDocument
    {
        private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
            .UseAdvancedExtensions().Build();

        // Drawn, but not a sign of HTML: they are common in Markdown, which would then lose its headings.
        private static readonly Regex Lowered = new(@"^</?su[bp](?=\s|/?>)", RegexOptions.IgnoreCase);

        public static bool HasHtml(string source) => MarkdownDetection.HasHtml(source);

        public static bool IsMarkdown(string source) => MarkdownDetection.IsMarkdown(source);

#if NET48
        public static FlowDocument Render(string source, double fontSize) => HtmlConvert.ToDocument(Html(source), fontSize);
#else
        public static NoteNode Render(string source) => NoteHtml.ToNote(Html(source));

        /// <summary>Code on the code tint and tables in the text color, as the theme has them now.</summary>
        public static NoteNode Themed(NoteNode node, string? code, string? ink)
        {
            var children = new NoteNode[node.Children.Count];
            bool changed = false;
            for (int i = 0; i < children.Length; i++) changed |= !ReferenceEquals(children[i] = Themed(node.Children[i], code, ink), node.Children[i]);
            if (changed) node = node.WithChildren(children);
            if (node.Kind is NodeKind.Paragraph or NodeKind.Run && node["FontFamily"]?.Contains("Consolas", StringComparison.OrdinalIgnoreCase) == true) return node.With("Background", code);
            return node.Kind is NodeKind.Table or NodeKind.TableCell ? node.With("BorderBrush", ink) : node;
        }
#endif

        private static string Html(string source)
        {
            // Preserve technical placeholders while leaving code examples untouched.
            string prepared = MarkdownDetection.Tokens.Replace(source, token => token.Value.StartsWith("<") &&
                !MarkdownDetection.HtmlTag.IsMatch(token.Value) && !Lowered.IsMatch(token.Value) ? WebUtility.HtmlEncode(token.Value) : token.Value);
            return Markdown.ToHtml(prepared, Pipeline);
        }
    }
}
