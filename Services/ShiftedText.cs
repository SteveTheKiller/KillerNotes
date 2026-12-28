#if NET48
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace KillerNotes.Services
{
    /// <summary>
    /// Subscript and superscript, stored as RTF and WPF's BaselineAlignment store them, with a size two thirds of the
    /// text's. Every version on every system draws that, where Typography.Variants, which 2.0.0 kept, shows only in
    /// the few fonts that have the letters. Engine/Documents/NoteEditor.Format.cs does the same on Linux and Android.
    /// </summary>
    internal static class ShiftedText
    {
        private const double Shrink = 2.0 / 3;

        private static bool IsShift(BaselineAlignment value) => value is BaselineAlignment.Subscript or BaselineAlignment.Superscript;

        private static BaselineAlignment? Old(Run run) => run.ReadLocalValue(Typography.VariantsProperty) switch
        {
            FontVariants.Subscript => BaselineAlignment.Subscript,
            FontVariants.Superscript => BaselineAlignment.Superscript,
            _ => null,
        };

        /// <summary>What the start of the selection has, 2.0.0's form included.</summary>
        internal static BaselineAlignment At(RichTextBox box)
        {
            if (box.Selection.Start.Parent is Run run && Old(run) is { } old && run.ReadLocalValue(Inline.BaselineAlignmentProperty) == DependencyProperty.UnsetValue) return old;
            return box.Selection.GetPropertyValue(Inline.BaselineAlignmentProperty) is BaselineAlignment b ? b : BaselineAlignment.Baseline;
        }

        /// <summary>Ctrl+= and Ctrl+Shift+=: the selection, or what is typed next, on or off.</summary>
        internal static void Toggle(RichTextBox box, BaselineAlignment shift)
        {
            bool on = At(box) != shift;
            var selection = box.Selection;
            box.BeginChange();
            try
            {
                if (selection.IsEmpty)
                {
                    double size = selection.GetPropertyValue(TextElement.FontSizeProperty) is double s ? s : 12;
                    bool was = At(box) is var now && IsShift(now);
                    double plain = was ? size / Shrink : size;
                    selection.ApplyPropertyValue(Inline.BaselineAlignmentProperty, on ? shift : BaselineAlignment.Baseline);
                    selection.ApplyPropertyValue(TextElement.FontSizeProperty, Math.Round(on ? plain * Shrink : plain, 4));
                    return;
                }
                // The runs are cut at the selection's edges first, each part keeping everything the run had, so every
                // selected run is whole and still shows whether it was shifted.
                // Pointers into a run don't survive its text being cut, so each edge is a run and an offset first.
                var (from, to) = (selection.Start, selection.End);
                var (fromRun, toRun) = (from.Parent as Run, to.Parent as Run);
                int fromAt = fromRun?.ContentStart.GetOffsetToPosition(from) ?? 0, toAt = toRun?.ContentStart.GetOffsetToPosition(to) ?? 0;
                if (toRun != null && Cut(toRun, toAt) != null) to = toRun.ContentEnd;
                if (fromRun != null && Cut(fromRun, fromAt) is { } rest)
                {
                    from = rest.ContentStart;
                    if (fromRun == toRun) to = rest.ContentEnd;
                }
                else if (fromRun != null && fromAt == 0) from = fromRun.ContentStart;
                foreach (var run in RunsIn(from, to).ToList())
                    Set(run, on ? shift : null, Had(run));
                selection.Select(from, to);
            }
            finally { box.EndChange(); }
        }

        // Cuts a run in two at an offset, the second a copy with the same local values, and gives that second run. Null
        // when the offset is at the run's edge.
        private static Run? Cut(Run run, int offset)
        {
            if (offset <= 0 || offset >= run.Text.Length) return null;
            var rest = new Run(run.Text.Substring(offset));
            var values = run.GetLocalValueEnumerator();
            while (values.MoveNext())
                if (!values.Current.Property.ReadOnly && values.Current.Property != Run.TextProperty)
                    rest.SetValue(values.Current.Property, values.Current.Value);
            run.Text = run.Text.Substring(0, offset);
            run.SiblingInlines.InsertAfter(run, rest);
            return rest;
        }

        /// <summary>A note from 2.0.0 opened: its Typography.Variants becomes the stored form, in the document only. The
        /// note is saved that way the next time it is saved for something else.</summary>
        internal static void Normalize(FlowDocument document)
        {
            foreach (var run in RunsIn(document.ContentStart, document.ContentEnd).ToList())
                if (Old(run) is { } old)
                {
                    if (run.ReadLocalValue(Inline.BaselineAlignmentProperty) is BaselineAlignment own && IsShift(own))
                        run.ClearValue(Typography.VariantsProperty);
                    else Set(run, old, had: false);
                }
        }

        /// <summary>A range as RTF. WPF's writer leaves BaselineAlignment out and writes a shift only for
        /// Typography.Variants, so shifted runs get that, at their full size, in a copy the note never sees.</summary>
        internal static void SaveRtf(TextRange range, Stream file)
        {
            // An edge can sit inside a shifted run, which RunsIn leaves out.
            if (!new[] { range.Start.Parent, range.End.Parent }.OfType<Run>().Concat(RunsIn(range.Start, range.End)).Any(Had))
            {
                range.Save(file, DataFormats.Rtf);
                return;
            }
            using var package = new MemoryStream();
            range.Save(package, DataFormats.XamlPackage);
            var document = new FlowDocument();
            // The writer asks the document for the direction of a table and the font of its text.
            DependencyObject? home = range.Start.Parent;
            while (home is FrameworkContentElement { Parent: { } above } and not FlowDocument) home = above;
            if (home is FlowDocument whole) (document.FlowDirection, document.FontFamily) = (whole.FlowDirection, whole.FontFamily);
            // The loaded range, not the whole copy: that would end part of a line with a paragraph break.
            var copy = new TextRange(document.ContentStart, document.ContentEnd);
            copy.Load(package, DataFormats.XamlPackage);
            // Part of a line comes without the line, and with it goes the direction.
            if (range.Start.Paragraph is { } line && line == range.End.Paragraph && copy.Start.Paragraph is { } part)
                part.FlowDirection = line.FlowDirection;
            foreach (var run in RunsIn(document.ContentStart, document.ContentEnd).Where(Had).ToList())
            {
                Typography.SetVariants(run, run.BaselineAlignment == BaselineAlignment.Subscript ? FontVariants.Subscript : FontVariants.Superscript);
                run.FontSize = Math.Round(run.FontSize / Shrink, 2);
                run.ClearValue(Inline.BaselineAlignmentProperty);
            }
            copy.Save(file, DataFormats.Rtf);
        }

        // Shifted in the stored form, where the size is already the smaller one. 2.0.0's form never changed the size.
        private static bool Had(Run run) =>
            IsShift(run.ReadLocalValue(Inline.BaselineAlignmentProperty) is BaselineAlignment b ? b : BaselineAlignment.Baseline);

        // The run's size without a shift is the size around it when the shift took exactly two thirds of that, so off
        // gives it back with nothing of its own; otherwise it keeps the size it had.
        private static void Set(Run run, BaselineAlignment? shift, bool had)
        {
            double around = (run.Parent as TextElement)?.FontSize ?? run.FontSize;
            bool ownSize = run.ReadLocalValue(TextElement.FontSizeProperty) != DependencyProperty.UnsetValue;
            double plain = had ? run.FontSize / Shrink : run.FontSize;
            run.ClearValue(Typography.VariantsProperty);
            run.ClearValue(Inline.BaselineAlignmentProperty);
            if (shift is { } on)
            {
                run.BaselineAlignment = on;
                run.FontSize = Math.Round(plain * Shrink, 4);
                return;
            }
            run.ClearValue(Inline.BaselineAlignmentProperty);
            if (Math.Abs(plain - around) < 0.01) run.ClearValue(TextElement.FontSizeProperty);
            else if (had || ownSize) run.FontSize = Math.Round(plain, 2);
        }

        private static IEnumerable<Run> RunsIn(TextPointer from, TextPointer to)
        {
            for (var at = from; at != null && at.CompareTo(to) < 0; at = at.GetNextContextPosition(LogicalDirection.Forward))
                if (at.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.ElementStart && at.GetAdjacentElement(LogicalDirection.Forward) is Run run
                    && run.ContentStart.CompareTo(from) >= 0 && run.ContentEnd.CompareTo(to) <= 0)
                    yield return run;
            if (from.Parent is Run inside && inside.ContentStart.CompareTo(from) >= 0 && inside.ContentEnd.CompareTo(to) <= 0
                && from.GetPointerContext(LogicalDirection.Backward) == TextPointerContext.ElementStart)
                yield return inside;
        }
    }
}
#endif
