using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>In a theme with a solid selection, the selected words are drawn on top of it (Shell/EditorSelectionText.cs).</summary>
    [Collection("Application resources")]
    public sealed class SelectionOnTopTests
    {
        [Theory]
        [InlineData(Theme.Mourning, Accent.Purple, true, true)]
        [InlineData(Theme.Mourning, Accent.Teal, true, true)]
        [InlineData(Theme.Decay, Accent.Green, true, true)]
        [InlineData(Theme.Delirium, Accent.Yellow, true, true)]
        [InlineData(Theme.Delirium, Accent.Teal, false, false)]
        [InlineData(Theme.Dark, Accent.Green, false, false)]
        [InlineData(Theme.SE98, Accent.Blue, true, false)]   // a note only, as it always was
        public void SelectedWordsAreDrawnOnTopOfASolidSelection(Theme theme, Accent accent, bool inANote, bool inReading) => Sta.RunApplication(() =>
        {
            var palette = ThemeHarness.Create(theme, accent);
            var app = Application.Current;
            var saved = app.Resources.MergedDictionaries.ToArray();
            try
            {
                app.Resources.MergedDictionaries.Clear();
                app.Resources.MergedDictionaries.Add(palette);
                var editor = new RichTextBox { Name = "Editor", Document = Words() };
                var older = new RichTextBox { IsReadOnly = true, Document = Words() };
                var preview = new FlowDocumentScrollViewer { Document = Words(), VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
                Check("a note", editor, editor.Selection, inANote);
                Check("an older version", older, older.Selection, inReading);
                Check("the preview", preview, null, inReading);
            }
            finally
            {
                app.Resources.MergedDictionaries.Clear();
                foreach (var one in saved) app.Resources.MergedDictionaries.Add(one);
            }

            void Check(string where, Control box, TextSelection? selection, bool onTop)
            {
                // Another color than the selection and its words, so what is counted comes from the drawing on top.
                box.Background = Brushes.Lime;
                box.Foreground = Brushes.Magenta;
                var root = new AdornerDecorator { Child = box };
                var window = new Window { Content = root, Width = 600, Height = 200, WindowStyle = WindowStyle.None, ShowInTaskbar = false };
                try
                {
                    window.Show();
                    SelectionTextAdorner.Attach(box);
                    SelectionTextAdorner.Attach(box);   // a second time changes nothing
                    Assert.Single(AdornerLayer.GetAdornerLayer(box)!.GetAdorners(box)!.OfType<SelectionTextAdorner>());
                    Settle();
                    selection ??= ((FlowDocumentScrollViewer)box).Selection;
                    var document = box is RichTextBox rich ? rich.Document : ((FlowDocumentScrollViewer)box).Document;
                    Color fill = ((SolidColorBrush)palette["TextSelectionBrush"]).Color, ink = ((SolidColorBrush)palette["TextSelectionTextBrush"]).Color;

                    Assert.Equal((0, 0), (Count(root, fill), Count(root, ink)));
                    selection.Select(document.ContentStart, document.ContentEnd);
                    Settle();
                    int band = Count(root, fill), letters = Count(root, ink);
                    if (onTop) Assert.True(band > 500 && letters > 100, $"{theme} {accent}, {where}: {band} pixels of the selection and {letters} of its words");
                    else Assert.True(band == 0 && letters == 0, $"{theme} {accent}, {where}: drawn on top, {band} and {letters} pixels");

                    selection.Select(document.ContentStart, document.ContentStart);
                    Settle();
                    Assert.Equal((0, 0), (Count(root, fill), Count(root, ink)));
                }
                finally { window.Close(); }
            }
        });

        /// <summary>A table's next line can be in another cell. The selection stays on the words of each cell, with nothing in the
        /// free space between them, and a cell of several lines keeps them.</summary>
        [Fact]
        public void TheSelectionStaysOnTheWordsInATable() => Sta.RunApplication(() =>
        {
            var palette = ThemeHarness.Create(Theme.Mourning, Accent.Purple);
            var app = Application.Current;
            var saved = app.Resources.MergedDictionaries.ToArray();
            app.Resources.MergedDictionaries.Clear();
            app.Resources.MergedDictionaries.Add(palette);
            var table = new Table { CellSpacing = 0 };
            for (int i = 0; i < 2; i++) table.Columns.Add(new TableColumn { Width = new GridLength(260) });
            var rows = new TableRowGroup();
            table.RowGroups.Add(rows);
            foreach (string[] words in new[] { new[] { "one two three four five six seven eight nine ten", "a b c d e f g h i j k l m n o p q r s t u v w x y z" }, new[] { "cut", "end" } })
            {
                var row = new TableRow();
                foreach (string cell in words) row.Cells.Add(new TableCell(new Paragraph(new Run(cell)) { Margin = new Thickness(0) }));
                rows.Rows.Add(row);
            }
            var editor = new RichTextBox { Name = "Editor", Background = Brushes.Lime, Foreground = Brushes.Magenta, FontSize = 24,
                Document = new FlowDocument(new Paragraph(new Run("before"))) };
            editor.Document.Blocks.Add(table);
            editor.Document.Blocks.Add(new Paragraph(new Run("after")));
            var root = new AdornerDecorator { Child = editor };
            var window = new Window { Content = root, Width = 640, Height = 420, WindowStyle = WindowStyle.None, ShowInTaskbar = false };
            try
            {
                window.Show();
                SelectionTextAdorner.Attach(editor);
                editor.Selection.Select(editor.Document.ContentStart, editor.Document.ContentEnd);
                Settle();
                Color fill = ((SolidColorBrush)palette["TextSelectionBrush"]).Color, ink = ((SolidColorBrush)palette["TextSelectionTextBrush"]).Color;
                foreach (var cell in rows.Rows.SelectMany(r => r.Cells))
                {
                    var run = (Run)((Paragraph)cell.Blocks.FirstBlock).Inlines.FirstInline;
                    Rect first = run.ContentStart.GetCharacterRect(LogicalDirection.Forward), last = run.ContentEnd.GetCharacterRect(LogicalDirection.Backward);
                    Assert.Equal(run.Text.Length > 5, last.Top > first.Top);   // the long ones wrap
                    for (double top = first.Top; top <= last.Top + 1; top += first.Height)
                        Assert.True(Count(root, fill, new Rect(first.Left, top, 20, first.Height)) > 50, $"'{run.Text}' has the selection on the line at {top:0}");
                    // What is free at the right of the last line, up to the cell's edge, less the 4 at the end of a line.
                    var free = new Rect(last.Right + 6, last.Top + 1, Math.Max(1, first.Left + 245 - last.Right - 6), last.Height - 2);
                    Assert.Equal((0, 0), (Count(root, fill, free), Count(root, ink, free)));
                }
            }
            finally
            {
                window.Close();
                app.Resources.MergedDictionaries.Clear();
                foreach (var one in saved) app.Resources.MergedDictionaries.Add(one);
            }
        });

        private static FlowDocument Words() => new(new Paragraph(new Run("Selected words")) { FontSize = 40, FontWeight = FontWeights.Bold });

        private static void Settle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        private static int Count(FrameworkElement root, Color color, Rect? part = null)
        {
            var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var pixels = new int[bitmap.PixelWidth * bitmap.PixelHeight];
            bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
            int wanted = unchecked((int)0xFF000000) | color.R << 16 | color.G << 8 | color.B;
            return pixels.Where((p, i) => p == wanted && (part is not { } area || area.Contains(i % bitmap.PixelWidth, i / bitmap.PixelWidth))).Count();
        }
    }
}
