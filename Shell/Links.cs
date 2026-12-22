using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using KillerNotes.Controls;
#if NET48
using PlainClipboard = System.Windows.Clipboard;
#else
using PlainClipboard = KillerFamily.Compat.Clipboard;   // an Avalonia window has a Clipboard property of its own
#endif
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    // Hyperlinks (1.1.3, MrPapaya's CherryTree paste thread, DantexDT's +1): clickable
    // links in notes, preserved on paste, insertable with Ctrl+K, auto-linked as you type.
    //
    //  - Ctrl+Click opens a link (the standard editable-RichTextBox gesture). Only http,
    //    https, and mailto ever reach the shell - a hostile .kndb cannot hand it a
    //    script path.
    //  - Paste: WPF converts RTF natively (Word links already arrive as Hyperlinks) but
    //    has NO HTML clipboard path - which is why CherryTree and browser links pasted
    //    as dead text. PasteHtmlInto runs the web paste cleanup Linux runs too
    //    (Services/WebPaste.cs): the structure stays, the page's look goes, and a bare
    //    line of words is left to the native paste.
    //  - Ctrl+K wraps the selection in a link (or edits the link under the caret) via
    //    the kit InputDialog; clearing the address removes the link.
    //  - Typing space / enter right after "https://..." or "www...." links the word.
    //  - Styling is an implicit accent-colored Hyperlink style in Editor.Resources;
    //    NormalizeElement (Editor.cs) clears the baked link-blue on load and paste so
    //    every link follows the live theme.
    public partial class MainWindow
    {
        // Ctrl+K, linking as you type and the paste are the RichTextBox's below; Linux/Editor.Tools.Linux.cs has the
        // Linux app's.
        private void InitLinks()
        {
#if NET48
            Editor.IsDocumentEnabled = true;   // Hyperlinks are interactive while editable
            Editor.AddHandler(Hyperlink.RequestNavigateEvent,
                new System.Windows.Navigation.RequestNavigateEventHandler((_, e) =>
                {
                    OpenLink(e.Uri);
                    e.Handled = true;
                }));
#else
            // The surface opens nothing itself; Ctrl+Click is looked for before it moves the caret.
            Editor.PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || Editor.LinkAt(e.GetPosition(Editor)) is not { } address) return;
                e.Handled = true;
                OpenLink(Uri.TryCreate(address, UriKind.Absolute, out var uri) ? uri : null);
            };
#endif
            // Auto-link runs BEFORE the space/enter inserts, while the word is complete.
            Editor.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is Key.Space or Key.Return &&
                    Keyboard.Modifiers == ModifierKeys.None) AutoLinkWordBeforeCaret();
            };
        }

        private void OpenLink(Uri? uri)
        {
            if (Services.LinkPolicy.AllowedHref(uri) is not string s) return;
            try { Process.Start(new ProcessStartInfo(s) { UseShellExecute = true }); }
            catch { FlashStatus(Loc("Str_St_LinkFailed")); }
        }

        // ---- Ctrl+K: insert / edit ----

        private void LinkMenu_Click(object sender, RoutedEventArgs e) => LinkShortcut();

        private void MarkdownLink_ToolTipOpening(object sender, ToolTipEventArgs e) =>
            ((Button)sender).ToolTip = KillerFamily.Layout.ShortcutHints.WithHint(Loc("Str_Ctx_Link"),"Ctrl+K");

#if NET48
        private void LinkShortcut()
        {
            if (!CanEditCurrentNote()) return;
            var markdownLink = UsesMarkdownTools ? MarkdownLinkAtSelection() : null;
            var existing = UsesMarkdownTools ? null : FindLink(Editor.Selection.Start) ?? FindLink(Editor.Selection.End);
            string initial = markdownLink?.Address ?? existing?.NavigateUri?.OriginalString ?? GuessClipboardUrl();

            var dlg = new InputDialog(
                Loc(existing is null && markdownLink == null ? "Str_Dlg_LinkAdd" : "Str_Dlg_LinkEdit"),
                initial, Loc("Str_Btn_Link")) { Owner = this };
            dlg.ShowDialog();
            if (!dlg.Confirmed) return;

            string raw = dlg.Value.Trim();
            if (UsesMarkdownTools)
            {
                if (raw.Length == 0 && markdownLink == null) return;
                Uri? destination = raw.Length == 0 ? null : ParseUrl(raw);
                if (raw.Length > 0 && destination == null) { FlashStatus(Loc("Str_St_LinkBad")); return; }
                string label = markdownLink?.Label ?? (Editor.Selection.IsEmpty ? raw : Editor.Selection.Text.TrimEnd('\r','\n'));
                if (label.IndexOfAny(new[] { '\r','\n' }) >= 0) { FlashStatus(Loc("Str_St_LinkNotText")); return; }
                if (markdownLink == null) label = label.Replace("\\","\\\\").Replace("[","\\[").Replace("]","\\]");
                string address = destination?.AbsoluteUri.Replace("(","%28").Replace(")","%29") ?? "";
                Editor.BeginChange();
                try
                {
                    var range = markdownLink?.Range ?? new TextRange(Editor.Selection.Start,Editor.Selection.End);
                    range.Text = destination == null ? label : "["+label+"]("+address+")";
                    Editor.CaretPosition = range.End;
                }
                finally { Editor.EndChange(); }
                MarkDirty();
                Editor.Focus();
                return;
            }
            if (existing != null)
            {
                if (raw.Length == 0) { Unlink(existing); MarkDirty(); return; }   // cleared = unlink
                if (ParseUrl(raw) is not Uri edited) { FlashStatus(Loc("Str_St_LinkBad")); return; }
                existing.NavigateUri = edited;
                MarkDirty();
                return;
            }

            if (raw.Length == 0) return;
            if (ParseUrl(raw) is not Uri url) { FlashStatus(Loc("Str_St_LinkBad")); return; }
            if (Editor.Selection.IsEmpty)
            {
                var h = new Hyperlink(new Run(raw), Editor.CaretPosition) { NavigateUri = url };
                Editor.CaretPosition = h.ElementEnd;
            }
            else
            {
                // A Hyperlink spans Inlines within ONE Paragraph. An image or a recording chip sits
                // in its own container block, so selecting one gives pointers whose Paragraph is
                // null or differs - and the ctor throws ArgumentException ("'start' and 'end'
                // TextPointers are not in the same Paragraph") rather than failing softly. A
                // selection dragged across a paragraph break does the same.
                var from = Editor.Selection.Start.Paragraph;
                var to = Editor.Selection.End.Paragraph;
                if (from == null || !ReferenceEquals(from, to))
                { FlashStatus(Loc("Str_St_LinkNotText")); return; }
                try { _ = new Hyperlink(Editor.Selection.Start, Editor.Selection.End) { NavigateUri = url }; }
                catch (ArgumentException) { FlashStatus(Loc("Str_St_LinkNotText")); return; }
            }
            MarkDirty();
        }

        private (TextRange Range, string Label, string Address)? MarkdownLinkAtSelection()
        {
            var selection = Editor.Selection;
            var paragraph = selection.Start.Paragraph;
            if (paragraph == null || selection.End.GetInsertionPosition(LogicalDirection.Backward)?.Paragraph != paragraph) return null;
            int start = new TextRange(paragraph.ContentStart,selection.Start).Text.Length;
            int end = new TextRange(paragraph.ContentStart,selection.End.CompareTo(paragraph.ContentEnd) > 0 ? paragraph.ContentEnd : selection.End).Text.Length;
            foreach (Match match in Regex.Matches(TextOf(paragraph),@"(?<!!)\[(?<label>(?:\\.|[^\]\\\r\n])*)\]\((?<url><[^>\r\n]*>|[^()\r\n]*(?:\([^()\r\n]*\)[^()\r\n]*)*)\)"))
            {
                if (start < match.Index || end > match.Index+match.Length) continue;
                return (new TextRange(At(match.Index),At(match.Index+match.Length)),match.Groups["label"].Value,
                    match.Groups["url"].Value.Trim('<','>'));
            }
            return null;

            TextPointer At(int offset)
            {
                var position = paragraph.ContentStart;
                while (position.CompareTo(paragraph.ContentEnd) < 0)
                {
                    if (position.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.Text)
                    {
                        int length = position.GetTextInRun(LogicalDirection.Forward).Length;
                        if (offset <= length) return position.GetPositionAtOffset(offset,LogicalDirection.Forward);
                        offset -= length;
                    }
                    else if (position.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.ElementStart
                        && position.GetAdjacentElement(LogicalDirection.Forward) is LineBreak) offset -= 2;
                    position = position.GetNextContextPosition(LogicalDirection.Forward) ?? paragraph.ContentEnd;
                }
                return paragraph.ContentEnd;
            }
        }
#endif

        /// <summary>Bare "thekiller.net" style input gets https:// prepended; anything
        /// that then is not an absolute http(s)/mailto URI is rejected.</summary>
        private static Uri? ParseUrl(string raw)
        {
            if (raw.Length == 0) return null;
            if (!Regex.IsMatch(raw, "^[a-zA-Z][a-zA-Z0-9+.-]*:")) raw = "https://" + raw;
            return Uri.TryCreate(raw, UriKind.Absolute, out var u) &&
                   (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps || u.Scheme == "mailto")
                ? u : null;
        }

        private static string GuessClipboardUrl()
        {
            try
            {
                var t = PlainClipboard.GetText()?.Trim() ?? "";
                if (Regex.IsMatch(t, @"^(https?://|www\.)\S+$", RegexOptions.IgnoreCase)) return t;
            }
            catch { /* clipboard busy: no prefill */ }
            return "";
        }

#if NET48
        private static Hyperlink? FindLink(TextPointer? pos)
        {
            for (var d = pos?.Parent as DependencyObject; d != null;
                 d = d is TextElement t ? t.Parent : null)
                if (d is Hyperlink h) return h;
            return null;
        }

        /// <summary>Removes the link wrapper but keeps its text (and formatting).</summary>
        private static void Unlink(Hyperlink h)
        {
            var siblings = h.SiblingInlines;
            if (siblings is null) return;
            foreach (var i in h.Inlines.ToList())
            {
                h.Inlines.Remove(i);
                siblings.InsertBefore(h, i);
            }
            siblings.Remove(h);
        }

        // ---- Auto-link while typing ----

        private void AutoLinkWordBeforeCaret()
        {
            if (UsesMarkdownTools) return;
            try
            {
                if (_currentId < 0 || !Editor.Selection.IsEmpty || !CanEditCurrentNote(explain: false)) return;
                var caret = Editor.CaretPosition;
                if (FindLink(caret) != null) return;   // already inside a link
                string back = caret.GetTextInRun(LogicalDirection.Backward);
                var m = Regex.Match(back, @"(https?://\S+|www\.\S+)$", RegexOptions.IgnoreCase);
                if (!m.Success) return;
                // Trailing sentence punctuation belongs to the sentence, not the URL.
                string url = m.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')');
                if (url.Length < 5) return;
                var start = caret.GetPositionAtOffset(-m.Length);
                var end = caret.GetPositionAtOffset(-(m.Length - url.Length));
                if (start is null || end is null) return;
                if (ParseUrl(url) is not Uri u) return;
                var h = new Hyperlink(start, end) { NavigateUri = u };
                Editor.CaretPosition = h.ElementEnd;
                MarkDirty();
            }
            catch { /* linkifying must never break typing */ }
        }

        // ---- HTML clipboard paste (CherryTree, browsers) ----

        /// <summary>Handles a paste whose only rich format is HTML: WPF has no native HTML paste,
        /// so web pages and CherryTree went in as plain text. Returns false (native paste
        /// proceeds) for a bare line of words.</summary>
        private bool TryPasteHtml(System.Windows.DataObjectPastingEventArgs e)
        {
            try
            {
                if (e.DataObject.GetData(DataFormats.Html) is not string cf ||
                    cf.Length == 0 || cf.Length > 2_000_000) return false;
                CapturePasteRange();
                if (!PasteHtmlInto(Editor, cf)) { _pasteDoc = null; return false; }   // a bare line of words: native paste
                e.CancelCommand();
                MarkDirty();
                // The same theme tidy-up the native paste gets: pasted neutral colors follow
                // the theme and paragraphs take the editor's own margins.
                _pasteKeepsTableStyle = false;
                Dispatcher.BeginInvoke(new Action(NormalizePastedContent),
                    System.Windows.Threading.DispatcherPriority.Background);
                return true;
            }
            catch { _pasteDoc = null; return false; }   // any parse hiccup: the native paste still runs
        }

        /// <summary>Cleans up a CF_HTML payload the way Linux does (Services/WebPaste.cs) and puts it in place of the
        /// box's selection: headings, lists, code, quotes, links, emphasis and tables of data stay, the page's look
        /// goes. Returns false and leaves the box alone for a bare line of words, so the native paste runs.</summary>
        internal static bool PasteHtmlInto(RichTextBox box, string cf)
        {
            var note = Services.WebPaste.ToNote(CfHtmlFragment(cf));
            if (Services.WebPaste.IsPlain(note)) return false;

            // As a XamlPackage, the same way WPF's own paste lands a fragment: the first and last
            // paragraphs merge with the text around the caret and blocks in between stay blocks.
            using var ms = new System.IO.MemoryStream(KillerNotes.Documents.NotePackage.Write(note));
            box.BeginChange();
            try
            {
                box.Selection.Load(ms, DataFormats.XamlPackage);
                box.CaretPosition = box.Selection.End;
            }
            finally { box.EndChange(); }
            return true;
        }

        /// <summary>Ctrl+Shift+V: the clipboard's text alone, as on Linux (NoteSurface.PastePlain).</summary>
        private void PastePlain()
        {
            if (CanEditCurrentNote() && PastePlainFrom(Editor, PlainClipboardText)) MarkDirty();
        }

        /// <summary>The clipboard read Ctrl+Shift+V pastes from: the system clipboard, which a test stands in for.</summary>
        internal static Func<string?> PlainClipboardText = () => Clipboard.ContainsText() ? Clipboard.GetText() : null;

        /// <summary>Pastes what <paramref name="read"/> gives as bare text. Another app holding the clipboard open makes
        /// the read throw; then nothing is pasted, as in the quick note.</summary>
        internal static bool PastePlainFrom(RichTextBox box, Func<string?> read)
        {
            string? text;
            try { text = read(); }
            catch (System.Runtime.InteropServices.ExternalException) { return false; }
            if (string.IsNullOrEmpty(text)) return false;
            PastePlainInto(box, text!);
            return true;
        }

        /// <summary>Puts bare text in place of the box's selection. It takes the look of the line it goes into, and
        /// each of its lines becomes a line.</summary>
        internal static void PastePlainInto(RichTextBox box, string text)
        {
            box.BeginChange();
            try
            {
                box.Selection.Text = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");
                box.CaretPosition = box.Selection.End;
                box.Selection.Select(box.CaretPosition, box.CaretPosition);
            }
            finally { box.EndChange(); }
        }
#endif

        /// <summary>Pulls the fragment out of a CF_HTML payload. The header's byte
        /// offsets are unreliable after decoding, so the marker comments are used.</summary>
        private static string CfHtmlFragment(string cf)
        {
            const string startMark = "<!--StartFragment-->", endMark = "<!--EndFragment-->";
            int s = cf.IndexOf(startMark, StringComparison.OrdinalIgnoreCase);
            int e = cf.IndexOf(endMark, StringComparison.OrdinalIgnoreCase);
            if (s >= 0 && e > s) return cf[(s + startMark.Length)..e];
            int body = cf.IndexOf("<html", StringComparison.OrdinalIgnoreCase);
            return body >= 0 ? cf[body..] : cf;
        }
    }
}
