using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerFamily.Sync
{
    /// <summary>
    /// The recovery code on a page to keep, printed or as a file. Years later somebody finds it with every device gone, so it says
    /// what it's for, how it's used and what ends it. An app keeps nothing of it, and never puts it into a temporary file.
    /// </summary>
    public sealed class SyncSheet
    {
        /// <summary>The title's text and then the others, in this order. Nothing goes into any of them.</summary>
        public static IReadOnlyList<string> Keys { get; } = new[] { "SheetTitle", "SheetUse", "SheetOnly", "SheetYear", "SheetKeep" }.Select(k => SyncSentences.Start + k).ToArray();

        /// <param name="title">The calendar's or notepad's.</param>
        /// <param name="today">As people write it.</param>
        /// <param name="folder">Where the encrypted copy is. Null for the server, which deletes it after a year.</param>
        public SyncSheet(SyncCode code, string app, string title, string today, Func<string, string> text, string? folder = null)
        {
            Code = code.ToString(); Title = text(Keys[0]); About = string.Join(", ", app, title, today); Texts = Keys.Skip(1).Select(k => folder != null && k == Year ? string.Format(text(InFolder), folder) : text(k)).ToArray();
        }
        private const string Year = SyncSentences.Start + "SheetYear";
        /// <summary>Stands in that one's place. The folder goes into it.</summary>
        public const string InFolder = SyncSentences.Start + "SheetFolder";
        public string Title { get; }
        public string About { get; }
        public string Code { get; }
        public IReadOnlyList<string> Texts { get; }

        /// <summary>A web page that needs nothing from anywhere. Every browser can open and print it, also when these apps are long gone.</summary>
        /// <param name="language">Such as <c>de-DE</c>.</param>
        public string ToHtml(string language, bool rightToLeft)
        {
            var (path, size) = SyncQr.Draw(Code);
            static string Safe(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
            return "<!doctype html>\n<html lang=\"" + Safe(language) + "\"" + (rightToLeft ? " dir=\"rtl\"" : "") + ">\n<head>\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n<title>" + Safe(Title) + "</title>\n" +
                "<style>\nbody { margin: 3em auto; max-width: 36em; padding: 0 1em; background: #fff; color: #000; font: 16px/1.5 \"Segoe UI\", system-ui, sans-serif; }\nh1 { margin: 0; font-size: 28px; }\n" +
                "svg { display: block; width: 14em; margin: 1.5em 0 1em; }\n.code { margin: 0 0 1.5em; font: bold 19px/1.5 Consolas, \"DejaVu Sans Mono\", monospace; }\n[dir=rtl] .code { text-align: right; }\n</style>\n</head>\n<body>\n" +
                "<h1>" + Safe(Title) + "</h1>\n<p>" + Safe(About) + "</p>\n<svg viewBox=\"0 0 " + size + " " + size + "\" role=\"img\" aria-label=\"" + Code + "\"><path d=\"" + path + "\"/></svg>\n<p class=\"code\" dir=\"ltr\">" + Code + "</p>\n" +
                string.Concat(Texts.Select(t => "<p>" + Safe(t) + "</p>\n")) + "</body>\n</html>\n";
        }
    }
}
