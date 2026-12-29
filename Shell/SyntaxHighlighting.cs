using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
#if !NET48
using Paragraph = KillerNotes.Documents.NoteNode;   // Linux\SyntaxHighlighting.Linux.cs colors the engine's lines; the language rules here are shared
#endif

namespace KillerNotes.Shell
{
    // Whole-note, mixed-language syntax highlighting. Detection is local to each logical line so a
    // runbook can hold prose, PowerShell, HTML and JSON without choosing one language for the
    // document. Highlight spans are transient and removed before serialization.
    //
    // Purely local detection is not enough on its own, and both exceptions exist because it
    // produced a patchwork (2026-08-25):
    //   - a note that is markdown THROUGHOUT is treated as markdown throughout
    //     (DocumentLooksMarkdown), or its prose lines detect as nothing and a "- key: value"
    //     line detects as YAML;
    //   - context carries between paragraphs, seeded at the top of the document by
    //     DocumentLanguage() and carrying an open block comment via _syntaxSeen.OpenComment,
    //     or a file that OPENS with a comment block gets no color until its first line of
    //     recognizable code.
    public partial class MainWindow
    {
        private const string SyntaxTag = "KillerNotes.SyntaxHighlight";

        // ── Token colors ────────────────────────────────────────────────────────
        //
        // These were the VS Code Dark+ hexes, written straight into the Add() calls. That is a
        // palette designed for ONE background - a near-black editor - and on a white page it
        // falls apart: the pale green number color (#B5CEA8) and the muted comment green
        // (#6A9955) both land around 1.8:1 against white, which is not readable text, it is a
        // watermark. 98SE and Light are white-paged, so they were the worst hit, but every light
        // accent had the same problem. (2026-08-07)
        //
        // Each role resolves through the theme dictionary and falls back to the Dark+ value, so a
        // theme that says nothing looks exactly as it did. A theme with a light page states the
        // seven keys and gets a palette built for its own background.
        private static Color Syn(string key, byte r, byte g, byte b)
        {
            if (Application.Current?.TryFindResource(key) is SolidColorBrush sb) return sb.Color;
            return Color.FromRgb(r, g, b);
        }

        private static Color SynComment  => Syn("Syn_Comment",  106, 153,  85);
        private static Color SynString   => Syn("Syn_String",   206, 145, 120);
        private static Color SynNumber   => Syn("Syn_Number",   181, 206, 168);
        private static Color SynVariable => Syn("Syn_Variable", 156, 220, 254);
        private static Color SynType     => Syn("Syn_Type",      78, 201, 176);
        private static Color SynOperator => Syn("Syn_Operator", 197, 134, 192);
        private static Color SynKeyword  => Syn("Syn_Keyword",   86, 156, 214);

        /// <summary>The seven colors a syntax pass can paint, resolved for the ACTIVE theme.
        /// SaveCurrentNote hands these to SyntaxStrip so the stored copy carries none of them,
        /// which is what lets the live document keep its paint across a save.</summary>
        private static IReadOnlyCollection<Color> SyntaxPalette() =>
        [
            SynComment, SynString, SynNumber, SynVariable, SynType, SynOperator, SynKeyword,
        ];
        private bool _syntaxHighlight;
#if NET48
        private bool _applyingSyntax;
        // The paragraphs currently carrying token colors. Restoring one CLEARS its local
        // foregrounds (RestoreParagraphForeground) - never re-applies a captured brush. The old
        // code saved paragraph.Foreground and painted it back, which baked the PREVIOUS theme's
        // color in as an unthemed local value: switch a dark theme to 98SE and the restored
        // text was white on the white page, so 98SE showed white syntax highlighting
        // (2026-08-08).
        private readonly HashSet<Paragraph> _syntaxColored = [];
        // The text each paragraph was last highlighted FOR, the language it resolved to (its
        // own detection or the contagion context - the Lang half seeds the next pass's context
        // mid-document), and the DOCUMENT VERSION it was validated at. The version is the
        // whole scroll-performance story: text can only change on a real edit (the syntax
        // writes are _applyingSyntax-guarded out of TextChanged), so between edits a painted
        // paragraph is skipped on a LONG COMPARE - no TextRange.Text materialisation, no
        // string allocation, nothing. Reading every visible paragraph's text once per scroll
        // FRAME was the sluggishness; scrolling has to feel instant (2026-08-08).
        // OpenComment: a block comment was still open at the END of this paragraph. Carried
        // paragraph to paragraph the way a real editor carries per-line lexer state, because a
        // <# ... #> help header spans a dozen paragraphs and the comment regex only ever sees
        // one of them at a time.
        private readonly Dictionary<Paragraph, (string Text, CodeLanguage Lang, long Version, bool OpenComment, CodeLanguage InputLang, bool InputComment)> _syntaxSeen = [];
#endif
        // Bumped on every edit path (QueueSyntaxHighlighting); a pass revalidates a paragraph
        // by text compare only when its stored version is stale, then re-stamps it.
        private long _syntaxDocVersion;
        // Cached flat paragraph list, rebuilt only after edits (the gutter's _gutterBlocksDirty
        // pattern): scroll passes run once per FRAME, and re-walking a 6000-block document per
        // frame is allocation churn for nothing when the structure has not changed.
        private List<Paragraph> _syntaxFlat = [];
#if NET48
        private readonly Dictionary<Paragraph, int> _syntaxFlatIndex = [];
        private bool _syntaxFlatDirty = true;
        private bool _syntaxRepaintQueued;
        private bool _syntaxPainted;   // this note has been colored since it was opened
        private const string SyntaxStale = "\0";   // no paragraph's text, so the next pass looks at its colors again
#endif
        private long _fenceVersion = -1;
        private KillerNotes.Services.MarkdownFence _fenceReader = new();
        private readonly List<CodeLanguage?> _fenceLanguages = [];
        private readonly List<List<(int Start, string Text, string? Language)>> _fenceParts = [];

        private CodeLanguage? FenceLanguageAt(int index)
        {
            if (_fenceVersion != _syntaxDocVersion)
            {
                _fenceVersion = _syntaxDocVersion;
                _fenceReader = new KillerNotes.Services.MarkdownFence();
                _fenceLanguages.Clear();
                _fenceParts.Clear();
            }
            while (_fenceLanguages.Count <= index)
            {
                string text = ParagraphCodeText(_syntaxFlat[_fenceLanguages.Count]).TrimEnd('\r', '\n');
                var parts = _fenceReader.ReadParagraph(text);
                _fenceParts.Add(parts);
                string? name = parts[^1].Language;
                _fenceLanguages.Add(name == null ? null : Enum.TryParse(name, out CodeLanguage language) ? language : CodeLanguage.Plain);
            }
            return _fenceLanguages[index];
        }
        // Never tokenise a pathological paragraph. net48's regex engine matches recursively on
        // the thread stack, and one enormous paragraph (a whole script pasted as LineBreaks, a
        // minified blob) is how the paste crashed with a StackOverflowException. VS Code caps
        // per-line tokenisation the same way.
        private const int MaxHighlightChars = 20000;
        private static readonly TimeSpan SynRegexTimeout = TimeSpan.FromMilliseconds(250);
#if NET48
        private readonly DispatcherTimer _syntaxTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };

        private void InitSyntaxHighlighting()
        {
            _syntaxTimer.Tick += (_, _) => { _syntaxTimer.Stop(); ApplySyntaxHighlighting(); };
            // A theme switch changes the Syn_* palette, and the incremental skip would otherwise
            // keep every unchanged paragraph on the old colors.
            KillerNotes.Services.ThemeManager.ThemeChanged += () =>
            {
                _syntaxSeen.Clear();
                QueueSyntaxHighlighting();
            };
            // Passes are viewport-scoped, so scrolling into unpainted territory must fill in -
            // and it must fill in NOW, not on the 350ms edit debounce: the debounce restarts on
            // every scroll tick, so text sat uncolored for seconds after a scroll, which reads
            // as bad performance (2026-08-08). Per-frame coalesced, the
            // same shape as the gutter's QueueGutterRepaint; already-painted regions cost only
            // dictionary lookups.
            Editor.AddHandler(ScrollViewer.ScrollChangedEvent,
                new ScrollChangedEventHandler((_, _) => { if (_syntaxHighlight) RepaintSyntaxSoon(); }));
        }
#endif

        /// <summary>Applies the opening note's stored toggle. The state is per-note METADATA
        /// (notes.syntax), not something the document carries: it lived on FlowDocument.Tag
        /// until 1.3.0, and TextRange.Save with XamlPackage writes a Section of the content
        /// between ContentStart and ContentEnd, so the FlowDocument element - and its Tag -
        /// never reached the blob. Every note therefore reopened with highlighting off.</summary>
        private void LoadSyntaxHighlightState(bool on)
        {
            _syntaxHighlight = on;
#if NET48
            _syntaxPainted = false;
#endif
            SyncSyntaxButton();
            QueueSyntaxHighlighting();
        }

        private void SyntaxHighlight_Click(object sender, RoutedEventArgs e)
        {
            if (_currentId < 0) return;
            _syntaxHighlight = !_syntaxHighlight;
            SyncSyntaxButton();
            ApplySyntaxHighlighting();
            // Written straight through rather than left for the autosave: highlighting never
            // enters the content blob, so MarkDirty would be asking the save path to persist
            // something it does not carry. BOTH sidebar lists are updated for the reason
            // SaveCurrentNote spells out - ReconcileSidebar can leave _sidebarItems holding an
            // older instance than _notes, and a reopen would then read the stale one.
            Services.NoteStore.SetSyntaxHighlight(_currentId, _syntaxHighlight);
            foreach (var meta in new[] { _notes.FirstOrDefault(n => n.Id == _currentId),
                                         _sidebarItems.OfType<Models.Note>().FirstOrDefault(n => n.Id == _currentId) })
                meta?.SyntaxHighlight = _syntaxHighlight;
        }

        private void SyncSyntaxButton()
        {
        }

#if NET48
        private void QueueSyntaxHighlighting()
        {
            // Every caller of this path is an EDIT (or a toggle/note switch), so the document
            // structure may have changed and the cached flat list must rebuild - and every
            // cached paragraph needs revalidation (one text compare each, once).
            _syntaxFlatDirty = true;
            _syntaxDocVersion++;
            _syntaxTimer.Stop();
            if (_syntaxHighlight) _syntaxTimer.Start();
            else ClearSyntaxHighlighting();
        }

        /// <summary>Immediate repaint, coalesced to one per frame - the scroll path. Loaded
        /// priority runs after the frame's layout, so the rects read are current.</summary>
        private void RepaintSyntaxSoon()
        {
            if (_syntaxRepaintQueued) return;
            _syntaxRepaintQueued = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _syntaxRepaintQueued = false;
                ApplySyntaxHighlighting();
            }), DispatcherPriority.Loaded);
        }

        private void ClearSyntaxHighlighting()
        {
            // GUARDED and BATCHED. The un-coloring writes are document changes like any other:
            // unguarded, they fired Editor_TextChanged -> MarkDirty from INSIDE SaveCurrentNote's
            // pre-serialize clear (re-dirtying the note the save was about to mark clean), and
            // unbatched, every write was its own TextChanged + layout pass - thousands on a big
            // note (2026-08-08).
            bool was = _applyingSyntax;
            _applyingSyntax = true;
            var change = new SyntaxChange(Editor, offRecord: true);
            try
            {
                foreach (var colored in _syntaxColored.ToList())
                {
                    try { RestoreParagraphForeground(colored); }
                    catch (InvalidOperationException) { /* paragraph was removed by an edit/load */ }
                }
                _syntaxColored.Clear();
                _syntaxSeen.Clear();
                foreach (var paragraph in Paragraphs(Editor.Document.Blocks))
                {
                    paragraph.TextEffects = null;
                    foreach (var run in Runs(paragraph.Inlines)) run.TextEffects = null;
                }
            }
            finally
            {
                change.Dispose();
                _applyingSyntax = was;
            }
        }

        /// <summary>Undo and redo bring text back in the colors it had, which can be out of date. The next pass checks them
        /// again, and a note whose highlighting is off by now loses them.</summary>
        private void RecheckSyntaxColors()
        {
            if (_syntaxHighlight)
                foreach (var p in _syntaxSeen.Keys.ToList())
                {
                    var seen = _syntaxSeen[p];
                    seen.Text = SyntaxStale;
                    _syntaxSeen[p] = seen;
                }
            else if (_syntaxPainted)
            {
                bool was = _applyingSyntax;
                _applyingSyntax = true;
                try
                {
                    using var change = new SyntaxChange(Editor, offRecord: true);
                    foreach (var p in Paragraphs(Editor.Document.Blocks)) ClearSyntaxForegrounds(p);
                }
                finally { _applyingSyntax = was; }
            }
        }

        /// <summary>One change block for the painting that leaves no step of its own in the undo history. The colors join
        /// the edit they belong to, so Ctrl+Z takes back both, and Ctrl+Y brings back both. Coloring splits runs, and every
        /// step in the history counts on the runs being where it left them, so it can't simply go unrecorded.
        /// Off the record is only for an empty history and for colors that split nothing.</summary>
        private sealed class SyntaxChange : IDisposable
        {
            private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            private static readonly Type? Manager = typeof(TextElement).Assembly.GetType("MS.Internal.Documents.UndoManager");
            private static readonly MethodInfo? Of = Manager?.GetMethod("GetUndoManager", Members);
            private static readonly PropertyInfo? Enabled = Manager?.GetProperty("IsEnabled", Members);
            private static readonly PropertyInfo? Open = Manager?.GetProperty("OpenedUnit", Members);
            private static readonly MethodInfo? Last = Manager?.GetMethod("PeekUndoStack", Members);
            private static readonly MethodInfo? Reopen = Manager?.GetMethod("Reopen", Members);
            private static readonly MethodInfo? Close = Manager?.GetMethods(Members).FirstOrDefault(m =>
                m.Name == "Close" && m.GetParameters() is { Length: 2 } two && two[1].ParameterType.IsEnum && !two[0].ParameterType.IsEnum);

            private readonly RichTextBox _editor;
            private readonly object? _history;
            private readonly object? _step;
            private readonly bool _off;

            public SyntaxChange(RichTextBox editor, bool offRecord)
            {
                _editor = editor;
                if (Of != null && Enabled != null && Open != null && Last != null && Reopen != null && Close != null
                    && Of.Invoke(null, [editor]) is { } history && Enabled.GetValue(history) is true && Open.GetValue(history) == null)
                {
                    _history = history;
                    if (offRecord || !editor.CanUndo && !editor.CanRedo)
                    {
                        Enabled.SetValue(history, false);
                        _off = true;
                    }
                    else if (Last.Invoke(history, null) is { } step)
                    {
                        // A step WPF has locked can't take the colors. They get their own, as they always did.
                        try { Reopen.Invoke(history, [step]); _step = step; }
                        catch (TargetInvocationException) { }
                    }
                }
                editor.BeginChange();
            }

            public void Dispose()
            {
                try { _editor.EndChange(); }
                finally
                {
                    if (_off) Enabled!.SetValue(_history, true);
                    else if (_step != null) Close!.Invoke(_history, [_step, Enum.Parse(Close.GetParameters()[1].ParameterType, "Commit")]);
                }
            }
        }

        // INCREMENTAL and VIEWPORT-SCOPED, the same two rules as the LineNumbers rewrite. The
        // original cleared and re-tokenised the ENTIRE document on every pass - and a pass ran
        // 350ms after every keystroke AND inside every 2s autosave - so a pasted 960-line script
        // meant seconds of Not Responding per edit and a 20-second theme switch, and the regex
        // walk over pathological paragraphs could overflow the stack outright (2026-08-08).
        //   1. Only paragraphs in (or just around) the viewport are considered; scrolling queues
        //      a fill-in pass for territory not yet painted.
        //   2. A paragraph whose text matches what it was last painted for is skipped whole -
        //      no clear, no detection, no tokens. Only CHANGED paragraphs pay anything.
        //   3. All writes ride ONE BeginChange block: one TextChanged, one layout pass.
        private void ApplySyntaxHighlighting()
        {
            if (_applyingSyntax) return;
            var passWatch = SyntaxAudit ? Stopwatch.StartNew() : null;
            _applyingSyntax = true;
            try
            {
                if (!_syntaxHighlight || _loadingNote)
                {
                    ClearSyntaxHighlighting();
                    return;
                }

                // The flat list, its index, and the cache PRUNE all ride the dirty flag: the
                // document's structure can only change on an edit, so a SCROLL pass reuses all
                // three untouched. Rebuilding them per frame was a full document walk plus a
                // thousand-entry set and two LINQ prunes of allocation churn, every frame of a
                // scroll, and the performance showed it (2026-08-08).
                if (_syntaxFlatDirty)
                {
                    _syntaxFlat = [.. Paragraphs(Editor.Document.Blocks)];
                    _syntaxFlatIndex.Clear();
                    for (int fi = 0; fi < _syntaxFlat.Count; fi++) _syntaxFlatIndex[_syntaxFlat[fi]] = fi;
                    // Prune cache entries whose paragraphs left the document, so a deleted-and-
                    // replaced paragraph cannot inherit a stale skip or stay marked colored.
                    var live = new HashSet<Paragraph>(_syntaxFlat);
                    foreach (var dead in _syntaxSeen.Keys.Where(p => !live.Contains(p)).ToList())
                        _syntaxSeen.Remove(dead);
                    _syntaxColored.RemoveWhere(p => !live.Contains(p));
                    _syntaxFlatDirty = false;
                }
                var flat = _syntaxFlat;
                if (flat.Count == 0) return;

                int first = FirstVisibleSyntaxIndex();
                double viewBottom = Editor.ActualHeight + 200;   // a margin below, so a small scroll is already painted
                // LAZY change block, and a per-pass paint budget. Opening BeginChange/EndChange
                // unconditionally made every scroll pass - even a pure-read one over painted
                // territory - end in a layout invalidation of a huge fragmented document, and a
                // flick into unpainted territory painted the whole runway in one frame; together
                // they starved input until the note stopped scrolling at all after a few
                // seconds (2026-08-08). A read-only pass now touches
                // no change machinery, and painting spreads across frames.
                SyntaxChange? change = null;
                bool canRedo = Editor.CanRedo;   // splitting a run now would cost the user the redo
                int paintBudget = 12;
                try
                {
                    int emptyStreak = 0;
                    int start = Math.Max(0, first - 2);
                    // Language CONTEXT for contagion. Most lines of a pasted code block carry no
                    // language tell of their own - "base.OnStartup(e);" is anonymous - so
                    // per-paragraph detection left whole blocks of real code uncolored
                    // (2026-08-08). An anonymous
                    // line that LOOKS like code inherits the language of the lines above it;
                    // blank lines carry the context through; a prose line breaks the block.
                    var context = CodeLanguage.Plain;
                    bool inComment = false;
                    if (start > 0 && _syntaxSeen.TryGetValue(flat[start - 1], out var seed))
                    {
                        context = seed.Lang;
                        inComment = seed.OpenComment;
                    }
                    // AT THE TOP OF THE DOCUMENT there is nothing above to inherit from, and the
                    // carry above is forward-only - so a file that OPENS with a comment block got
                    // nothing at all. A PowerShell script starting with an eleven line <# .SYNOPSIS
                    // #> header had its whole header, its #region and every standalone # line left
                    // uncolored, while the first comment sharing a line with real code came out
                    // right: one green comment, and the rest as if at random.
                    // Seeding with the note's own language gives the top of the file
                    // the same context the middle of it has always had.
                    //
                    // This is only SAFE because of the block-comment tracking below. Seeding alone
                    // would hand the prose inside <# ... #> to the keyword rules, and "for RMM
                    // compatibility" would light up "for". Do not do one without the other.
                    else if (start == 0)
                        context = DocumentLanguage();
                    for (int i = start; i < flat.Count; i++)
                    {
                        var p = flat[i];
                        Rect rect;
                        try { rect = p.ContentStart.GetCharacterRect(LogicalDirection.Forward); }
                        catch (InvalidOperationException) { break; }
                        if (rect.IsEmpty)
                        {
                            // Not laid out yet (big note still formatting in the background).
                            // Walking on would FORCE that formatting - the LineNumbers rule.
                            if (++emptyStreak >= 3) break;
                            continue;
                        }
                        emptyStreak = 0;
                        if (rect.Top > viewBottom) break;      // below the viewport: a later pass fills in
                        if (rect.Bottom < -200) continue;      // above it

                        // Version first, text second, tokens last. Same document version = no
                        // edit since this paragraph was validated, so its text CANNOT differ -
                        // skip on a long compare, no TextRange.Text materialisation. Reading
                        // every visible paragraph's text once per scroll FRAME was the string
                        // churn behind the sluggish scrolling. After an edit, one text compare
                        // revalidates and re-stamps.
                        bool had = _syntaxSeen.TryGetValue(p, out var prev);
                        if (had && prev.Version == _syntaxDocVersion)
                        {
                            context = prev.Lang;
                            inComment = prev.OpenComment;   // or scrolling back over a painted
                            continue;                        // help block loses the run's state
                        }
                        // ParagraphCodeText, NOT TextRange.Text. The two do not agree about what
                        // the paragraph contains, and every offset below is fed to ResolveOffsets,
                        // which walks pointer contexts. See the note on ParagraphCodeText.
                        string text = ParagraphCodeText(p).TrimEnd('\r', '\n');
                        bool markdown = CurrentIsMarkdown || DocumentLooksMarkdown();
                        if (markdown) FenceLanguageAt(i);
                        var inputLanguage = context;
                        bool inputComment = inComment;
                        if (had && prev.Text == text && !markdown && prev.InputLang == context && prev.InputComment == inComment)
                        {
                            _syntaxSeen[p] = (prev.Text, prev.Lang, _syntaxDocVersion, prev.OpenComment, inputLanguage, inputComment);
                            inComment = prev.OpenComment;
                            context = prev.Lang;
                            continue;
                        }

                        // Out of budget for this frame: queue a continuation and stop before
                        // touching this paragraph - it is untouched, so the next pass resumes
                        // here naturally.
                        if (paintBudget <= 0)
                        {
                            RepaintSyntaxSoon();
                            break;
                        }
                        paintBudget--;

                        // No tokens in two cases. A giant blob is the StackOverflow guard: it was never
                        // inspected, so it carries the block onward, including an open comment it cannot be
                        // known to have closed. A blank line inside a block carries both through as well,
                        // because a help header has blank lines in it.
                        List<(int Start, int Length, Color Color)> tokens =
                            text.Length > MaxHighlightChars || string.IsNullOrWhiteSpace(text) ? []
                            : markdown ? CollectMarkdownTokens(_fenceParts[i], ref context, ref inComment)
                            : CollectMixedSyntaxTokens(text, ref context, ref inComment);
                        _syntaxSeen[p] = (text, context, _syntaxDocVersion, inComment, inputLanguage, inputComment);

                        // Colors that are right already are not written again, so undo and redo keep both their
                        // text and the steps after it.
                        var wanted = WantedColors(tokens, text.Length);
                        if (ColorsMatch(p, wanted))
                        {
                            if (tokens.Count > 0) _syntaxColored.Add(p);
                            else _syntaxColored.Remove(p);
                            continue;
                        }
                        _syntaxPainted = true;
                        change ??= new SyntaxChange(Editor, offRecord: canRedo);
                        if (canRedo)
                        {
                            if (!RecolorRuns(p, wanted)) _syntaxSeen[p] = (SyntaxStale, context, _syntaxDocVersion, inComment, inputLanguage, inputComment);
                            _syntaxColored.Add(p);
                            continue;
                        }

                        // The paragraph changed: drop its local foregrounds first so stale token colors cannot
                        // linger where the tokens moved. One that was not colored before can still hold some, from
                        // a colored line joined to it, and those go without the colors the user chose.
                        try
                        {
                            if (_syntaxColored.Remove(p)) RestoreParagraphForeground(p);
                            else ClearSyntaxForegrounds(p);
                        }
                        catch (InvalidOperationException) { }
                        if (tokens.Count > 0)
                        {
                            _syntaxColored.Add(p);
                            PaintTokens(p, text, tokens, context);
                        }
                    }
                }
                finally { change?.Dispose(); }
            }
            finally
            {
                _applyingSyntax = false;
                if (passWatch != null) AuditTiming("pass", passWatch.Elapsed.TotalMilliseconds, _syntaxFlat.Count);
            }
        }

        /// <summary>Index in the flat paragraph list of the paragraph under the editor's top-left
        /// corner - a viewport-local query, no document walk. 0 when it cannot tell.
        ///
        /// Takes no list: it reads _syntaxFlatIndex, the cache built alongside that list. It used
        /// to take one and IndexOf into it, which was a per-frame reference scan.</summary>
        private int FirstVisibleSyntaxIndex()
        {
            try
            {
                var pos = Editor.GetPositionFromPoint(new Point(2, 2), true);
                if (pos?.Paragraph is Paragraph para
                    && _syntaxFlatIndex.TryGetValue(para, out int i))
                    return i;   // O(1) via the cached index - IndexOf was a per-frame reference scan
            }
            catch (InvalidOperationException) { }
            return 0;
        }
#endif

        internal enum CodeLanguage
        {
            Plain, PowerShell, Html, Xaml, Xml, Vue, Json, Yaml, Markdown,
            Sql, CSharp, Python, JavaScript, TypeScript, Css, Bash
        }

        // A markdown note is markdown on every line, so there is no detection for one
        // (Markdown.cs). Detection is per paragraph, and an ordinary prose line
        // between two headings carries no signal of its own - it came back Plain
        // and lost its list and emphasis markers while its neighbors kept theirs.
        private static List<(int Start, int Length, Color Color)> CollectMarkdownTokens(
            List<(int Start, string Text, string? Language)> parts, ref CodeLanguage context, ref bool inComment)
        {
            var tokens = new List<(int Start, int Length, Color Color)>();
            foreach (var part in parts)
            {
                CodeLanguage partLanguage = part.Language == null ? CodeLanguage.Markdown :
                    Enum.TryParse(part.Language, out CodeLanguage parsed) ? parsed : CodeLanguage.Plain;
                if (partLanguage == CodeLanguage.Markdown || partLanguage != context) inComment = false;
                bool comment = inComment;
                inComment = comment ? !ClosesBlockComment(part.Text, partLanguage) : OpensBlockComment(part.Text, partLanguage);
                context = partLanguage;
                foreach (var token in CollectSyntaxTokens(part.Text, partLanguage, comment))
                    tokens.Add((part.Start + token.Start, token.Length, token.Color));
            }
            return tokens;
        }

        // Pasting or Shift+Enter can put an entire runbook in one paragraph. Its LineBreaks
        // are language boundaries just like paragraphs: a YAML separator must not choose the
        // lexer for nearby PowerShell, and prose must not inherit tokens from a command.
        private static List<(int Start, int Length, Color Color)> CollectMixedSyntaxTokens(
            string text, ref CodeLanguage context, ref bool inComment)
        {
            var tokens = new List<(int Start, int Length, Color Color)>();
            int start = 0;
            while (start < text.Length)
            {
                int end = text.IndexOf('\n', start);
                if (end < 0) end = text.Length;
                string line = text[start..end].TrimEnd('\r');
                if (!string.IsNullOrWhiteSpace(line))
                {
                    bool comment = inComment;
                    if (comment) inComment = !ClosesBlockComment(line, context);
                    else
                    {
                        var language = DetectLanguage(line);
                        // "# text" detects as a markdown heading, but inside PowerShell, Python, Bash
                        // or YAML it is a comment and the code around it keeps its language.
                        if (language == CodeLanguage.Markdown && UsesHashComments(context) && line.TrimStart().StartsWith("#"))
                            language = context;
                        else if (language == CodeLanguage.Plain && context != CodeLanguage.Plain && LooksLikeCode(line))
                            language = context;
                        context = language;
                        inComment = OpensBlockComment(line, context);
                    }
                    foreach (var token in CollectSyntaxTokens(line, context, comment))
                        tokens.Add((start + token.Start, token.Length, token.Color));
                }
                start = end + 1;
            }
            return tokens;
        }

        private static CodeLanguage DetectLanguage(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return CodeLanguage.Plain;
            if (SafeIsMatch(s, @"^\s*<#")) return CodeLanguage.PowerShell;
            if (SafeIsMatch(s, @"<template\b|<script\b[^>]*\bsetup\b|<style\b[^>]*\bscoped\b|\bv-(?:if|for|bind|on|model)\b|(?:^|\s)[:@][\w-]+=", RegexOptions.IgnoreCase)) return CodeLanguage.Vue;
            if (SafeIsMatch(s, @"\bxmlns(?::\w+)?\s*=|\bx:Class\s*=|\bx:Key\s*=|\{(?:Binding|StaticResource|DynamicResource)\b|</?(?:Grid|StackPanel|DockPanel|ResourceDictionary|Window|UserControl)\b")) return CodeLanguage.Xaml;
            if (SafeIsMatch(s, @"<!DOCTYPE\s+html|</?(?:html|head|body|div|span|script|style|a|p|table|form|input|button|section|article)\b", RegexOptions.IgnoreCase)) return CodeLanguage.Html;
            if (SafeIsMatch(s, @"^\s*<\?xml\b|</?[A-Za-z_][\w.-]*(?::[\w.-]+)?(?:\s+[\w:.-]+\s*=|\s*/?>)", RegexOptions.IgnoreCase)) return CodeLanguage.Xml;
            if (SafeIsMatch(s, @"^\s*[\[{].*[:\]}]", RegexOptions.Singleline) && SafeIsMatch(s, @"""[^""]+""\s*:")) return CodeLanguage.Json;
            if (SafeIsMatch(s, @"^\s*(?:---|\.\.\.)\s*$|^\s*(?:-\s+)?[A-Za-z_][\w.-]*\s*:\s*(?:\S.*)?$", RegexOptions.Multiline)) return CodeLanguage.Yaml;
            if (SafeIsMatch(s, @"^\s*(?:#{1,6}\s+\S|```\w*\s*$|>\s+\S|\[[^\]]+\]\([^)]+\)|(?:[-*_]\s*){3,}$)|\*\*[^*\r\n]+\*\*|`[^`\r\n]+`", RegexOptions.Multiline)) return CodeLanguage.Markdown;
            // Bash before PowerShell: "export PATH=$HOME/bin" has a $NAME, which the PowerShell
            // rule below would claim, so a shell line in a mixed note came out as PowerShell.
            if (SafeIsMatch(s, @"^\s*(?:export|local|readonly)\s+[A-Za-z_]\w*=|^\s*(?:if|while)\s+\[\[?\s|^\s*(?:fi|esac|done)\s*$", RegexOptions.Multiline)) return CodeLanguage.Bash;
            // The verb list mirrors the PowerShell token pattern in HighlightParagraph - keep the
            // two in step. The short original missed real cmdlets outright: "Publish-Module -Path
            // ..." detected as nothing at all (2026-08-08).
            if (SafeIsMatch(s, @"\$[A-Za-z_][\w:]*|\b(?:Add|Approve|Assert|Backup|Block|Build|Checkpoint|Clear|Close|Compare|Complete|Compress|Confirm|Connect|ConvertFrom|ConvertTo|Convert|Copy|Debug|Deny|Deploy|Disable|Disconnect|Dismount|Edit|Enable|Enter|Exit|Expand|Export|Find|ForEach|Format|Get|Grant|Group|Hide|Import|Initialize|Install|Invoke|Join|Limit|Lock|Measure|Merge|Mount|Move|New|Open|Optimize|Out|Ping|Pop|Protect|Publish|Push|Read|Receive|Redo|Register|Remove|Rename|Repair|Request|Reset|Resize|Resolve|Restart|Restore|Resume|Revoke|Save|Search|Select|Send|Set|Show|Skip|Sort|Split|Start|Step|Stop|Submit|Suspend|Switch|Sync|Test|Trace|Unblock|Undo|Uninstall|Unlock|Unprotect|Unpublish|Unregister|Update|Use|Wait|Watch|Where|Write)-[A-Za-z]+\b", RegexOptions.IgnoreCase)) return CodeLanguage.PowerShell;
            if (SafeIsMatch(s, @"^\s*#!.*(?:bash|sh)\b|\b(?:fi|then|elif|done|export)\b|\$\{[^}]+\}")) return CodeLanguage.Bash;
            if (SafeIsMatch(s, @"\b(?:SELECT|INSERT|UPDATE|DELETE|CREATE|ALTER|DROP)\b.*\b(?:FROM|INTO|TABLE|SET|WHERE)\b", RegexOptions.IgnoreCase)) return CodeLanguage.Sql;
            // Method signatures and base/this calls included: real C# pasted line-by-line is
            // mostly lines like "protected override void OnStartup(StartupEventArgs e)", which
            // the original tells ("using ...;", "public class") never matched (2026-08-08).
            if (SafeIsMatch(s, @"\busing\s+[\w.]+;|\bnamespace\s+\w+|\bpublic\s+(?:class|static|void)\b|\bConsole\.WriteLine\b|\b(?:public|private|protected|internal)\s+(?:(?:static|override|virtual|sealed|async|abstract|readonly)\s+)*[\w<>\[\],.]+\s+\w+\s*\(|\bbase\.\w+\s*\(")) return CodeLanguage.CSharp;
            if (SafeIsMatch(s, @"^\s*(?:def|class|from|import)\s+\w+|\b(?:print|len|range)\s*\(", RegexOptions.Multiline)) return CodeLanguage.Python;
            if (SafeIsMatch(s, @"\b(?:interface|type|enum|namespace|implements|declare|readonly|keyof|unknown|never)\b|\b(?:const|let|function)\s+\w+\s*(?:<[^>]+>)?\s*(?:\([^)]*:[^)]*\)|:\s*[A-Za-z_$][\w.$<>\[\]| ]*)")) return CodeLanguage.TypeScript;
            if (SafeIsMatch(s, @"(?:^|\})\s*[.#]?[A-Za-z][\w.#:[\]>+~ -]*\s*\{|\b(?:color|display|margin|padding|background|font-size|grid-template|flex-direction)\s*:\s*[^;{}]+;?", RegexOptions.IgnoreCase)) return CodeLanguage.Css;
            if (SafeIsMatch(s, @"\b(?:const|let|var|function)\s+\w+|=>|console\.log\s*\(")) return CodeLanguage.JavaScript;
            return CodeLanguage.Plain;
        }

        // ── Block comments that span paragraphs ──────────────────────────────────────────
        //
        // The comment patterns below are matched against ONE paragraph's text, so a delimiter
        // pair split across paragraphs can never match: <#[\s\S]*?#> was written for PowerShell
        // help headers and only ever fired when the whole header sat in a single paragraph.
        // These two carry the run instead, the way per-line lexer state does in a real editor.
        //
        // Only the pairs that genuinely span lines are listed. // and # line comments end at the
        // newline and need nothing.
        private static (string Open, string Close) BlockCommentDelims(CodeLanguage language) => language switch
        {
            CodeLanguage.PowerShell => ("<#", "#>"),
            CodeLanguage.CSharp or CodeLanguage.JavaScript or CodeLanguage.TypeScript
                or CodeLanguage.Css or CodeLanguage.Sql => ("/*", "*/"),
            CodeLanguage.Html or CodeLanguage.Xaml or CodeLanguage.Xml
                or CodeLanguage.Vue or CodeLanguage.Markdown => ("<!--", "-->"),
            _ => ("", ""),
        };

        /// <summary>True when this paragraph leaves a block comment open at its end. Counts the
        /// LAST unmatched opener, so a line that opens and closes on itself does not.</summary>
        private static bool OpensBlockComment(string s, CodeLanguage language)
        {
            var (open, close) = BlockCommentDelims(language);
            if (open.Length == 0) return false;
            int i = 0;
            bool inside = false;
            while (i < s.Length)
            {
                int next = inside ? s.IndexOf(close, i, StringComparison.Ordinal)
                                  : s.IndexOf(open, i, StringComparison.Ordinal);
                if (next < 0) break;
                i = next + (inside ? close.Length : open.Length);
                inside = !inside;
            }
            return inside;
        }

        /// <summary>True when this paragraph closes the block comment that was already open.</summary>
        private static bool ClosesBlockComment(string s, CodeLanguage language)
        {
            var (_, close) = BlockCommentDelims(language);
            if (close.Length == 0) return true;   // unknown language: do not trap the rest of the note
            int at = s.IndexOf(close, StringComparison.Ordinal);
            if (at < 0) return false;
            // It closed. If it then RE-opens after the close and does not close again, the run
            // continues, so hand the tail back to the same test.
            return !OpensBlockComment(s[(at + close.Length)..], language);
        }

        /// <summary>The note's own language, for seeding the very top of the document where there
        /// is nothing above to inherit. Bounded: the highlight pass is viewport-scoped on purpose
        /// and must not walk a whole large note. First real answer wins - a script announces
        /// itself within a few lines.</summary>
        private long _docLangVersion = -1;   // long, to match _syntaxDocVersion
        private static bool UsesHashComments(CodeLanguage language) =>
            language is CodeLanguage.PowerShell or CodeLanguage.Python or CodeLanguage.Bash or CodeLanguage.Yaml;

        /// <summary>A language that marks a line as code. Markdown and YAML are left out: README
        /// prose detects as both, and neither should stop a pasted README reading as markdown.</summary>
        private static bool IsCodeLanguage(CodeLanguage language) =>
            language is not (CodeLanguage.Plain or CodeLanguage.Markdown or CodeLanguage.Yaml);

        private CodeLanguage _docLang = CodeLanguage.Plain;

        private CodeLanguage DocumentLanguage()
        {
            if (_docLangVersion == _syntaxDocVersion) return _docLang;
            _docLangVersion = _syntaxDocVersion;
            _docLang = CodeLanguage.Plain;
            int scanned = 0;
            foreach (var p in _syntaxFlat)
            {
                if (scanned++ >= MdScanParagraphs) break;
                string t = ParagraphCodeText(p).TrimEnd('\r', '\n');
                if (t.Length == 0 || t.Length > MaxHighlightChars) continue;
                var lang = DetectLanguage(t);
                // A "# comment" opening a script detects as a markdown heading; the code under it
                // decides the language, and markdown is only the answer when nothing else is found.
                if (lang == CodeLanguage.Markdown) { if (_docLang == CodeLanguage.Plain) _docLang = lang; continue; }
                if (lang != CodeLanguage.Plain) { _docLang = lang; break; }
            }
            return _docLang;
        }

#if NET48
        private void HighlightParagraph(Paragraph paragraph, string s, CodeLanguage language,
                                        bool wholeIsComment = false)
        {
            _syntaxColored.Add(paragraph);
            PaintTokens(paragraph, s, CollectSyntaxTokens(s, language, wholeIsComment), language);
        }
#endif

        private static List<(int Start, int Length, Color Color)> CollectSyntaxTokens(string s, CodeLanguage language, bool wholeIsComment)
        {
            var tokens = new List<(int Start, int Length, Color Color)>();
            if (string.IsNullOrEmpty(s) || language == CodeLanguage.Plain) return tokens;
            var tokenWatch = SyntaxAudit ? Stopwatch.StartNew() : null;
            if (wholeIsComment)
            {
                // Every character is inside a comment that opened earlier. One token, no rules -
                // this is what stops "for RMM compatibility" inside a .SYNOPSIS block from having
                // its "for" painted as a keyword.
                tokens.Add((0, s.Length, SynComment));
                if (tokenWatch != null) AuditTiming("tokenize", tokenWatch.Elapsed.TotalMilliseconds, s.Length);
                return tokens;
            }
            string comments = language switch
            {
                // PowerShell is split out for <# ... #> block comments, which comment-based help
                // uses for every .SYNOPSIS header. On the shared "#.*$" it highlighted only the
                // lines that literally began with #, so a help block came out striped.
                CodeLanguage.PowerShell => @"<#[\s\S]*?#>|#[^\n]*",
                CodeLanguage.Python or CodeLanguage.Yaml or CodeLanguage.Bash => @"#.*$",
                CodeLanguage.CSharp or CodeLanguage.JavaScript or CodeLanguage.TypeScript or CodeLanguage.Css => @"//.*$|/\*.*?\*/",
                CodeLanguage.Html or CodeLanguage.Xaml or CodeLanguage.Xml or CodeLanguage.Vue or CodeLanguage.Markdown => @"<!--.*?-->",
                CodeLanguage.Sql => @"--.*$|/\*.*?\*/",
                _ => ""
            };
            const string stringRule = @"(['""])(?:\\.|(?!\1).)*\1";
            if (comments.Length > 0 && language is CodeLanguage.Html or CodeLanguage.Xaml or CodeLanguage.Xml or CodeLanguage.Vue or CodeLanguage.Markdown)
            {
                // Markup text is prose, where a bare apostrophe or quote is ordinary, so the
                // comments claim their span first and a stray quote cannot open a string over one.
                Add(tokens, s, comments, SynComment, RegexOptions.Multiline | RegexOptions.Singleline);
                Add(tokens, s, stringRule, SynString);
            }
            else if (comments.Length > 0)
                AddCommentsAndStrings(tokens, s, comments, stringRule);
            else
                Add(tokens, s, stringRule, SynString);
            Add(tokens, s, @"(?<!\w)(?:\d+(?:\.\d+)?)(?!\w)", SynNumber);
            if (language == CodeLanguage.PowerShell)
            {
                Add(tokens, s, @"\$(?:true|false|null)\b", SynOperator, RegexOptions.IgnoreCase);
                Add(tokens, s, @"\$[A-Za-z_][\w:]*", SynVariable);
                // The FULL approved-verb set (Get-Verb), not a hand-picked subset. The old list of
                // 45 missed Expand, Compress, Rename, Split, Mount, Enter, Exit, Group, Repair,
                // Search, Grant, Revoke, Suspend, Resume, Initialize and more - every one of which
                // fell through to the parameter rule below, which painted the -Noun half as a
                // parameter and left the verb uncolored. ConvertFrom/ConvertTo precede Convert so
                // the longer names win the alternation.
                Add(tokens, s, @"\b(?:Add|Approve|Assert|Backup|Block|Build|Checkpoint|Clear|Close|Compare|Complete|Compress|Confirm|Connect|ConvertFrom|ConvertTo|Convert|Copy|Debug|Deny|Deploy|Disable|Disconnect|Dismount|Edit|Enable|Enter|Exit|Expand|Export|Find|ForEach|Format|Get|Grant|Group|Hide|Import|Initialize|Install|Invoke|Join|Limit|Lock|Measure|Merge|Mount|Move|New|Open|Optimize|Out|Ping|Pop|Protect|Publish|Push|Read|Receive|Redo|Register|Remove|Rename|Repair|Request|Reset|Resize|Resolve|Restart|Restore|Resume|Revoke|Save|Search|Select|Send|Set|Show|Skip|Sort|Split|Start|Step|Stop|Submit|Suspend|Switch|Sync|Test|Trace|Unblock|Undo|Uninstall|Unlock|Unprotect|Unpublish|Unregister|Update|Use|Wait|Watch|Where|Write)-[A-Za-z]+\b",
                    SynType, RegexOptions.IgnoreCase);
                // BEFORE the parameter rule: Add() keeps the FIRST match and skips overlaps, so an
                // operator rule placed after it can never fire. The symbolic-operator rule further
                // down did list -eq and friends, and had been dead code for exactly that reason -
                // every comparison and logical operator was coloring as a parameter.
                Add(tokens, s, @"(?<!\w)-(?:[ci]?(?:eq|ne|lt|gt|le|ge|notlike|notmatch|notcontains|notin|like|match|replace|contains|in)|isnot|is|as|and|or|xor|not|band|bor|bxor|bnot|shl|shr|join|split|f)\b",
                    SynOperator, RegexOptions.IgnoreCase);
                Add(tokens, s, @"(?<!\w)-[A-Za-z][\w-]*", SynVariable);
                Add(tokens, s, @"\[[A-Za-z_][\w.]*\]", SynType);
                Add(tokens, s, @"\b[A-Za-z_]\w*(?=\s*=)", SynVariable);
                // Symbols only. The -word operators moved above the parameter rule, where they can
                // actually match; listing them here again would be dead weight.
                Add(tokens, s, @"(?:\|\||&&|==|!=|[|=@{}()[\];])",
                    SynOperator, RegexOptions.IgnoreCase);
                Add(tokens, s, @"\b(?:gpupdate|gpresult|ping|ipconfig|nslookup|robocopy|netsh|winget|dotnet|git)\b",
                    SynType, RegexOptions.IgnoreCase);
            }
            string keywords = language switch
            {
                CodeLanguage.PowerShell => @"\b(?:function|param|if|else|elseif|foreach|for|while|switch|return|try|catch|finally|throw|class|filter|begin|process|end|in|break|continue|trap|data|dynamicparam)\b",
                CodeLanguage.Html => @"</?[A-Za-z][\w:-]*|\b(?:class|id|href|src|style|data-[\w-]+)(?=\s*=)",
                CodeLanguage.Xaml => @"</?[A-Za-z][\w:.-]*|\b(?:x:Class|x:Key|x:Name|xmlns(?::\w+)?|Grid\.(?:Row|Column)|RowDefinition|ColumnDefinition)(?=\s*=)?|\{(?:Binding|StaticResource|DynamicResource)\b",
                CodeLanguage.Xml => @"</?[A-Za-z_][\w:.-]*|\b[A-Za-z_][\w:.-]*(?=\s*=)|<\?xml|\?>",
                CodeLanguage.Vue => @"</?[A-Za-z][\w:.-]*|\b(?:template|script|style|setup|scoped|v-if|v-else|v-for|v-bind|v-on|v-model|defineProps|defineEmits|ref|computed)(?=\b|\s*=)|(?:^|\s)[:@][\w-]+(?=\s*=)",
                CodeLanguage.Json => @"\b(?:true|false|null)\b|""[^""]+""(?=\s*:)",
                CodeLanguage.Yaml => @"(?m)^\s*(?:-\s+)?[A-Za-z_][\w.-]*(?=\s*:)|\b(?:true|false|null|yes|no|on|off)\b|[&*!|>]\w*",
                // Whole SPANS, not just the markers: **bold text**, __bold__, *italic*, ~~gone~~
                // color the content too, and list/quote markers read as structure - Markdown
                // detection needs to reach bold text and the rest (2026-08-08).
                CodeLanguage.Markdown => @"(?m)^\s*#{1,6}(?=\s)|```\w*|`[^`\r\n]+`|\*\*[^*\r\n]+\*\*|__[^_\r\n]+__|~~[^~\r\n]+~~|\*[^*\r\n]+\*|^\s*[-*+](?=\s)|^\s*\d+\.(?=\s)|^\s*>(?=\s)|(?<=\])\([^)]+\)",
                CodeLanguage.Sql => @"\b(?:SELECT|FROM|WHERE|JOIN|ON|INSERT|INTO|UPDATE|SET|DELETE|CREATE|ALTER|DROP|TABLE|VALUES|AS|AND|OR|NULL|ORDER|GROUP|BY|HAVING|LIMIT)\b",
                // The full modifier and control set. The short list left "override", "sealed",
                // "abstract", "const", "base", "this", "switch", "case" and the numeric types
                // uncolored, so a normal method signature came out half painted - which reads as
                // highlighting that half works rather than as a missing keyword (2026-08-23).
                CodeLanguage.CSharp => @"\b(?:using|namespace|class|struct|interface|enum|record|delegate|event|public|private|protected|internal|static|readonly|const|sealed|abstract|virtual|override|partial|extern|unsafe|volatile|implicit|explicit|operator|params|ref|out|in|is|as|typeof|nameof|sizeof|default|checked|unchecked|lock|fixed|stackalloc|void|object|string|char|bool|byte|sbyte|short|ushort|int|uint|long|ulong|float|double|decimal|dynamic|var|new|return|yield|if|else|switch|case|foreach|for|while|do|break|continue|goto|try|catch|finally|throw|null|true|false|this|base|async|await|get|set|init|when|where|global)\b",
                CodeLanguage.Python => @"\b(?:def|class|from|import|as|return|if|elif|else|for|while|try|except|finally|raise|with|lambda|True|False|None|async|await|in|is|not|and|or)\b",
                CodeLanguage.JavaScript => @"\b(?:const|let|var|function|class|return|if|else|for|while|try|catch|throw|null|undefined|true|false|async|await|new|import|export|from)\b",
                CodeLanguage.TypeScript => @"\b(?:const|let|var|function|class|interface|type|enum|namespace|implements|extends|public|private|protected|readonly|abstract|declare|keyof|typeof|unknown|never|any|string|number|boolean|void|return|if|else|for|while|try|catch|throw|null|undefined|true|false|async|await|new|import|export|from|as|in|of)\b",
                CodeLanguage.Css => @"[#.]?[A-Za-z][\w-]*(?=\s*\{)|--[\w-]+|\b(?:color|display|position|margin|padding|background|border|width|height|font|font-size|grid|flex|align-items|justify-content|var|calc|rgb|rgba|url)(?=\s*[:(])|#[0-9a-fA-F]{3,8}\b",
                CodeLanguage.Bash => @"\b(?:if|then|elif|else|fi|for|while|do|done|case|esac|function|export|local|return|in)\b|\$\{?\w+\}?",
                _ => ""
            };
            if (keywords.Length > 0) Add(tokens, s, keywords, SynKeyword, RegexOptions.IgnoreCase);

            // TYPES and CALLS, and deliberately LAST. Add() keeps the first token claiming a span
            // and skips anything overlapping it, so comments, strings and keywords have already
            // taken their characters by now: "string" stays a keyword rather than becoming a type,
            // and a capitalized word inside a comment stays comment-colored.
            //
            // Without these a signature like "protected override void OnStartup(StartupEventArgs e)"
            // had its modifiers painted and every NAME left as body text, which is most of the ink
            // on the line - the whole block read as barely highlighted (2026-08-23).
            if (language is CodeLanguage.CSharp or CodeLanguage.TypeScript
                         or CodeLanguage.JavaScript or CodeLanguage.Python)
            {
                Add(tokens, s, @"\b[A-Z][A-Za-z0-9_]*\b", SynType);
                Add(tokens, s, @"\b[A-Za-z_][A-Za-z0-9_]*(?=\s*\()", SynVariable);
            }
            if (tokenWatch != null) AuditTiming("tokenize", tokenWatch.Elapsed.TotalMilliseconds, s.Length);
            return tokens;
        }

#if NET48
        /// <summary>Resolves every token boundary in one walk and paints back to front. Split out
        /// so the whole-paragraph comment path can reuse it with a single token.</summary>
        private void PaintTokens(Paragraph paragraph, string s,
                                 List<(int Start, int Length, Color Color)> tokens,
                                 CodeLanguage language = CodeLanguage.Plain)
        {
            if (tokens.Count == 0) return;
            var watch = SyntaxAudit ? Stopwatch.StartNew() : null;

            // Resolve every boundary in ONE walk, then paint. Two lookups per token, each
            // restarting from ContentStart, was the hot spot on a long paragraph.
            var offsets = new SortedSet<int>();
            foreach (var t in tokens) { offsets.Add(t.Start); offsets.Add(t.Start + t.Length); }
            var at = ResolveOffsets(paragraph, offsets);
            if (watch != null) { AuditTiming("resolve", watch.Elapsed.TotalMilliseconds, tokens.Count); watch.Restart(); }

            // Still back to front: ApplyPropertyValue splits runs, and painting from the end means
            // the structural churn happens behind the pointers still waiting to be used.
            foreach (var token in tokens.OrderByDescending(t => t.Start))
            {
                if (!at.TryGetValue(token.Start, out var start) ||
                    !at.TryGetValue(token.Start + token.Length, out var end) ||
                    start == null || end == null || start.CompareTo(end) >= 0) continue;
                try
                {
                    new TextRange(start, end).ApplyPropertyValue(
                        TextElement.ForegroundProperty, SynBrush(token.Color));
                }
                catch (InvalidOperationException) { /* document changed during deferred refresh */ }
            }

            // Prove it, when asked to. Reads the finished paragraph back and compares what carries
            // a syntax color against what the tokenizer asked for (SyntaxAudit.cs). Off by default.
            if (watch != null) AuditTiming("paint", watch.Elapsed.TotalMilliseconds, tokens.Count);
            if (SyntaxAudit) AuditParagraph(paragraph, s, tokens, language);
        }
#endif

        private static void Add(List<(int Start, int Length, Color Color)> dst, string text, string pattern, Color color, RegexOptions options = RegexOptions.None)
        {
            // Timeout-guarded: net48's regex engine backtracks recursively, and a pathological
            // paragraph can otherwise hang the UI or overflow the stack (2026-08-08). On timeout
            // the tokens found so far are simply not added - an unhighlighted paragraph, not a
            // crashed app.
            try
            {
                foreach (Match m in Regex.Matches(text, pattern, options, SynRegexTimeout))
                    if (m.Length > 0 && !dst.Any(t => m.Index < t.Start + t.Length && t.Start < m.Index + m.Length))
                        dst.Add((m.Index, m.Length, color));
            }
            catch (RegexMatchTimeoutException) { }
        }

        /// <summary>Comments and strings in one left-to-right pass, so whichever opens first owns its
        /// span: a "//" or "#" inside a string literal stays string, and a quote inside a comment
        /// stays comment. Separate passes let the comments claim first, wherever they sat.</summary>
        private static void AddCommentsAndStrings(List<(int Start, int Length, Color Color)> dst, string text, string comments, string strings)
        {
            try
            {
                foreach (Match m in Regex.Matches(text, $"(?<c>(?ms:{comments}))|(?<s>{strings})", RegexOptions.None, SynRegexTimeout))
                    if (m.Length > 0) dst.Add((m.Index, m.Length, m.Groups["c"].Success ? SynComment : SynString));
            }
            catch (RegexMatchTimeoutException) { }
        }

        /// <summary>Cheap "is this line code-shaped" test for contagion - never a language
        /// detector, just enough to keep prose from inheriting a code block's language:
        /// indented, ends like a statement, or starts like a comment or brace.</summary>
        private static bool LooksLikeCode(string s)
        {
            if (char.IsWhiteSpace(s[0])) return true;               // code blocks are indented
            string t = s.TrimEnd();
            char last = t[^1];
            if (last is ';' or '{' or '}' or ')') return true;      // statement / brace / call line
            return t.StartsWith("//") || t.StartsWith("#") || t.StartsWith("/*")
                || t.StartsWith("}") || t.StartsWith("{");
        }

        /// <summary>Timeout-guarded IsMatch for language detection, same reasoning as Add.</summary>
        // ── Is the WHOLE note markdown? ──────────────────────────────────────────────────
        //
        // CurrentIsMarkdown covers a note whose FORMAT is markdown. This is the other case: a
        // rich-text note with markdown pasted into it, which is how a README or a runbook
        // usually arrives.
        //
        // Without it, detection runs per paragraph and the note comes out a patchwork. Prose
        // lines carry no signal and land on Plain, so most of the note is uncolored. A line
        // shaped like "- Local-only: no account, no telemetry" is indistinguishable from YAML,
        // so it is detected as YAML and its "no" colors as a boolean. Only the paragraphs that
        // happen to hold a heading or a fence get markdown rules, so links are colored in some
        // places and not others. It looks as if random words turn blue, and
        // it is a DIFFERENT defect from the mid-word offset drift the two were confused for:
        // every color here landed exactly where its rule matched, on the wrong rule set.
        //
        // A FALSE POSITIVE IS CHEAP, a false negative is not. Markdown rules over ordinary
        // prose match nothing and paint nothing, where per-paragraph guessing actively paints
        // the wrong language. So one unambiguous marker anywhere is enough to commit.
        //
        // Only ATX headings and fences count. Bullets, backticks and numbered lists all occur
        // in ordinary notes and would drag every list-shaped note into markdown mode.
        private long _docMdVersion = -1;   // long, to match _syntaxDocVersion
        private bool _docLooksMarkdown;

        /// <summary>Paragraphs sampled before giving up. The highlight pass is viewport-scoped
        /// on purpose and must not walk a whole large note to answer this; a markdown document
        /// declares itself with a heading or a fence long before this many paragraphs.</summary>
        private const int MdScanParagraphs = 120;

        private bool DocumentLooksMarkdown()
        {
            if (_docMdVersion == _syntaxDocVersion) return _docLooksMarkdown;
            _docMdVersion = _syntaxDocVersion;
            _docLooksMarkdown = false;
            int scanned = 0;
            bool heading = false;
            foreach (var p in _syntaxFlat)
            {
                if (scanned++ >= MdScanParagraphs) break;
                string t = ParagraphCodeText(p);
                if (t.Length == 0 || t.Length > MaxHighlightChars) continue;
                if (SafeIsMatch(t, @"^\s*```", RegexOptions.Multiline))
                {
                    _docLooksMarkdown = true;
                    return true;
                }
                heading = heading || SafeIsMatch(t, @"^\s*#{1,6}\s+\S", RegexOptions.Multiline);
            }
            // A heading alone is not enough when the note also holds code: "# Restart the
            // service" is a comment in a script, and committing the whole note to markdown left
            // every PowerShell, SQL and Python line in it uncolored. Each line then keeps its own
            // language instead.
            _docLooksMarkdown = heading && !HasCodeLines();
            return _docLooksMarkdown;
        }

        private bool HasCodeLines()
        {
            int scanned = 0;
            foreach (var p in _syntaxFlat)
            {
                if (scanned++ >= MdScanParagraphs) break;
                string t = ParagraphCodeText(p);
                if (t.Length == 0 || t.Length > MaxHighlightChars) continue;
                foreach (string line in t.Split('\n'))
                    if (!string.IsNullOrWhiteSpace(line) && IsCodeLanguage(DetectLanguage(line.TrimEnd('\r')))) return true;
            }
            return false;
        }

        private static bool SafeIsMatch(string s, string pattern, RegexOptions options = RegexOptions.None)
        {
            try { return Regex.IsMatch(s, pattern, options, SynRegexTimeout); }
            catch (RegexMatchTimeoutException) { return false; }
        }

#if NET48
        /// <summary>Removes every LOCAL foreground inside the paragraph, so its text falls back
        /// to the theme-inherited editor brush - correct on whatever theme is active NOW and
        /// after every future switch. (The flip side: a user-applied text color inside a
        /// code-detected paragraph is cleared too - the old captured-brush restore flattened
        /// those identically, so nothing is lost that was ever kept.)</summary>
        private static void RestoreParagraphForeground(Paragraph p)
        {
            p.ClearValue(TextElement.ForegroundProperty);
            ClearInlineForegrounds(p.Inlines);
        }

        private static void ClearInlineForegrounds(IEnumerable<Inline> inlines)
        {
            foreach (var i in inlines)
            {
                i.ClearValue(TextElement.ForegroundProperty);
                if (i is Span s) ClearInlineForegrounds(s.Inlines);
            }
        }

        /// <summary>Removes only the highlighter's own colors, and leaves one the user chose.</summary>
        private static void ClearSyntaxForegrounds(Paragraph p)
        {
            var palette = SyntaxPalette();
            foreach (var run in Runs(p.Inlines))
                if (run.ReadLocalValue(TextElement.ForegroundProperty) is SolidColorBrush b && palette.Contains(b.Color))
                    run.ClearValue(TextElement.ForegroundProperty);
        }

        /// <summary>The tokens as one color for each character. Where two overlap the first one wins, as it does when they are
        /// painted back to front.</summary>
        private static Color?[] WantedColors(List<(int Start, int Length, Color Color)> tokens, int length)
        {
            var wanted = new Color?[length];
            foreach (var t in tokens.OrderByDescending(t => t.Start))
                for (int i = Math.Max(0, t.Start); i < t.Start + t.Length && i < length; i++) wanted[i] = t.Color;
            return wanted;
        }

        private static bool ColorsMatch(Paragraph p, Color?[] wanted)
        {
            var palette = SyntaxPalette();
            var painted = PaintedColors(p, wanted.Length);
            for (int i = 0; i < wanted.Length; i++)
                if (wanted[i] is { } color ? painted[i] != color : painted[i] is { } other && palette.Contains(other)) return false;
            return true;
        }

        /// <summary>Colors the runs as they stand and splits none. One that needs two colors stays plain, and false says so.</summary>
        private static bool RecolorRuns(Paragraph p, Color?[] wanted)
        {
            var palette = SyntaxPalette();
            bool whole = true;
            int seen = 0;
            for (TextPointer? at = p.ContentStart; at != null && at.CompareTo(p.ContentEnd) < 0 && seen < wanted.Length; at = at.GetNextContextPosition(LogicalDirection.Forward))
            {
                var context = at.GetPointerContext(LogicalDirection.Forward);
                if (context == TextPointerContext.ElementStart && at.GetAdjacentElement(LogicalDirection.Forward) is LineBreak) seen++;
                if (context != TextPointerContext.Text || at.Parent is not Run run) continue;
                int end = Math.Min(wanted.Length, seen + at.GetTextRunLength(LogicalDirection.Forward));
                Color? color = wanted[seen];
                for (int i = seen + 1; i < end; i++)
                    if (wanted[i] != color) { color = null; whole = false; break; }
                var has = run.ReadLocalValue(TextElement.ForegroundProperty) as SolidColorBrush;
                if (color is { } one) { if (has?.Color != one) run.Foreground = SynBrush(one); }
                else if (has != null && palette.Contains(has.Color)) run.ClearValue(TextElement.ForegroundProperty);
                seen = end;
            }
            return whole;
        }

        // Frozen and shared. The apply loop used to allocate a SolidColorBrush per token, so a
        // long script built thousands of live DependencyObjects per pass, each joining change
        // notification, for seven distinct colors. Frozen brushes also let WPF skip per-render
        // change tracking entirely. Keyed by the color so a theme switch simply produces new
        // entries rather than handing back the old theme's brush.
        private static readonly Dictionary<Color, SolidColorBrush> _synBrushes = [];

        private static SolidColorBrush SynBrush(Color c)
        {
            if (_synBrushes.TryGetValue(c, out var cached)) return cached;
            var brush = new SolidColorBrush(c);
            brush.Freeze();
            _synBrushes[c] = brush;
            return brush;
        }

        /// <summary>Resolves EVERY token boundary in one forward walk of the paragraph.
        ///
        /// The old code called PositionAtCharacter twice per token, and each call restarted from
        /// paragraph.ContentStart and walked forward character run by character run. That is
        /// O(tokens * length) per paragraph, and it degrades as it goes because each applied token
        /// splits more Runs for the next walk to step through. On a long script paragraph that is
        /// the bulk of the cost.
        ///
        /// One ordered pass instead. TextPointer tracks its position through later edits, so the
        /// pointers stay correct while the apply loop splits runs underneath them.</summary>
        private static Dictionary<int, TextPointer> ResolveOffsets(Paragraph paragraph, SortedSet<int> offsets)
        {
            var found = new Dictionary<int, TextPointer>();
            if (offsets.Count == 0) return found;

            TextPointer end = paragraph.ContentEnd;
            TextPointer? p = paragraph.ContentStart;
            int seen = 0;
            using var wanted = offsets.GetEnumerator();
            if (!wanted.MoveNext()) return found;
            int target = wanted.Current;

            while (p != null && p.CompareTo(end) < 0)
            {
                var ctx = p.GetPointerContext(LogicalDirection.Forward);
                if (ctx == TextPointerContext.Text)
                {
                    string text = p.GetTextInRun(LogicalDirection.Forward);
                    // Every boundary landing inside this run is resolved before moving on.
                    while (seen + text.Length >= target)
                    {
                        found[target] = p.GetPositionAtOffset(target - seen, LogicalDirection.Forward);
                        if (!wanted.MoveNext()) return found;
                        target = wanted.Current;
                    }
                    seen += text.Length;
                    p = p.GetPositionAtOffset(text.Length, LogicalDirection.Forward);
                    continue;
                }
                // A LineBreak is ONE character to ParagraphCodeText, so it must be one character
                // here too. Counting it as zero - which is what walking straight past it does -
                // slid every offset after the first break, and a pasted code block is one
                // paragraph full of breaks: the first lines painted correctly and the rest
                // colored mid-word, further out the further down they were (2026-08-23).
                if (ctx == TextPointerContext.ElementStart
                    && p.GetAdjacentElement(LogicalDirection.Forward) is LineBreak)
                {
                    if (target == seen)
                    {
                        found[target] = p;
                        if (!wanted.MoveNext()) return found;
                        target = wanted.Current;
                    }
                    seen++;   // a boundary just past the break resolves at offset 0 of the next run
                }
                p = p.GetNextContextPosition(LogicalDirection.Forward);
            }

            // A boundary exactly at the end of the text is legitimate and lands on ContentEnd.
            if (target == seen) found[target] = end;
            return found;
        }

        /// <summary>The paragraph's text AS THE OFFSET WALK COUNTS IT. This is the one definition
        /// of "what is in this paragraph" that the highlighter uses: tokens are matched against
        /// this string and their offsets are resolved by ResolveOffsets, which walks the same
        /// contexts in the same order, so the two cannot drift apart.
        ///
        /// TextRange.Text is NOT interchangeable with it and was the bug: it renders a LineBreak
        /// as a two-character "\r\n" while a pointer walk sees an element and counts nothing, so
        /// every token offset past the first break in a paragraph landed two characters late per
        /// break. Pasted code is one paragraph full of breaks, which is why highlighting looked
        /// like it worked about half the time - the top of a block was right and the rest slid
        /// into the middle of words (2026-08-23).</summary>
        private static string ParagraphCodeText(Paragraph paragraph)
        {
            var sb = new System.Text.StringBuilder();
            TextPointer end = paragraph.ContentEnd;
            TextPointer? p = paragraph.ContentStart;
            while (p != null && p.CompareTo(end) < 0)
            {
                var ctx = p.GetPointerContext(LogicalDirection.Forward);
                if (ctx == TextPointerContext.Text)
                {
                    string text = p.GetTextInRun(LogicalDirection.Forward);
                    sb.Append(text);
                    p = p.GetPositionAtOffset(text.Length, LogicalDirection.Forward);
                    continue;
                }
                // One '\n', matching the single character ResolveOffsets advances by. Which
                // character it is does not matter as long as both sides agree and the regexes
                // see a line ending - they use Multiline, and '\n' is what that anchors on.
                if (ctx == TextPointerContext.ElementStart
                    && p.GetAdjacentElement(LogicalDirection.Forward) is LineBreak)
                    sb.Append('\n');
                p = p.GetNextContextPosition(LogicalDirection.Forward);
            }
            return sb.ToString();
        }



        private static IEnumerable<Paragraph> Paragraphs(IEnumerable<Block> blocks)
        {
            foreach (var b in blocks)
                if (b is Paragraph p) yield return p;
                else if (b is Section s) foreach (var p2 in Paragraphs(s.Blocks)) yield return p2;
                else if (b is List l) foreach (var i in l.ListItems) foreach (var p2 in Paragraphs(i.Blocks)) yield return p2;
                else if (b is Table t) foreach (var g in t.RowGroups) foreach (var r in g.Rows) foreach (var c in r.Cells) foreach (var p2 in Paragraphs(c.Blocks)) yield return p2;
        }

        private static IEnumerable<Run> Runs(IEnumerable<Block> blocks) => Paragraphs(blocks).SelectMany(p => Runs(p.Inlines));
        private static IEnumerable<Run> Runs(IEnumerable<Inline> inlines)
        {
            foreach (var i in inlines)
                if (i is Run r) yield return r;
                else if (i is Span s) foreach (var r2 in Runs(s.Inlines)) yield return r2;
        }
#endif
    }
}
