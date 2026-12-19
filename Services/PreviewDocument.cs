using System.Net;
using System.Windows.Documents;
using Markdig;

namespace KillerNotes.Services
{
    internal static class PreviewDocument
    {
        private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
            .UseAdvancedExtensions().Build();

        public static bool HasHtml(string source) => MarkdownDetection.HasHtml(source);

        public static bool IsMarkdown(string source) => MarkdownDetection.IsMarkdown(source);

#if NET48
        public static FlowDocument Render(string source, double fontSize) => HtmlConvert.ToDocument(Html(source), fontSize);
#else
        public static Documents.NoteNode Render(string source) => NoteHtml.ToNote(Html(source));
#endif

        private static string Html(string source)
        {
            // Preserve technical placeholders while leaving code examples untouched.
            string prepared = MarkdownDetection.Tokens.Replace(source, token => token.Value.StartsWith("<") &&
                !MarkdownDetection.HtmlTag.IsMatch(token.Value) ? WebUtility.HtmlEncode(token.Value) : token.Value);
            return Markdown.ToHtml(prepared, Pipeline);
        }
    }
}
