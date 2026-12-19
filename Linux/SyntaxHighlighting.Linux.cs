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
    /// <summary>What a line came out as, and what it was read with. A line is an object that never changes, so this
    /// holds for as long as the line is in the note.</summary>
    private sealed record ReadLine(CodeLanguage LanguageBefore, bool CommentBefore, CodeLanguage Language, bool InComment);

    // Colors for a line this long take longer than a key may, so after an edit it keeps its old ones for a moment.
    private const int LongLine = 2000;
    private static readonly TimeSpan AtOnce = TimeSpan.FromMilliseconds(8);

    private readonly Dictionary<NoteNode, ReadLine> _linesRead = new(ReferenceEqualityComparer.Instance);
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
            if (_linesRead.Count > 0) Editor.Surface.Tint([.. Editor.Lines.Select(line => (line.Node, Array.Empty<NoteTint>()))]);
            _linesRead.Clear();
            return;
        }
        var was = _syntaxFlat;
        _syntaxFlat = [.. Editor.Lines.Select(line => line.Node)];
        var tints = new List<(NoteNode, NoteTint[])>();

        var inNote = new HashSet<NoteNode>(_syntaxFlat, ReferenceEqualityComparer.Instance);
        foreach (var gone in _linesRead.Keys.Where(line => !inNote.Contains(line)).ToList()) _linesRead.Remove(gone);
        bool isMarkdown = CurrentIsMarkdown || DocumentLooksMarkdown();
        var context = DocumentLanguage();
        bool inComment = false, isDone = true;
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < _syntaxFlat.Count; i++)
        {
            var line = _syntaxFlat[i];
            // In markdown the fences above a line decide its language, and reading those is quick.
            if (!isMarkdown && _linesRead.TryGetValue(line, out var read) && read.LanguageBefore == context && read.CommentBefore == inComment)
            {
                (context, inComment) = (read.Language, read.InComment);
                continue;
            }
            string text = ParagraphCodeText(line).TrimEnd('\r', '\n');
            if (clock.Elapsed > AtOnce || (isEdit && text.Length > LongLine))
            {
                // The line that was here before the edit stands in the same place, counted from the start or the end.
                foreach (int place in new[] { i, was.Count - (_syntaxFlat.Count - i) })
                    if (place >= 0 && place < was.Count && Editor.Surface.TintsOf(line).Count == 0 && Editor.Surface.TintsOf(was[place]) is { Count: > 0 } old && !inNote.Contains(was[place]))
                    { tints.Add((line, NoteTint.Moved(old, ParagraphCodeText(was[place]), ParagraphCodeText(line)))); break; }
                isDone = false;
                break;
            }
            var (languageBefore, commentBefore) = (context, inComment);
            List<(int Start, int Length, Color Color)> tokens = [];
            if (isMarkdown) FenceLanguageAt(i);
            if (text.Length <= MaxHighlightChars && !string.IsNullOrWhiteSpace(text))
                tokens = isMarkdown ? CollectMarkdownTokens(_fenceParts[i], ref context, ref inComment) : CollectMixedSyntaxTokens(text, ref context, ref inComment);
            _linesRead[line] = new(languageBefore, commentBefore, context, inComment);
            tints.Add((line, [.. tokens.OrderBy(t => t.Start).Select(t => new NoteTint(t.Start, t.Length, new ImmutableSolidColorBrush(t.Color)))]));
        }
        Editor.Surface.Tint(tints);
        if (isDone) return;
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
