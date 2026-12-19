// Syntax colors over the open note, by the language rules of Shell/SyntaxHighlighting.cs. The surface draws them over
// the text (NoteSurface.Tint), so they are never in the note and a save has nothing to strip.
using System.Diagnostics;
using System.Text;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using KillerNotes.Documents;
using KillerNotes.Surface;

namespace KillerNotes.Shell;

public partial class MainWindow
{
    /// <summary>Reads the lines of a note for their colors, as many at a time as there is time for. A line is an object
    /// that never changes, so what it came out as holds for as long as it is in the note and follows the same lines.</summary>
    internal sealed class LineColors
    {
        private sealed record ReadLine(CodeLanguage LanguageBefore, bool CommentBefore, (int Start, string? Language)[]? Fences, CodeLanguage Language, bool InComment);

        private readonly Dictionary<NoteNode, ReadLine> _read = new(ReferenceEqualityComparer.Instance);

        internal bool IsEmpty => _read.Count == 0;
        internal void Clear() => _read.Clear();

        internal void Keep(HashSet<NoteNode> inNote)
        {
            foreach (var gone in _read.Keys.Where(line => !inNote.Contains(line)).ToList()) _read.Remove(gone);
        }

        /// <summary>Adds the colors of every line that needs new ones. Returns the line it got to before isOut said
        /// to stop, or the number of lines.</summary>
        /// <param name="fences">The parts of a line by the Markdown code fences above it, or null when the note is not Markdown.</param>
        /// <param name="context">The language of the note as a whole, for its first lines.</param>
        internal int Read(IReadOnlyList<NoteNode> lines, Func<int, List<(int Start, string Text, string? Language)>>? fences, CodeLanguage context,
            Func<string, bool> isOut, List<(NoteNode, NoteTint[])> tints)
        {
            bool inComment = false;
            for (int i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                // In markdown the fences above a line decide its language, and reading those is quick.
                var parts = fences?.Invoke(i);
                (int, string?)[]? fenced = parts == null ? null : [.. parts.Select(p => (p.Start, p.Language))];
                if (_read.TryGetValue(line, out var read) && read.LanguageBefore == context && read.CommentBefore == inComment
                    && (fenced == null ? read.Fences == null : read.Fences != null && fenced.SequenceEqual(read.Fences)))
                {
                    (context, inComment) = (read.Language, read.InComment);
                    continue;
                }
                string text = ParagraphCodeText(line).TrimEnd('\r', '\n');
                if (isOut(text)) return i;
                var (languageBefore, commentBefore) = (context, inComment);
                List<(int Start, int Length, Color Color)> tokens = [];
                if (text.Length <= MaxHighlightChars && !string.IsNullOrWhiteSpace(text))
                    tokens = parts != null ? CollectMarkdownTokens(parts, ref context, ref inComment) : CollectMixedSyntaxTokens(text, ref context, ref inComment);
                _read[line] = new(languageBefore, commentBefore, fenced, context, inComment);
                tints.Add((line, [.. tokens.OrderBy(t => t.Start).Select(t => new NoteTint(t.Start, t.Length, new ImmutableSolidColorBrush(t.Color)))]));
            }
            return lines.Count;
        }
    }

    // Colors for a line this long take longer than a key may, so after an edit it keeps its old ones for a moment.
    private const int LongLine = 2000;
    private static readonly TimeSpan AtOnce = TimeSpan.FromMilliseconds(8);

    private readonly LineColors _linesRead = new();
    private DispatcherTimer? _syntaxTimer;

    /// <summary>The note, its colors or the theme changed.</summary>
    private void QueueSyntaxHighlighting()
    {
        _syntaxDocVersion++;
        ApplySyntaxHighlighting();
    }

    private void InitSyntaxHighlighting()
    {
        Services.ThemeManager.ThemeChanged += () => _linesRead.Clear();   // the window queues a new pass itself
        Editor.Opened += (_, _) => _linesRead.Clear();
    }

    /// <summary>Colors the lines that need it, for as long as a frame allows, and goes on after the next one.</summary>
    private void ApplySyntaxHighlighting(bool isEdit = true)
    {
        _syntaxTimer?.Stop();
        if (!_syntaxHighlight)
        {
            if (!_linesRead.IsEmpty) Editor.Surface.Tint([.. Editor.Lines.Select(line => (line.Node, Array.Empty<NoteTint>()))]);
            _linesRead.Clear();
            return;
        }
        var was = _syntaxFlat;
        _syntaxFlat = [.. Editor.Lines.Select(line => line.Node)];
        var tints = new List<(NoteNode, NoteTint[])>();

        var inNote = new HashSet<NoteNode>(_syntaxFlat, ReferenceEqualityComparer.Instance);
        _linesRead.Keep(inNote);
        bool isMarkdown = CurrentIsMarkdown || DocumentLooksMarkdown();
        var clock = Stopwatch.StartNew();
        int at = _linesRead.Read(_syntaxFlat, isMarkdown ? i => { FenceLanguageAt(i); return _fenceParts[i]; } : null, DocumentLanguage(),
            text => clock.Elapsed > AtOnce || (isEdit && text.Length > LongLine), tints);
        if (at < _syntaxFlat.Count)
        {
            var line = _syntaxFlat[at];
            // The line that was here before the edit stands in the same place, counted from the start or the end.
            foreach (int place in new[] { at, was.Count - (_syntaxFlat.Count - at) })
                if (place >= 0 && place < was.Count && Editor.Surface.TintsOf(line).Count == 0 && Editor.Surface.TintsOf(was[place]) is { Count: > 0 } old && !inNote.Contains(was[place]))
                { tints.Add((line, NoteTint.Moved(old, ParagraphCodeText(was[place]), ParagraphCodeText(line)))); break; }
        }
        Editor.Surface.Tint(tints);
        if (at == _syntaxFlat.Count) return;
        _syntaxTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(30), DispatcherPriority.Background, (_, _) => ApplySyntaxHighlighting(isEdit: false));
        _syntaxTimer.Interval = TimeSpan.FromMilliseconds(isEdit && clock.Elapsed <= AtOnce ? 350 : 15);
        _syntaxTimer.Start();
    }

    /// <summary>A line's text with one character for each position, as the surface counts them.</summary>
    private static string ParagraphCodeText(NoteNode line)
    {
        var text = new StringBuilder();
        void Walk(NoteNode node)
        {
            if (node.Kind == NodeKind.Run) text.Append(node.Text);
            else if (node.Kind == NodeKind.LineBreak) text.Append('\n');
            else if (node.Kind == NodeKind.Paragraph || NoteInlines.IsSpan(node.Kind)) foreach (var child in node.Children) Walk(child);
            else text.Append(NoteInlines.Object);
        }
        Walk(line);
        return text.ToString();
    }

    // Timing the coloring is a developer's tool of the Windows app (Shell/SyntaxAudit.cs).
    private static bool SyntaxAudit => false;
    private static void AuditTiming(string step, double milliseconds, int size) { }
}
