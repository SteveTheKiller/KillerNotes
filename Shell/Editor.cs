using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerNotes.Controls;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    // Editor extras the stock RichTextBox doesn't do: pasting clipboard images inline,
    // and inserting real FlowDocument tables. Bold/italic/underline/lists are the
    // built-in EditingCommands, wired straight from the format bar in XAML.
    public partial class MainWindow
    {
        /// <summary>The open note's document, as the shared shell files hold and restore it (LockNow.cs). The Linux
        /// app's is a NoteContent drawn by Surface (Linux/Editor.Linux.cs).</summary>
        private FlowDocument OpenContent => Editor.Document;

        /// <summary>Empties the editor and its undo, which would otherwise step back into the note just put away.</summary>
        private void ForgetEditorContent()
        {
            Editor.Document.Blocks.Clear();
            _pictures.Clear();
            Editor.IsUndoEnabled = false;
            Editor.IsUndoEnabled = true;
        }

        private bool? _ringBelowTitle;

        /// <summary>
        /// High contrast's ring around the note while it has the keyboard. No other theme draws one. With the title above the note it sits just outside the
        /// text area, in the gap under the title rule and on the pane's bottom edge, so the text can run the full height
        /// of the pane (scrolling under EditorFade.cs's fades) without the ring crossing the first or last line. With the
        /// format bar docked the note starts right under the bar, so the ring's top comes 2 px inside the note's top
        /// edge, like its sides, where neither the bar nor 98SE's sunken frame covers it (DockedTitle.cs calls this as
        /// the title moves).
        /// </summary>
        private void PlaceEditorFocusRing(bool titleAbove)
        {
            if (_ringBelowTitle == titleAbove) return;
            _ringBelowTitle = titleAbove;
            var focusRing = new FrameworkElementFactory(typeof(KillerFamily.Accessibility.FocusRing));
            focusRing.SetValue(FrameworkElement.MarginProperty, new Thickness(2, titleAbove ? -4 : 2, 2, -2));
            focusRing.SetValue(KillerFamily.Accessibility.FocusRing.InsetProperty, 2.0);
            focusRing.SetValue(KillerFamily.Accessibility.FocusRing.ContrastOnlyProperty, true);
            var focusStyle = new Style(typeof(Control));
            focusStyle.Setters.Add(new Setter(Control.TemplateProperty,
                new ControlTemplate(typeof(Control)) { VisualTree = focusRing }));
            focusStyle.Seal();
            Editor.FocusVisualStyle = focusStyle;
        }

        private void HideEditorFocusRing()
        {
            var layer = AdornerLayer.GetAdornerLayer(Editor);
            foreach (var adorner in layer?.GetAdorners(Editor) ?? [])
                if (adorner.GetType().Name.Contains("FocusVisual")) adorner.Visibility = Visibility.Hidden;
        }

        private void InitEditor()
        {
            PlaceEditorFocusRing(titleAbove: true);
            // Typing hides the keyboard's ring: the caret shows where you are. WPF draws a new one at the next
            // keyboard move into the note.
            Editor.PreviewTextInput += (_, _) => HideEditorFocusRing();
            Editor.PreviewKeyDown += (_, e) => { if (e.Key is Key.Back or Key.Delete or Key.Enter) HideEditorFocusRing(); };

            DataObject.AddPastingHandler(Editor, Editor_OnPaste);
            MarkdownEditing.Attach(Editor, () => UsesMarkdownTools);
            InitLinks();         // Links.cs (clickable + pasted + Ctrl+K hyperlinks)
            InitTiltWheel();     // TiltWheel.cs (WM_MOUSEHWHEEL + Shift+wheel, issue #9)
            InitEditorFade();    // EditorFade.cs (top and bottom fades while there is more to scroll)
            InitTableSizePicker();
            InitRuleFlyout();    // Editor.RuleFlyout.cs (the rule button's style flyout)
            InitTableEditing();  // Editor.TableEdit.cs (table paste, delete, Table menu)
            InitRuleGuard();     // Editor.Rules.cs (the caret never rests inside a horizontal rule, #28)
            InitFormatBar();
            InitImageResize();   // click-to-resize handles on note images (ImageResize.cs)
            InitEditorView();    // remembered zoom + Ctrl+wheel (below)
            InitWordWrap();      // remembered word-wrap toggle (below)
            InitPageWidth();     // Full / Wide / Medium / Narrow text column (Editor.View.cs, #31)
            InitDockedTitle();   // DockedTitle.cs: after InitPageWidth, which reads the base padding
            InitSyntaxHighlighting();
            InitWikiLinks();        // WikiLinkNav.cs (Ctrl+Click a [[link]] to follow it)
            InitWikiLinkComplete(); // WikiLinkComplete.cs (title picker after "[[")
            InitChecklist();        // Checklist.cs (checkbox lines: click to flip, Enter continues)
            InitEditorClipboard();   // cut that cannot lose the race for the clipboard (Editor.Clipboard.cs, #16)

            // Drag-and-drop: text drops are native RichTextBox behavior; image files and
            // raw bitmaps need the handlers below.
            Editor.AllowDrop = true;
            Editor.PreviewDragOver += Editor_PreviewDragOver;
            Editor.PreviewDrop += Editor_PreviewDrop;

            // Ctrl+= and Ctrl+Shift+=: WPF's own write Typography.Variants, which few fonts draw. ShiftedText.cs.
            Editor.CommandBindings.Add(new CommandBinding(EditingCommands.ToggleSubscript,
                (_, _) => { if (!Editor.IsReadOnly) ShiftedText.Toggle(Editor, BaselineAlignment.Subscript); }));
            Editor.CommandBindings.Add(new CommandBinding(EditingCommands.ToggleSuperscript,
                (_, _) => { if (!Editor.IsReadOnly) ShiftedText.Toggle(Editor, BaselineAlignment.Superscript); }));

            // Ctrl+S saves immediately (autosave runs 2s after the last change anyway).
            CommandBindings.Add(new CommandBinding(ApplicationCommands.Save, (_, _) =>
            {
                if (SaveCurrentNote()) StatusText.Text = Loc("Str_St_Saved");
            }));
        }

        // ---- Image paste ----
        // The stock RichTextBox drops a bare clipboard bitmap (screenshots, Snipping Tool).
        // Intercept those pastes and insert the image inline; text-bearing formats are left
        // to the default paste path.

        private void Editor_OnPaste(object sender, DataObjectPastingEventArgs e)
        {
            // A XamlPackage from anywhere but this app can name a picture on a share or the web,
            // which the native paste would fetch: clean it the same way an import is cleaned.
            Services.PackageSanitizer.SanitizePaste(e);
            if (e.CommandCancelled) return;
            if (CurrentIsMarkdown) return;   // MarkdownEditing projects every paste to text.
            // Copied tables, and rows of data pasted into a table (Editor.TableEdit.cs). A
            // KillerNotes copy (XamlPackage) keeps the native paste unless it lands in a table.
            if ((!e.DataObject.GetDataPresent(DataFormats.XamlPackage) || CellAt(Editor.Selection.Start) != null) &&
                TryPasteTable(e)) return;

            // Browsers and CherryTree put HTML and plain text on the clipboard with no RTF,
            // and WPF's native paste has no HTML path. The same cleanup Linux runs reads the
            // HTML (Links.cs, Services/WebPaste.cs); a bare line of words stays native.
            if (!e.DataObject.GetDataPresent(DataFormats.Rtf) &&
                !e.DataObject.GetDataPresent(DataFormats.XamlPackage) &&
                e.DataObject.GetDataPresent(DataFormats.Html) &&
                TryPasteHtml(e)) return;

            if (e.DataObject.GetDataPresent(DataFormats.Text) ||
                e.DataObject.GetDataPresent(DataFormats.Rtf)  ||
                e.DataObject.GetDataPresent(DataFormats.XamlPackage))
            {
                // Text/RTF/Xaml pastes (Excel, Word, the browser) bake the SOURCE's own colors
                // and table borders: black text disappears in the dark themes and Excel's bright
                // gridlines clash. Let WPF's native paste do the clipboard->document conversion
                // (it handles HTML tables, RTF, and images), then re-run the note's own theme
                // normalization once it lands (the same neutral-color rule as note load).
                Services.PackageSanitizer.NamePastedPictures(e, _pictures);   // their files are stored as they are
                AcceptPastedAttachments(e.DataObject);   // copied sketch and recording payloads (Editor.RecordingStore.cs)
                CapturePasteRange();
                // WPF's native paste prefers XamlPackage, which only a WPF editor (KillerNotes
                // itself) puts on the clipboard: its tables carry a chosen Table Style.
                _pasteKeepsTableStyle = e.DataObject.GetDataPresent(DataFormats.XamlPackage);
                Dispatcher.BeginInvoke(new Action(NormalizePastedContent),
                    System.Windows.Threading.DispatcherPriority.Background);
                return;
            }
            // The paste's own data, not the live clipboard again: another listener holding the
            // clipboard open (Win+V history, OneDrive) throws here, and that skips the paste
            // (Editor.Clipboard.cs).
            try
            {
                if (!e.DataObject.GetDataPresent(DataFormats.Bitmap)) return;

                e.CancelCommand();
                if (e.DataObject.GetData(DataFormats.Bitmap) is BitmapSource src) InsertImageAtCaret(src);
            }
            catch (System.Runtime.InteropServices.ExternalException) { }
        }

        // After a text/RTF/Xaml paste lands: strip the source's baked-in neutral (black/white/gray)
        // text colors so they follow the live theme, drop the paragraph margins the paste converter
        // bakes on (so Notepad lines keep the editor's own line spacing), and give any pasted table
        // the app's subtle border styling instead of Excel's bright gridlines. Neutral-only on color,
        // so deliberately colored pasted text and highlights are left alone (as on note load).
        //
        // Only the PASTED content. This used to run over the whole note, so pasting one word
        // stripped every existing paragraph's spacing and every table's cell fills.
        private void NormalizePastedContent()
        {
            var doc = _pasteDoc;
            int fromStart = _pasteFromStart, fromEnd = _pasteFromEnd;
            _pasteDoc = null;
            // The note was switched before this deferred tidy-up ran: never touch the new one.
            if (_currentId < 0 || (doc != null && !ReferenceEquals(doc, Editor.Document))) return;

            var pasted = new List<TextElement>();
            if (doc != null &&
                doc.ContentStart.GetPositionAtOffset(fromStart) is { } start &&
                doc.ContentEnd.GetPositionAtOffset(-fromEnd) is { } end && start.CompareTo(end) < 0)
                pasted = ElementsWithin(start, end);
            PinTextOnColoredGround(pasted.OfType<Run>());
            foreach (var element in pasted)
            {
                NormalizeElement(element);
                if (element is Block block && block.Parent is FlowDocument or Section or ListItem or TableCell)
                    NormalizePastedBlock(block, _pasteKeepsTableStyle);
            }
            AdoptPastedAttachments();   // Editor.RecordingStore.cs
            MarkDirty();
        }

        // Where the paste in progress lands, as distances from the document's two ends: a paste
        // changes nothing before its start or after its end, so these still bound the pasted
        // content afterwards. (TextPointer gravity does not survive the paste's own load.)
        private FlowDocument? _pasteDoc;
        private int _pasteFromStart, _pasteFromEnd;
        private bool _pasteKeepsTableStyle;

        private void CapturePasteRange()
        {
            _pasteDoc = Editor.Document;
            _pasteFromStart = Editor.Document.ContentStart.GetOffsetToPosition(Editor.Selection.Start);
            _pasteFromEnd = Editor.Selection.End.GetOffsetToPosition(Editor.Document.ContentEnd);
        }

        /// <summary>Every text element that lies wholly between two positions, outermost first.</summary>
        private static List<TextElement> ElementsWithin(TextPointer start, TextPointer end)
        {
            var found = new List<TextElement>();
            for (var p = start; p != null && p.CompareTo(end) < 0; p = p.GetNextContextPosition(LogicalDirection.Forward))
                if (p.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.ElementStart &&
                    p.GetAdjacentElement(LogicalDirection.Forward) is TextElement e && e.ElementEnd.CompareTo(end) <= 0)
                    found.Add(e);
            return found;
        }

        // Brings pasted blocks to the editor's own defaults. Paragraphs lose the margin the
        // text-to-document paste converter bakes onto every line (Notepad line breaks otherwise
        // paste with extra line spacing the editor's zero-margin typed paragraphs don't have); the
        // FontSize 2 rule paragraph keeps its margin, since that spacing is deliberate. Tables take
        // the family look: the theme text brush via SetResourceReference so it tracks live
        // theme switches (a baked snapshot would not - net48 family gotcha), a single-line grid, and
        // no cell spacing - matching InsertTable. Excel's cell fills are cleared too: the neutral-color
        // rule (NormalizeThemeColors) only drops neutral fills, so a colored Excel fill (a yellow header,
        // a red status cell) used to survive while its text was theme-normalized, leaving light-on-light
        // or dark-on-dark that read only after a manual theme switch (#11). Cleared, the cell shows the
        // theme surface like an inserted table and stays readable in either theme; colored TEXT and text
        // highlights are still left untouched.
        internal static void NormalizePastedBlock(Block block, bool keepTableStyle = false)
        {
            switch (block)
            {
                case Paragraph p:
                    if (p.FontSize != 2) p.ClearValue(Block.MarginProperty);
                    break;
                case Table t when keepTableStyle:
                    // A table copied inside KillerNotes keeps its Table Style. The copy baked its
                    // brushes to the source theme, so they go back to live theme references,
                    // exactly as when a note is opened.
                    TableStyle.RestoreGridBrushes(t);
                    foreach (var g in t.RowGroups)
                        foreach (var row in g.Rows)
                            foreach (var cell in row.Cells)
                                foreach (var b in cell.Blocks.ToList()) NormalizePastedBlock(b, keepTableStyle);
                    break;
                case Table t:
                    t.CellSpacing = 0;
                    t.SetResourceReference(Table.BorderBrushProperty, "TextBrush");
                    t.BorderThickness = new Thickness(1, 1, 0, 0);
                    TableStyle.BoldLines(t);
                    foreach (var g in t.RowGroups)
                        foreach (var row in g.Rows)
                            foreach (var cell in row.Cells)
                            {
                                cell.SetResourceReference(TableCell.BorderBrushProperty, "TextBrush");
                                cell.BorderThickness = new Thickness(0, 0, 1, 1);
                                cell.ClearValue(TableCell.BackgroundProperty);   // drop Excel's cell shading; adopt the theme surface (#11)
                                foreach (var b in cell.Blocks.ToList()) NormalizePastedBlock(b);
                            }
                    break;
                case Section s:
                    foreach (var b in s.Blocks.ToList()) NormalizePastedBlock(b, keepTableStyle);
                    break;
                case List list:
                    foreach (var li in list.ListItems)
                        foreach (var b in li.Blocks.ToList()) NormalizePastedBlock(b, keepTableStyle);
                    break;
            }
        }

    }
}
