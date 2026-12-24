using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    public partial class MainWindow
    {
        /// <summary>
        /// A stored note off screen, to look for text in and to change it there: what the cross-note
        /// replace, the link rename, a linked mention and the search keys have in common.
        /// </summary>
        private sealed class NoteBody
        {
#if NET48
            private readonly FlowDocument _doc;
            private readonly List<(int Offset, TextPointer Start, int Length)> _runs;

            private readonly Dictionary<string, byte[]> _pictures;

            private NoteBody(FlowDocument doc, Dictionary<string, byte[]> pictures)
            {
                _doc = doc;
                _pictures = pictures;
                (Plain, _runs) = FlattenDoc(doc);
            }

            /// <summary>The note's text as the WPF editor counts it, and as it is stored for the search.</summary>
            internal string Text => new TextRange(_doc.ContentStart, _doc.ContentEnd).Text;

            /// <summary>Throws when the content cannot be read, so that such a note is skipped and never
            /// written back.</summary>
            internal static NoteBody Load(byte[]? blob, int format = Note.FormatRich)
            {
                var pictures = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                return new(NoteSearch.LoadDocument(blob, format, pictures), pictures);
            }

            /// <summary>Puts <paramref name="text"/> in the place of every hit in Plain. Once per note:
            /// Plain is not worked out again.</summary>
            internal void Replace(List<(int Start, int Length)> hits, string text) => ApplyHits(_runs, hits, text);

            /// <summary>A rich note as it is stored.</summary>
            internal byte[] Package() => RichPackage.Save(_doc, _pictures);
#else
            private readonly Documents.NoteEditor _note;

            private NoteBody(Documents.NoteNode note)
            {
                _note = new(note.Children.Count == 0 ? NoteContent.Empty : note);
                Plain = _note.Flat;
            }

            internal string Text => Documents.NoteText.Of(_note.Note);

            internal static NoteBody Load(byte[]? blob, int format = Note.FormatRich)
            {
                if (format == Note.FormatMarkdown)
                    return new(Documents.MarkdownNote.ToNote(MarkdownBlob.IsPackage(blob)
                        ? Documents.MarkdownNote.TextOf(Documents.NotePackage.Read(blob!)) : MarkdownBlob.Decode(blob)));
                return new(blob is { Length: > 0 } ? Documents.NotePackage.Read(blob) : NoteContent.Empty);
            }

            internal void Replace(List<(int Start, int Length)> hits, string text) => _note.Replace([.. hits.Select(h => (h.Start, h.Length, text))]);

            internal byte[] Package() => Documents.NotePackage.Write(_note.Note);
#endif

            /// <summary>The text to search in: a line end after each paragraph, and a mark that nothing
            /// matches where a picture or a recording stands.</summary>
            internal string Plain { get; }
        }
    }
}
