using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace KillerNotes.Services
{
    /// <summary>
    /// Turns each paragraph of a note to the direction of its own text (TextDirection.cs), so an
    /// English note reads left to right in an Arabic interface, a Hebrew note right to left in an
    /// English one, and a note that mixes them reads each line its own way. Code reads left to right
    /// in any note: a Consolas paragraph in a rich note, and a fenced block in a Markdown one. A list
    /// or table takes the direction its first line reads, so its bullets and first column sit where
    /// the text starts. Pictures need nothing: WPF draws them unmirrored in a right-to-left line.
    /// </summary>
    internal static class NoteTextDirection
    {
        /// <summary>Sets every paragraph, list and table in <paramref name="doc"/>. Only a
        /// value that differs is written, so a document already right is left untouched and an edit
        /// gains no extra undo step. True when something changed.</summary>
        internal static bool Apply(FlowDocument doc, bool markdown, FlowDirection fallback)
        {
            var paragraphs = Paragraphs(doc.Blocks).ToList();
            var leads = paragraphs.Select(Lead).ToList();
            IReadOnlyList<bool> pinned = markdown ? TextDirection.MarkdownFences(leads) : paragraphs.Select(IsCode).ToArray();
            var directions = TextDirection.Resolve(leads, pinned, fallback);

            bool changed = false;
            for (int i = 0; i < paragraphs.Count; i++) changed |= Set(paragraphs[i], directions[i]);
            changed |= ApplyContainers(doc.Blocks);
            return changed;
        }

        /// <summary>The direction an empty line should take before <paramref name="typed"/> lands in
        /// it, or null to leave it. Only a line with no letter yet is turned, and never a code line:
        /// after the first letter the line's direction is settled.</summary>
        internal static FlowDirection? ForTyping(Paragraph line, string typed, bool markdown)
        {
            if (TextDirection.Of(typed) is not { } direction || direction == line.FlowDirection) return null;
            if (TextDirection.Of(Lead(line)) != null) return null;
            if (markdown ? InFence(line) : IsCode(line)) return null;
            return direction;
        }

        private static bool Set(DependencyObject element, FlowDirection direction)
        {
            if ((FlowDirection)element.GetValue(FrameworkElement.FlowDirectionProperty) == direction
                && element.ReadLocalValue(FrameworkElement.FlowDirectionProperty) != DependencyProperty.UnsetValue)
                return false;
            element.SetValue(FrameworkElement.FlowDirectionProperty, direction);
            return true;
        }

        private static bool ApplyContainers(IEnumerable<Block> blocks)
        {
            bool changed = false;
            foreach (var block in blocks)
            {
                switch (block)
                {
                    case List list:
                        foreach (var item in list.ListItems) changed |= ApplyContainers(item.Blocks);
                        if (Paragraphs(new[] { block }).FirstOrDefault() is { } firstItem) changed |= Set(list, firstItem.FlowDirection);
                        break;
                    case Table table:
                        foreach (var cell in table.RowGroups.SelectMany(g => g.Rows).SelectMany(r => r.Cells))
                            changed |= ApplyContainers(cell.Blocks);
                        if (Paragraphs(new[] { block }).FirstOrDefault() is { } firstCell) changed |= Set(table, firstCell.FlowDirection);
                        break;
                    case Section section:
                        changed |= ApplyContainers(section.Blocks);
                        break;
                }
            }
            return changed;
        }

        private static IEnumerable<Paragraph> Paragraphs(IEnumerable<Block> blocks)
        {
            foreach (var block in blocks)
            {
                switch (block)
                {
                    case Paragraph p:
                        yield return p;
                        break;
                    case List list:
                        foreach (var p in Paragraphs(list.ListItems.SelectMany(item => item.Blocks))) yield return p;
                        break;
                    case Table table:
                        foreach (var p in Paragraphs(table.RowGroups.SelectMany(g => g.Rows).SelectMany(r => r.Cells).SelectMany(c => c.Blocks)))
                            yield return p;
                        break;
                    case Section section:
                        foreach (var p in Paragraphs(section.Blocks)) yield return p;
                        break;
                }
            }
        }

        private static IEnumerable<Run> Runs(InlineCollection inlines)
        {
            foreach (var inline in inlines)
            {
                if (inline is Run run) yield return run;
                else if (inline is Span span)
                    foreach (var inner in Runs(span.Inlines)) yield return inner;
            }
        }

        /// <summary>A paragraph's text up to and including its first letter: all the direction needs,
        /// and the start of a Markdown fence. Read from the runs, not a TextRange, so a pass over a
        /// long note stays cheap enough to run after every edit.</summary>
        private static string Lead(Paragraph p)
        {
            var sb = new StringBuilder();
            foreach (var run in Runs(p.Inlines))
            {
                foreach (char c in run.Text)
                {
                    sb.Append(c);
                    if (char.IsLetter(c)) return sb.ToString();
                }
            }
            return sb.ToString();
        }

        /// <summary>A rich note's code line: the paragraph's own font is Consolas, or every run in it
        /// is set in Consolas (by itself or by the span it sits in). A reader who picks Consolas as the
        /// note font sets the document's font, not these, so their prose still follows its letters.</summary>
        private static bool IsCode(Paragraph p)
        {
            if (IsCodeFont(p.ReadLocalValue(TextElement.FontFamilyProperty))) return true;
            bool any = false;
            foreach (var run in Runs(p.Inlines))
            {
                if (string.IsNullOrEmpty(run.Text)) continue;
                any = true;
                bool code = false;
                for (DependencyObject? e = run; e != null && e != p; e = (e as TextElement)?.Parent)
                    if (IsCodeFont(e.ReadLocalValue(TextElement.FontFamilyProperty))) { code = true; break; }
                if (!code) return false;
            }
            return any;
        }

        private static bool IsCodeFont(object value) =>
            value is FontFamily f && f.Source.IndexOf("Consolas", StringComparison.OrdinalIgnoreCase) >= 0;

        private static bool InFence(Paragraph line)
        {
            DependencyObject? e = line;
            while (e is TextElement element) e = element.Parent;
            if (e is not FlowDocument doc) return false;
            var paragraphs = Paragraphs(doc.Blocks).ToList();
            int index = paragraphs.IndexOf(line);
            return index >= 0 && TextDirection.MarkdownFences(paragraphs.Select(Lead).ToList())[index];
        }
    }
}
