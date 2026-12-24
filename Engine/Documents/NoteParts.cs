using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using KillerNotes.Services;

namespace KillerNotes.Documents
{
    /// <summary>One file a note needs, by the SHA-256 of its bytes.</summary>
    /// <param name="Payload">What a marker names: the strokes of a drawing or the sound of a recording. Null for a picture.</param>
    /// <param name="Bytes">The picture, or null when only a gray one stands there. Always null for a payload, which is in
    /// the notepad and not in the note.</param>
    internal sealed record NoteFile(string Hash, AttachmentKind? Payload, byte[]? Bytes);

    /// <summary>
    /// A rich note in the two forms it has with sync: whole, as it is stored, and as its text alone, which names the
    /// files it needs. So a changed word does not send the pictures again, and a note can be read before they are there.
    ///
    /// The text is the note's XAML with the hash, type and size of each picture where its file was. The same note gives
    /// the same bytes on every system. A picture that is not there yet is a gray one (MissingPicture) in the whole
    /// note, and its name again in the text, so a gray one is never sent.
    ///
    /// Markdown and a note this code cannot read travel as they are.
    /// </summary>
    internal static class NoteParts
    {
        private const string Header = "<?killernotes 1?>";
        private static readonly Regex Address =
            new("^kn-file:([0-9a-f]{64})\\.([a-z0-9]{1,5})\\.([0-9]{1,9})x([0-9]{1,9})$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));

        /// <summary>The note's text and every file it needs, each once.</summary>
        internal static (byte[] Text, IReadOnlyList<NoteFile> Files) TakeOut(byte[] content)
        {
            if (!PackageParts.IsPackage(content)) return (content, []);
            NoteNode note;
            try { note = NotePackage.Read(content); }
            catch (InvalidDataException) { return (content, []); }

            var files = new List<NoteFile>();
            byte[] text = NotePackage.WriteText(note, picture =>
            {
                var gray = MissingPicture.Read(picture.Bytes);
                var (width, height) = gray != null ? (gray.Width, gray.Height) : PictureSize.Of(picture.Bytes);
                var named = gray ?? new MissingPicture(Attachments.HashOf(picture.Bytes), picture.Extension, width, height);
                int known = files.FindIndex(f => f.Payload == null && f.Hash == named.Hash);
                var file = new NoteFile(named.Hash, null, gray != null ? null : picture.Bytes);
                if (known < 0) files.Add(file);
                else if (files[known].Bytes == null) files[known] = file;
                return string.Format(CultureInfo.InvariantCulture, "kn-file:{0}.{1}.{2}x{3}", named.Hash, named.Extension, named.Width, named.Height);
            });
            foreach (string tip in note.Descendants().SelectMany(Tips))
                if (Attachments.TryParseMarker(tip, out var kind, out string hash) && !files.Any(f => f.Payload == kind && f.Hash == hash))
                    files.Add(new NoteFile(hash, kind, null));
            return ([.. Encoding.UTF8.GetBytes(Header), .. text], files);
        }

        private static IEnumerable<string> Tips(NoteNode node) =>
            node.Properties.Concat(node.Raw is { } raw ? [raw] : []).SelectMany(p => p.Element.DescendantsAndSelf().Attributes("ToolTip")).Select(a => a.Value)
                .Concat(node["ToolTip"] is { } own ? [own] : []);

        /// <summary>The note as it is stored, made of its text and the pictures <paramref name="find"/> has. In the place of
        /// any other stands a gray one. Text that is damaged throws InvalidDataException.</summary>
        internal static byte[] PutBack(byte[] text, Func<string, byte[]?> find)
        {
            byte[] header = Encoding.UTF8.GetBytes(Header);
            if (text.Length < header.Length || !text.Take(header.Length).SequenceEqual(header)) return text;
            var pictures = new Dictionary<string, NotePicture>(StringComparer.Ordinal);
            return NotePackage.Write(NotePackage.ReadText([.. text.Skip(header.Length)], address =>
            {
                if (pictures.TryGetValue(address, out var picture)) return picture;
                if (Address.Match(address) is not { Success: true } m) return null;
                string hash = m.Groups[1].Value, extension = m.Groups[2].Value;
                return pictures[address] = find(hash) is { } file && Attachments.HashOf(file) == hash ? new NotePicture(file, extension)
                    : new NotePicture(new MissingPicture(hash, extension, Whole(m.Groups[3]), Whole(m.Groups[4])).Draw(), "png");
            }));
        }

        private static int Whole(Group digits) => int.Parse(digits.Value, CultureInfo.InvariantCulture);
    }
}
