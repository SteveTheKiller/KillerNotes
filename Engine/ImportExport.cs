namespace KillerNotes.Services
{
    /// <summary>What the open notepad already holds, for the preview: sources imported before
    /// ("path|hash"), folded titles, and group paths.</summary>
    internal sealed class ImportState(HashSet<string> sources, HashSet<string> titles, HashSet<string> groups)
    {
        public HashSet<string> Sources { get; } = sources;
        public HashSet<string> Titles { get; } = titles;
        public HashSet<string> Groups { get; } = groups;
    }

    /// <summary>One note ready for NoteStore.ImportBatch.</summary>
    internal sealed class PreparedImport
    {
        public string Title = "";
        public string Group = "";                // a group path, NoteStore.GroupSep between levels
        public List<string> Tags = [];
        public DateTime Created, Modified;
        public bool Pinned;
        public string Color = "";
        public int Format;
        public byte[] Content = [];
        public string Plain = "";
        public List<string> Links = [];
        public List<Attachment> Attachments = [];
        public string SourceKey = "";
        public string SourceHash = "";
    }

    /// <summary>Where the exporter reads note bodies and attachments from.</summary>
    internal interface IVaultSource
    {
        byte[]? LoadContent(long id);
        Attachment? GetAttachment(string hash);
    }
}
