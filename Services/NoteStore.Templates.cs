using System;
using System.IO;
using System.Linq;
#if NET48
using System.Windows;
using System.Windows.Documents;
#else
using KillerNotes.Documents;
using KillerNotes.Shell;
#endif

namespace KillerNotes.Services
{
    /// <summary>The part of copying a note that needs WPF. The rest is NoteStore.AddCopy.</summary>
    public static class NoteStoreTemplates
    {
        extension(NoteStore)
        {
            /// <summary>Copies a saved note, optionally filling its template placeholders.</summary>
            public static long CreateFromTemplate(long templateId, string? title = null, string? group = null, bool expand = true)
            {
                if (!NoteStore.IsOpen || NoteStore.IsReadOnly) return -1;
                var tpl = NoteStore.List().FirstOrDefault(n => n.Id == templateId);
                if (tpl == null) return -1;
                var now = DateTime.Now;
                string newTitle = title ?? (expand ? TemplateText.Expand(tpl.Title, now) : tpl.Title);
                byte[]? blob = NoteStore.LoadContent(templateId);
                string sourcePlain = NoteStore.LoadPlain(templateId);
                string labelTail = "";
                byte[] content;
                string plain;
                if (tpl.IsMarkdown)
                {
                    plain = MarkdownBlob.Decode(blob);
                    if (sourcePlain.StartsWith(plain, StringComparison.Ordinal)) labelTail = sourcePlain.Substring(plain.Length);
                    if (expand) plain = TemplateText.Expand(plain, now);
                    content = MarkdownBlob.Encode(plain);
                }
                else
                {
#if NET48
                    var doc = new FlowDocument();
                    if (blob != null)
                    {
                        using var ms = new MemoryStream(blob);
                        new TextRange(doc.ContentStart, doc.ContentEnd).Load(ms, DataFormats.XamlPackage);
                    }
                    string sourceText = new TextRange(doc.ContentStart, doc.ContentEnd).Text;
                    if (sourcePlain.StartsWith(sourceText, StringComparison.Ordinal)) labelTail = sourcePlain.Substring(sourceText.Length);
                    if (expand) TemplateText.ExpandDocument(doc, now);
                    var range = new TextRange(doc.ContentStart, doc.ContentEnd);
                    using var outMs = new MemoryStream();
                    range.Save(outMs, DataFormats.XamlPackage);
                    content = outMs.ToArray();
                    plain = range.Text;
#else
                    var note = blob == null ? NoteContent.Empty : NotePackage.Read(blob);
                    string sourceText = NoteText.Of(note);
                    if (sourcePlain.StartsWith(sourceText, StringComparison.Ordinal)) labelTail = sourcePlain.Substring(sourceText.Length);
                    if (expand) note = TemplateText.Expand(note, now);
                    content = NotePackage.Write(note);
                    plain = NoteText.Of(note);
#endif
                }
                return NoteStore.AddCopy(tpl, newTitle, group, now, content, expand ? plain + labelTail : sourcePlain, linkText: plain);
            }
        }
    }
}
