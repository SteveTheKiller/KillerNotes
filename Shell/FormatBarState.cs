// ═══════════════════════════════════════════════════════════
//  FORMAT BAR STATE  -  which formats are on under the caret
// ═══════════════════════════════════════════════════════════
//
// A format bar button whose format is on at the caret, or across the whole selection, wears the
// app's on face (the FmtButton template's Tag="on" trigger), so the bar shows what typing will
// produce and what a click will take off. A mixed selection reads as off, the same as Word.
//
// The state is read again whenever the selection moves, the text changes, or an editing command
// runs. A bold toggle on an empty selection changes only the pending format, which moves neither
// the selection nor the text, so the command hook is what catches it.
//
// Markdown notes keep their formatting as marker characters, so only the line-level states
// (checkbox and heading) are read there; the inline buttons stay plain.

using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    public partial class MainWindow
    {
        private bool _formatStateQueued;

        private void InitFormatBarState()
        {
            Editor.SelectionChanged += (_, _) => QueueFormatBarState();
            Editor.TextChanged += (_, _) => QueueFormatBarState();
            // Handled events too: the editor's own class handler marks every editing command handled.
            Editor.AddHandler(CommandManager.ExecutedEvent, new ExecutedRoutedEventHandler((_, _) => QueueFormatBarState()), true);
        }

        private void QueueFormatBarState()
        {
            if (_formatStateQueued) return;
            _formatStateQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                _formatStateQueued = false;
                UpdateFormatBarState();
            }));
        }

        /// <summary>Puts the on face on each format bar button whose format is on at the caret.</summary>
        internal void UpdateFormatBarState()
        {
            bool md = UsesMarkdownTools;
            var sel = Editor.Selection;
            bool rich = !md && _currentId >= 0;

            Set(FmtBoldBtn, rich && sel.GetPropertyValue(TextElement.FontWeightProperty) is FontWeight w && w.ToOpenTypeWeight() >= FontWeights.Bold.ToOpenTypeWeight());
            Set(FmtItalicBtn, rich && sel.GetPropertyValue(TextElement.FontStyleProperty) is FontStyle s && s != FontStyles.Normal);
            var deco = rich ? sel.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection : null;
            Set(FmtUnderlineBtn, deco != null && deco.Any(d => d.Location == TextDecorationLocation.Underline));
            Set(FmtStrikeBtn, deco != null && deco.Any(d => d.Location == TextDecorationLocation.Strikethrough));
            Set(FmtMonoBtn, rich && sel.GetPropertyValue(TextElement.FontFamilyProperty) is FontFamily f &&
                            f.Source?.IndexOf("Consolas", StringComparison.OrdinalIgnoreCase) >= 0);

            var list = rich ? ListAt(sel.Start) : null;
            bool numbered = list != null && list.MarkerStyle is TextMarkerStyle.Decimal or TextMarkerStyle.LowerLatin
                or TextMarkerStyle.UpperLatin or TextMarkerStyle.LowerRoman or TextMarkerStyle.UpperRoman;
            Set(FmtBulletsBtn, list != null && list.MarkerStyle != TextMarkerStyle.None && !numbered);
            Set(FmtNumberingBtn, numbered);

            var paras = _currentId >= 0 ? ParagraphsInSelection() : [];   // Checklist.cs
            Set(FmtCheckBtn, paras.Count > 0 && paras.All(p => Checklist.Of(TextOf(p), md) != Checklist.State.None));
            Set(FmtHeadingBtn, paras.Count > 0 && paras.All(p => HeadingLevelOf(p) > 0));

            static void Set(Button b, bool on) => b.Tag = on ? "on" : null;
        }

        // The innermost list holding a position, or null outside any list.
        private static List? ListAt(TextPointer at)
        {
            for (DependencyObject? d = at.Parent; d != null; d = (d as TextElement)?.Parent)
                if (d is List l) return l;
            return null;
        }
    }
}
