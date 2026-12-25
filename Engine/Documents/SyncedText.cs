using System.Globalization;
using System.Text;
using KillerFamily.Sync;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Documents
{
    /// <summary>
    /// A note's title and text as one value for sync, because somebody typed both, and two texts of a note both have to
    /// stay with the title they had. The pictures, drawings and recordings are only named in it (NoteParts).
    /// </summary>
    internal sealed record SyncedText(string Title, int Format, string Modified, byte[] Text)
    {
        /// <summary>A longer text goes as a file. An item keeps the text of every device that changed the note at the same time, and
        /// has to stay below <see cref="SyncItem.MostBytes"/>: six of these fit, and of the core's own most only three.</summary>
        internal const int MostInItem = 128 * 1024;

        /// <summary>The value for a stored note, and every file it needs.</summary>
        internal static (byte[] Bytes, PartValue Value, IReadOnlyList<NoteFile> Files) Of(string title, int format, string modified, byte[]? content)
        {
            var (text, files) = NoteParts.TakeOut(content ?? []);
            var to = new MemoryStream();
            to.Number(format);
            to.Text(modified);
            to.Text(title);
            to.Bytes(text);
            byte[] bytes = to.ToArray();
            var named = files.Select(f => new SyncFile(Hash(f.Hash)));
            byte[] same = Same(title, format, content);
            return (bytes, bytes.Length <= MostInItem ? PartValue.Of(bytes, same, named) : PartValue.File(new SyncFile(Hash(Attachments.HashOf(bytes))), same, named), files);
        }

        /// <summary>Equal for two notes with the same title and text, also when two systems stored them in other bytes. The
        /// time is left out: the same text typed twice is no conflict.</summary>
        private static byte[] Same(string title, int format, byte[]? content) => Hash(Attachments.HashOf(Encoding.UTF8.GetBytes(
            format.ToString(CultureInfo.InvariantCulture) + "\n" + NoteForm.HashOf(content, format == NoteRecord.FormatMarkdown) + "\n" + title)));

        /// <summary>Reads what <see cref="Of"/> wrote, or null when this version cannot read it.</summary>
        internal static SyncedText? Read(byte[] bytes)
        {
            try
            {
                var from = new SyncReader(bytes);
                long format = from.Number();
                var read = new SyncedText(Modified: from.Text(), Title: from.Text(), Format: format <= 1 ? (int)format : -1, Text: from.Bytes());
                if (read.Format < 0 || from.Left > 0) return null;
                NoteParts.PutBack(read.Text, _ => null);
                return read;
            }
            catch (Exception ex) when (ex is SyncFormatException or InvalidDataException) { return null; }
        }

        internal static byte[] Hash(string hex) => SyncBytes.FromHex(hex) ?? throw new ArgumentException("A hash has 64 hex characters.");
    }
}
