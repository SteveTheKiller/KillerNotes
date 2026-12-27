// ═══════════════════════════════════════════════════════════
//  HEADINGS AND THE OUTLINE  -  section titles the app knows about
// ═══════════════════════════════════════════════════════════
//
// Alt+1, Alt+2 and Alt+3 make the current line (or every line in the selection) a heading of
// that level; Alt+0 puts it back to normal text; the format bar's H button steps through all
// four. In a rich note that means the bold-at-a-known-size shape Services/Headings.cs defines,
// so a heading is the same whether it was typed here or imported from markdown. In a markdown
// note it is the "# " marker.
//
// The outline pane (Alt+O, or the rail button) lists the headings of the open note beside it,
// indented by level; a click scrolls the editor to that heading and puts the caret on it. It
// is rebuilt when a note opens and, debounced, as the text changes, from one walk over the
// paragraphs - cheap enough to run on every pause in typing.

using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using KillerNotes.Controls;
using KillerNotes.Services;
#if !NET48
using KillerNotes.Documents;
using Paragraph = KillerNotes.Shell.NoteLine;
#endif

namespace KillerNotes.Shell
{
    public partial class MainWindow
    {
        // ---- Heading level ----

        /// <summary>Makes every selected paragraph a heading of `level` (1 to 3), or normal
        /// text for 0. A collapsed selection means the caret's line.</summary>
        private void SetHeadingLevel(int level)
        {
            if (_currentId < 0 || _currentInTrash || NoteStore.IsReadOnly) return;
            var paras = ParagraphsInSelection();   // Checklist.cs
            if (paras.Count == 0) return;
            level = Math.Max(0, Math.Min(Headings.MaxLevel, level));
#if NET48
            bool md = UsesMarkdownTools;
            Editor.BeginChange();   // one undo step for the whole selection
            try
            {
                foreach (var p in paras)
                {
                    if (md) SetMarkdownHeading(p, level);
                    else SetRichHeading(p, level);
                }
            }
            finally { Editor.EndChange(); }
#else
            if (UsesMarkdownTools) MarkdownSource.EachLine(Editor.Engine, line => Headings.SetMarkdownLevel(line, level));
            else Editor.Engine.SetHeading(level);
#endif
            MarkDirty();
            Editor.Focus();
            QueueOutlineRefresh();
            FlashStatus(level == 0 ? Loc("Str_St_HeadingOff") : string.Format(Loc("Str_St_Heading"), level));
        }

        /// <summary>The format bar button: normal -> h1 -> h2 -> h3 -> normal on the caret's line.</summary>
        private void Heading_Click(object sender, RoutedEventArgs e)
        {
            if (_currentId < 0 || _currentInTrash || NoteStore.IsReadOnly) return;
            int current = CaretLine is Paragraph p ? HeadingLevelOf(p) : 0;
            SetHeadingLevel((current + 1) % (Headings.MaxLevel + 1));
        }

        private int HeadingLevelOf(Paragraph p) =>
            UsesMarkdownTools ? Headings.LevelOfMarkdown(TextOf(p)) : RichHeadingLevel(p);

#if NET48
        private Paragraph? CaretLine => Editor.CaretPosition.Paragraph;
        private System.Collections.Generic.IEnumerable<Paragraph> NoteLines => AllParagraphs(Editor.Document.Blocks);   // Checklist.cs
        private int RichHeadingLevel(Paragraph p) => Headings.LevelOf(p, Editor.FontSize);

        private void SetRichHeading(Paragraph p, int level)
        {
            var range = new TextRange(p.ContentStart, p.ContentEnd);
            if (level == 0)
            {
                // Back to inherited values rather than baking the base size into every run.
                foreach (var inline in p.Inlines.ToList()) ClearHeadingProps(inline);
                p.ClearValue(TextElement.FontSizeProperty);
                p.ClearValue(TextElement.FontWeightProperty);
                p.ClearValue(Block.MarginProperty);
                return;
            }
            double size = Headings.SizeFor(level, Editor.FontSize);
            // The runs carry it (what the XamlPackage stores), and the paragraph carries it too
            // so text typed at the end of the line, or into an empty heading line, inherits it.
            range.ApplyPropertyValue(TextElement.FontSizeProperty, size);
            range.ApplyPropertyValue(TextElement.FontWeightProperty, FontWeights.Bold);
            p.FontSize = size;
            p.FontWeight = FontWeights.Bold;
            p.Margin = new Thickness(0, level == 1 ? 2 : 8, 0, 4);   // the same breath MarkdownConvert gives
        }

        private static void ClearHeadingProps(Inline inline)
        {
            inline.ClearValue(TextElement.FontSizeProperty);
            inline.ClearValue(TextElement.FontWeightProperty);
            if (inline is Span span)
                foreach (var i in span.Inlines.ToList()) ClearHeadingProps(i);
        }

        private void SetMarkdownHeading(Paragraph p, int level)
        {
            string line = TextOf(p);
            string next = Headings.SetMarkdownLevel(line, level);
            if (next == line) return;
            new TextRange(p.ContentStart, p.ContentEnd).Text = next;
            Editor.CaretPosition = p.ContentEnd.GetInsertionPosition(LogicalDirection.Backward);
        }
#endif

        // ---- Outline pane ----

        private bool _outlineOpen;
        private const string OutlineSetting = "OutlineOpen";
        private readonly DispatcherTimer _outlineTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };

        private void InitOutline()
        {
            _outlineTimer.Tick += (_, _) => { _outlineTimer.Stop(); RefreshOutline(); };
            _outlineOpen = App.GetSetting(OutlineSetting) == "1";
            ApplyOutlineState();
        }

        private void Outline_Click(object sender, RoutedEventArgs e) => ToggleOutline();

        private void ToggleOutline()
        {
            bool hadFocus = OutlineList.IsKeyboardFocusWithin;
            _outlineOpen = !_outlineOpen;
            App.SetSetting(OutlineSetting, _outlineOpen ? "1" : "0");
            ApplyOutlineState(animate: true);
            if (_outlineOpen)
            {
                RefreshOutline();
                OutlineList.UpdateLayout();
                if (OutlineList.Items.Count > 0)
                {
                    OutlineList.SelectedIndex = 0;
                    ((ListBoxItem?)OutlineList.Items[0])?.Focus();
                }
                else OutlineList.Focus();
            }
            else if (hadFocus) FocusEditorFromOutline();
        }

        private void ApplyOutlineState(bool animate = false)
        {
            double from = OutlineCol.ActualWidth;
            void Settle()
            {
                OutlineCol.BeginAnimation(ColumnDefinition.WidthProperty, null);
                OutlinePane.Visibility = _outlineOpen ? Visibility.Visible : Visibility.Collapsed;
                OutlineCol.Width = new GridLength(_outlineOpen ? 220 : 0);
            }
            if (animate && Controls.Anim.Enabled)
            {
                OutlinePane.Visibility = Visibility.Visible;
                var slide = new GridLengthAnimation
                {
                    From = from,
                    To = _outlineOpen ? 220 : 0,
                    Duration = Controls.Anim.Length(Controls.Anim.SlideMs),
                    EasingFunction = new QuadraticEase { EasingMode = _outlineOpen ? EasingMode.EaseOut : EasingMode.EaseIn }
                };
                bool opens = _outlineOpen;
                slide.Completed += (_, _) => { if (opens == _outlineOpen) Settle(); };
                OutlineCol.BeginAnimation(ColumnDefinition.WidthProperty, slide);
            }
            else Settle();
            // The pane runs to the editor card's bottom-right corner, so it takes that rounded
            // corner. Its top is square: it starts at the title's rule, not at the card's edge.
            var r = TryFindResource("PanelCornerRadius") is CornerRadius cr ? cr : new CornerRadius(4);
            OutlinePane.CornerRadius = new CornerRadius(0, 0, r.BottomRight, 0);
            OutlineGrain.CornerRadius = OutlinePane.CornerRadius;
            ApplyPreviewCorners();   // Preview.cs - the preview gives up that corner to the outline
            OutlineRailBtn.SetResourceReference(ForegroundProperty, _outlineOpen ? "PrimaryBrush" : "TextBrush");
        }

        /// <summary>Rebuilds the outline shortly after the text stops changing.</summary>
        private void QueueOutlineRefresh()
        {
            if (!_outlineOpen) return;
            _outlineTimer.Stop();
            _outlineTimer.Start();
        }

        private void RefreshOutline()
        {
            if (!_outlineOpen) return;
            bool hadFocus = OutlineList.IsKeyboardFocusWithin;
            var selectedParagraph = (OutlineList.SelectedItem as ListBoxItem)?.Tag;
            OutlineList.Items.Clear();
            if (_currentId < 0) { OutlineEmpty.Visibility = Visibility.Collapsed; return; }

            // A rich-text note the preview detects as markdown (Preview.cs) lists its # headings
            // too, as the preview shows them, alongside any heading-styled paragraphs.
            bool storedMd = CurrentIsMarkdown;
            bool readMd = storedMd || _docKind == DocKind.Markdown;
            int count = 0;
            foreach (var p in NoteLines)
            {
                string text = TextOf(p);
                int mdLevel = readMd ? Headings.LevelOfMarkdown(text) : 0;
                int level = mdLevel > 0 ? mdLevel : storedMd ? 0 : RichHeadingLevel(p);
                if (level == 0) continue;
                string label = (mdLevel > 0 ? text[(mdLevel + 1)..] : text).Trim();
                if (label.Length == 0) continue;

                var tb = new TextBlock
                {
                    Text = label,
                    ToolTip = label,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    FontSize = level == 1 ? 12.5 : 11.5,
                    FontWeight = level == 1 ? FontWeights.SemiBold : FontWeights.Normal,
                    Margin = new Thickness(10 + (level - 1) * 12, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                tb.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                tb.SetResourceReference(TextBlock.FontFamilyProperty, "SidebarFont");
                var row = new Border
                {
                    Child = tb,
                    Padding = new Thickness(0, 4, 0, 4),
                    Cursor = Cursors.Hand,
                    Style = (Style)OutlinePane.FindResource("OutlineRow"),
                };
                var target = p;
                row.MouseLeftButtonUp += (_, _) => JumpToParagraph(target);
                var item = new ListBoxItem { Content = row, Tag = target };
                AutomationProperties.SetName(item, label);
                OutlineList.Items.Add(item);
                if (target.Equals(selectedParagraph)) item.IsSelected = true;
                count++;
            }
            OutlineEmpty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (hadFocus)
            {
                if (OutlineList.SelectedItem is ListBoxItem selected) selected.Focus();
                else OutlineList.Focus();
            }
        }

        private void OutlineList_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if ((e.Key == Key.Enter || e.Key == Key.Space) &&
                OutlineList.SelectedItem is ListBoxItem { Tag: Paragraph paragraph })
            {
                JumpToParagraph(paragraph);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                FocusEditorFromOutline();
                e.Handled = true;
            }
        }

        private void FocusEditorFromOutline()
        {
            if (_currentId < 0) return;
            if (_previewMode == PreviewMode.Rendered) SetPreviewMode(PreviewMode.Source, persist: false);
            Editor.Focus();
        }

        /// <summary>Scrolls to the heading in whatever is showing: the editor (caret on the
        /// heading), the preview, or both side by side. The preview-only view stays a preview.</summary>
        private void JumpToParagraph(Paragraph p)
        {
            try
            {
                if (_previewMode != PreviewMode.Rendered)
                {
#if NET48
                    var rect = p.ContentStart.GetCharacterRect(LogicalDirection.Forward);
                    Editor.ScrollToVerticalOffset(Editor.VerticalOffset + rect.Top - 8);
                    Editor.CaretPosition = p.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
#else
                    if (!Editor.GoToLine(p)) throw new InvalidOperationException();   // an edit replaced the line
#endif
                }
                if (PreviewOpen) ScrollPreviewToHeading(p);
                if (_previewMode == PreviewMode.Rendered) _previewViewer?.Focus();
                else Editor.Focus();
            }
            catch (InvalidOperationException)
            {
                RefreshOutline();   // the paragraph is gone from the document; the list was stale
            }
        }

        /// <summary>Finds the heading's twin in the preview by its text (the nth of that text, so
        /// repeated headings land on the right one) and scrolls it to the top.</summary>
        private void ScrollPreviewToHeading(Paragraph heading)
        {
            string wanted = Headings.PlainHeading(TextOf(heading));
            if (wanted.Length == 0) return;
            int nth = NoteLines
                .TakeWhile(p => !p.Equals(heading))
                .Count(p => Headings.PlainHeading(TextOf(p)) == wanted);
#if !NET48
            if (_previewViewer is { } preview && preview.Lines.Where(p => Headings.PlainHeading(TextOf(p)) == wanted).Skip(nth).FirstOrDefault() is { } twin)
                preview.GoToLine(twin);
#else
            var sv = PreviewScroller();
            if (sv == null || _previewViewer?.Document is not FlowDocument doc) return;
            var target = AllParagraphs(doc.Blocks).Where(p => Headings.PlainHeading(TextOf(p)) == wanted).Skip(nth).FirstOrDefault();
            if (target == null) return;
            var rect = target.ContentStart.GetCharacterRect(LogicalDirection.Forward);
            if (rect.IsEmpty) return;
            sv.ScrollToVerticalOffset(sv.VerticalOffset + rect.Top - 8);
#endif
        }
    }
}
