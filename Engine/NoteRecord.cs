namespace KillerNotes.Models
{
    /// <summary>One row of the notes table, metadata only: what NoteStore lists. The content is
    /// loaded separately (NoteStore.LoadContent). An app that shows rows derives its own from this,
    /// as KillerNotes' sidebar does (Models/Note.cs), and overrides what it has to react to.</summary>
    public class NoteRecord
    {
        public const int FormatRich = 0;       // the content is a XamlPackage
        public const int FormatMarkdown = 1;   // the content is markdown text

        public long Id { get; set; }
        public virtual string Title { get; set; } = "";
        public string Notebook { get; set; } = "";
        public string Tags { get; set; } = "";
        public DateTime Created { get; set; }
        public virtual DateTime Modified { get; set; }
        public virtual string Snippet { get; set; } = "";      // first line of plain text, for the list
        public virtual string TitleColor { get; set; } = "";   // "#RRGGBB", "" = follow the theme
        public bool SpellCheck { get; set; }                   // per-note spell check (off by default)
        // Per-note syntax highlighting (off by default). Metadata rather than something carried
        // by the document: the flag used to live on FlowDocument.Tag, and TextRange.Save with
        // XamlPackage serializes a Section of the content BETWEEN ContentStart and ContentEnd,
        // so the FlowDocument element never reached the blob and every note reopened with
        // highlighting off.
        public bool SyntaxHighlight { get; set; }
        public int SortOrder { get; set; }                     // global custom-order position (#4)
        public virtual bool Pinned { get; set; }
        public DateTime? Deleted { get; set; }                 // when it was trashed, null for a live note
        public bool IsDeleted => Deleted != null;
        public virtual int Format { get; set; }
        public bool IsMarkdown => Format == FormatMarkdown;
        // Detection describes the source without changing its stored content format.
        public virtual bool DetectedMarkdown { get; set; }
    }
}
