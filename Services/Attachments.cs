using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace KillerNotes.Services
{
    internal enum AttachmentKind { Sketch = 1, Recording = 2 }

    /// <summary>One stored payload: a sketch's editable drawing or a recording's audio.</summary>
    internal sealed class Attachment(AttachmentKind kind, byte[] payload, int durationMs = 0)
    {
        public AttachmentKind Kind { get; } = kind;
        public byte[] Payload { get; } = payload;
        public int DurationMs { get; } = durationMs;
        public string Hash { get; } = Attachments.HashOf(payload);

        /// <summary>What a recording says, or null while nobody has had it transcribed. Set through
        /// NoteStore.KeepTranscript, which also stores it.</summary>
        public string? Transcript { get; set; }

        /// <summary>Nobody has transcribed it yet, or not to its end.</summary>
        public bool NeedsWords => Kind == AttachmentKind.Recording && (Transcript == null || LongSpeech.IsCut(Transcript));
    }

    /// <summary>
    /// How a note's document points at its sketches and recordings.
    ///
    /// The rich-note format (a XamlPackage) strips Tag, Name, Uid and automation properties from
    /// embedded elements and drops any element that is not an Image, so the one thing that
    /// reliably survives a save, a reload, a history version and a clipboard copy is an Image's
    /// ToolTip string. Each sketch, and each recording (stored as a picture of its chip), is an
    /// Image whose ToolTip is a marker naming its payload by SHA-256: "kn-sk:&lt;hash&gt;" or
    /// "kn-rec:&lt;hash&gt;". Naming by content means a history version, a pasted copy or a shared
    /// note always finds exactly the payload it was saved with, and two copies of one sketch share
    /// a single stored payload.
    ///
    /// NoteStore reads markers straight out of stored packages (MarkersIn) to keep its reference
    /// lists, so payload cleanup never depends on the editor.
    /// </summary>
    internal static class Attachments
    {
        private const string SketchPrefix = "kn-sk:", RecordingPrefix = "kn-rec:";

        internal static string HashOf(byte[] payload)
        {
            using var sha = SHA256.Create();
            var hash = sha.ComputeHash(payload);
            var sb = new StringBuilder(hash.Length * 2);
            foreach (byte b in hash) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        internal static string Marker(AttachmentKind kind, string hash) =>
            (kind == AttachmentKind.Recording ? RecordingPrefix : SketchPrefix) + hash;

        internal static bool TryParseMarker(object? value, out AttachmentKind kind, out string hash)
        {
            kind = AttachmentKind.Sketch;
            hash = "";
            if (value is not string s) return false;
            if (s.StartsWith(SketchPrefix, StringComparison.Ordinal)) { kind = AttachmentKind.Sketch; hash = s.Substring(SketchPrefix.Length); }
            else if (s.StartsWith(RecordingPrefix, StringComparison.Ordinal)) { kind = AttachmentKind.Recording; hash = s.Substring(RecordingPrefix.Length); }
            else return false;
            return IsHash(hash);
        }

        private static bool IsHash(string s)
        {
            if (s.Length != 64) return false;
            foreach (char c in s)
                if (!(c is >= '0' and <= '9' or >= 'a' and <= 'f')) return false;
            return true;
        }

        private static readonly Regex MarkerAttribute =
            new("ToolTip=\"kn-(?:sk|rec):([0-9a-f]{64})\"", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));

        /// <summary>Every payload hash a stored rich note points at. Empty for markdown text,
        /// an empty body or anything that is not a XamlPackage.</summary>
        /// <remarks>Never throws: a body that only looks like a package (a 1.3.0 raw-text markdown
        /// note starting "PK", or a damaged one) has no markers anyone could resolve, and this runs
        /// while a database opens, where an exception would lock the whole library.</remarks>
        internal static HashSet<string> MarkersIn(byte[]? content)
        {
            var found = new HashSet<string>(StringComparer.Ordinal);
            if (content == null || !PackageParts.IsPackage(content)) return found;
            try
            {
                foreach (string xaml in PackageParts.ReadXaml(content))
                    foreach (Match m in MarkerAttribute.Matches(xaml)) found.Add(m.Groups[1].Value);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or
                                             ArgumentException or InvalidOperationException or RegexMatchTimeoutException)
            {
                found.Clear();
            }
            return found;
        }

        /// <summary>A stored rich note with one marker swapped for another, without loading it
        /// into an editor. Null when the package does not contain the old marker.</summary>
        internal static byte[]? ReplaceMarker(byte[] content, string oldMarker, string newMarker)
        {
            string attribute = "ToolTip=\"" + oldMarker + "\"";
            bool replaced = false;
            byte[]? result = PackageParts.Rewrite(content, (name, part) =>
            {
                if (!PackageParts.IsXaml(name)) return null;
                using var reader = new StreamReader(new MemoryStream(part, writable: false));
                string xaml = reader.ReadToEnd();
                if (xaml.IndexOf(attribute, StringComparison.Ordinal) < 0) return null;
                replaced = true;
                return new UTF8Encoding(false).GetBytes(xaml.Replace(attribute, "ToolTip=\"" + newMarker + "\""));
            });
            return replaced ? result : null;
        }

        /// <summary>Payloads as one blob for the clipboard: count, then kind, duration, length
        /// and bytes for each.</summary>
        internal static byte[] Encode(IEnumerable<Attachment> attachments)
        {
            var list = new List<Attachment>(attachments);
            using var ms = new MemoryStream();
            using var w = new BinaryWriter(ms);
            w.Write(list.Count);
            foreach (var a in list)
            {
                w.Write((int)a.Kind);
                w.Write(a.DurationMs);
                w.Write(a.Payload.Length);
                w.Write(a.Payload);
            }
            // After the payloads, because a version without transcripts stops reading there.
            for (int i = 0; i < list.Count; i++)
                if (list[i].Transcript is { } words) { w.Write(i); w.Write(words); }
            w.Flush();
            return ms.ToArray();
        }

        /// <summary>Reverses Encode. Hashes are recomputed from the bytes, so a damaged or forged
        /// envelope can never claim a payload under someone else's name.</summary>
        internal static List<Attachment> Decode(byte[] blob)
        {
            var list = new List<Attachment>();
            using var r = new BinaryReader(new MemoryStream(blob, writable: false));
            int count = r.ReadInt32();
            if (count < 0 || count > 10_000) throw new InvalidDataException("attachment count");
            for (int i = 0; i < count; i++)
            {
                var kind = (AttachmentKind)r.ReadInt32();
                int duration = r.ReadInt32();
                int length = r.ReadInt32();
                if (kind is not (AttachmentKind.Sketch or AttachmentKind.Recording) || length < 0 || length > blob.Length)
                    throw new InvalidDataException("attachment entry");
                list.Add(new Attachment(kind, r.ReadBytes(length), duration));
            }
            while (r.BaseStream.Length - r.BaseStream.Position > sizeof(int))
            {
                int of = r.ReadInt32();
                if (of < 0 || of >= list.Count) throw new InvalidDataException("transcript entry");
                list[of].Transcript = r.ReadString();
            }
            return list;
        }

        /// <summary>MarkersIn as a JSON array, for the SQLite reference triggers (json_each).</summary>
        internal static string MarkersJson(byte[]? content)
        {
            var sb = new StringBuilder("[");
            foreach (string hash in MarkersIn(content))
            {
                if (sb.Length > 1) sb.Append(',');
                sb.Append('"').Append(hash).Append('"');
            }
            return sb.Append(']').ToString();
        }
    }
}
