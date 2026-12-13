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

        public static FlowDocument Render(string source, double fontSize)
        {
            // Preserve technical placeholders while leaving code examples untouched.
            string prepared = MarkdownDetection.Tokens.Replace(source, token => token.Value.StartsWith("<") &&
                !MarkdownDetection.HtmlTag.IsMatch(token.Value) ? WebUtility.HtmlEncode(token.Value) : token.Value);
            return HtmlConvert.ToDocument(Markdown.ToHtml(prepared, Pipeline), fontSize);
        }
    }
}
