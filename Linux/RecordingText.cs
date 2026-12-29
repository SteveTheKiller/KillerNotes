using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using KillerNotes.Documents;

namespace KillerNotes.Services;

/// <summary>What a recording leaves in a file or a copy that can't play it: its length and what it says, in place of the
/// picture of the player that a note stores. The words are left out where the note has them already, as after
/// "Print to note".</summary>
/// <param name="stored">A recording by its hash, or null when it isn't there.</param>
/// <param name="length">"Recording, {0}" in the app's language.</param>
/// <param name="notTranscribed">"Recording, {0}, not transcribed" in the app's language.</param>
internal sealed class RecordingText(Func<string, Attachment?> stored, string length, string notTranscribed)
{
    /// <summary>The recordings in a note as it is stored, each once.</summary>
    internal static List<Attachment> In(byte[]? package, Func<string, Attachment?> stored) =>
        [.. Attachments.MarkersIn(package).Select(stored).OfType<Attachment>().Where(a => a.Kind == AttachmentKind.Recording)];

    /// <summary>The same lookup, which also knows what was just transcribed. A notepad that can only be read doesn't
    /// keep that.</summary>
    internal static Func<string, Attachment?> Knowing(List<Attachment> transcribed, Func<string, Attachment?> stored) =>
        hash => stored(hash) is { Transcript: not null } found ? found : transcribed.Find(a => a.Hash == hash) ?? stored(hash);

    /// <summary>The note with words where its recordings were.</summary>
    internal NoteNode InPlaceOf(NoteNode note) => With(note, NoteText.Of(note), isBelow: false);

    /// <summary>The note with its recordings, and what each says under it.</summary>
    internal NoteNode Below(NoteNode note) => With(note, NoteText.Of(note), isBelow: true);

    private NoteNode With(NoteNode parent, string text, bool isBelow)
    {
        var made = new List<NoteNode>();
        for (int i = 0; i < parent.Children.Count; i++)
        {
            var child = parent.Children[i];
            if (HashOf(child) is not { } hash)
            {
                made.Add(child.Children.Count == 0 ? child : With(child, text, isBelow));
                continue;
            }
            if (isBelow) made.Add(child);
            var lines = Lines(stored(hash), text, isBelow);
            if (lines.Count == 0) continue;
            var words = lines.SelectMany(line => new[] { NoteNode.Create(NodeKind.LineBreak), NoteNode.Run(line) }).Skip(1);
            if (child.Kind == NodeKind.BlockUIContainer) { made.Add(NoteNode.Paragraph([.. words])); continue; }
            // Lines of their own, also in the middle of a sentence.
            if (made.Any(HasContent) && made.Last().Kind != NodeKind.LineBreak) made.Add(NoteNode.Create(NodeKind.LineBreak));
            made.AddRange(words);
            if (parent.Children.Skip(i + 1).FirstOrDefault(HasContent) is { Kind: not NodeKind.LineBreak }) made.Add(NoteNode.Create(NodeKind.LineBreak));
        }
        return made.SequenceEqual(parent.Children) ? parent : parent.WithChildren(made);
    }

    private static bool HasContent(NoteNode inline) => inline.Kind != NodeKind.Run || inline.Text.Length > 0;

    private static string? HashOf(NoteNode node) =>
        node.Kind is NodeKind.BlockUIContainer or NodeKind.InlineUIContainer or NodeKind.Image && TextLook.PictureIn(node) is { } picture
        && Attachments.TryParseMarker(picture["ToolTip"], out var kind, out string hash) && kind == AttachmentKind.Recording ? hash : null;

    private List<string> Lines(Attachment? recording, string text, bool isBelow)
    {
        string time = DurationText.Format(recording?.DurationMs ?? 0);
        var lines = new List<string>();
        if (recording?.Transcript is not { Length: > 0 } words)
        {
            if (!isBelow) lines.Add(string.Format(recording == null ? length : notTranscribed, time));
            return lines;
        }
        if (!isBelow) lines.Add(string.Format(length, time));
        if (!Has(text, words)) lines.AddRange(words.Split('\n').Select(line => line.TrimEnd('\r')));
        return lines;
    }

    /// <summary>Whether a text has the words already, give or take some that were corrected. Three in a row are compared,
    /// because a long note has most single words of anything.</summary>
    internal static bool Has(string text, string words)
    {
        string[] said = WordsOf(words), there = WordsOf(text);
        if (said.Length == 0) return true;
        if (said.Length < 3) return (" " + string.Join(" ", there) + " ").Contains(" " + string.Join(" ", said) + " ");
        var known = new HashSet<string>(Threes(there), StringComparer.Ordinal);
        var threes = Threes(said).ToList();
        return threes.Count(known.Contains) >= 0.7 * threes.Count;
    }

    private static IEnumerable<string> Threes(string[] words) => Enumerable.Range(0, Math.Max(0, words.Length - 2)).Select(i => $"{words[i]} {words[i + 1]} {words[i + 2]}");

    // Chinese and Japanese put no spaces between words, so there each sign is one.
    private static string[] WordsOf(string text)
    {
        var words = new StringBuilder();
        foreach (char c in text)
            if (c is >= '\u3040' and <= '\u30FF' or >= '\u3400' and <= '\u9FFF') words.Append(' ').Append(c).Append(' ');
            else words.Append(char.IsLetterOrDigit(c) || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.NonSpacingMark
                or System.Globalization.UnicodeCategory.SpacingCombiningMark ? char.ToLowerInvariant(c) : ' ');
        return words.ToString().Split([' '], StringSplitOptions.RemoveEmptyEntries);
    }
}
