using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KillerNotes.Controls;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    // The horizontal rule's style flyout. Hovering the toolbar's rule button (or pressing Down
    // while it has focus) opens it under the button; it picks the line pattern, weight and color
    // of the next rule, and restyles any rules inside the selection as one undo step. It is a
    // Popup, not a ContextMenu: a menu captures the mouse, so one that opened on hover would eat
    // the next click anywhere on the toolbar. It closes once the pointer has left both the button
    // and the card, or on a press outside, as the table size picker does.
    public partial class MainWindow
    {
        private const string RuleStyleSetting = "RuleStyle";
        private static readonly (string Hex, string Name)[] RuleSwatches =
        {
            ("#5A5A5A", "Gray"), ("#DD504B", "Red"), ("#E8962C", "Orange"), ("#E8D44B", "Yellow"), ("#1EA54C", "Green"),
            ("#50AEE8", "Blue"), ("#9A6AE8", "Purple"), ("#E85CA8", "Pink"), ("#FFFFFF", "White"),
        };
        private static readonly string[] RuleWeightNames = { "Str_Rule_Thin", "Str_Rule_Medium", "Str_Rule_Thick" };

        private readonly DispatcherTimer _ruleHover = new() { Interval = TimeSpan.FromMilliseconds(350) };
        private readonly DispatcherTimer _ruleLeave = new() { Interval = TimeSpan.FromMilliseconds(200) };
        private int _ruleOutsideTicks;
        private RuleAppearance _ruleShown = RuleAppearance.Default;

        private RuleAppearance CurrentRuleStyle() => RuleAppearance.FromSetting(App.GetSetting(RuleStyleSetting));

        private void InitRuleFlyout()
        {
#if !NET48
            RuleFlyoutPanel.Background = Brushes.Transparent;   // the gaps between the swatches count as the card
#endif
            foreach (var pattern in new[] { TableLinePattern.Solid, TableLinePattern.Dotted, TableLinePattern.Dashed })
                RulePatternRow.Children.Add(RuleChoice("Str_TableStyle_" + pattern, () => _ruleShown with { Pattern = pattern }));
            for (int i = 0; i < RuleAppearance.Weights.Length; i++)
            {
                double weight = RuleAppearance.Weights[i];
                RuleWeightRow.Children.Add(RuleChoice(RuleWeightNames[i], () => _ruleShown with { Thickness = weight }));
            }
            foreach (var (hex, name) in RuleSwatches)
            {
                var color = (Color)ColorConverter.ConvertFromString(hex);
                var swatch = new Button { Style = (Style)FindResource("ThemeSwatch"), Background = new SolidColorBrush(color),
                    Tag = hex, Margin = new Thickness(0, 0, 5, 4) };
                // A color name, not ThemeSwatch's hex Tag, for a screen reader and the tooltip.
                swatch.SetResourceReference(AutomationProperties.NameProperty, "Str_Swatch_" + name);
                swatch.SetResourceReference(ToolTipProperty, "Str_Swatch_" + name);
                swatch.Click += (_, _) => PickRuleStyle(_ruleShown with { Color = color });
                RuleColorRow.Children.Add(swatch);
            }

            FmtRuleBtn.MouseEnter += (_, _) => { if (!RulePopup.IsOpen) _ruleHover.Start(); };
            FmtRuleBtn.MouseLeave += (_, _) => _ruleHover.Stop();
            FmtRuleBtn.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Down) return;
                OpenRuleFlyout();
                RulePatternRow.Children.OfType<Button>().FirstOrDefault(b => Equals(b.Tag, "on"))?.Focus();
                e.Handled = true;
            };
            _ruleHover.Tick += (_, _) =>
            {
                _ruleHover.Stop();
                if (FmtRuleBtn.IsMouseOver && FmtRuleBtn.IsEnabled) OpenRuleFlyout();
            };
            _ruleLeave.Tick += (_, _) =>
            {
                if (!RulePopup.IsOpen) { _ruleLeave.Stop(); return; }
                // Two checks in a row outside, so a quick pass over the edge is forgiven.
                if (PointerInRuleFlyout() || RuleFlyoutPanel.IsKeyboardFocusWithin)
                    _ruleOutsideTicks = 0;
                else if (++_ruleOutsideTicks >= 2) CloseRuleFlyout();
            };
            PreviewMouseDown += (_, _) =>
            {
                if (RulePopup.IsOpen && !PointerInRuleFlyout()) CloseRuleFlyout();
            };
            Deactivated += (_, _) => CloseRuleFlyout();
            LocationChanged += (_, _) => CloseRuleFlyout();
            StateChanged += (_, _) => CloseRuleFlyout();
        }

        /// <summary>
        /// Where the pointer can be without the flyout closing: the button, the card with a little
        /// slack round it, and the corridor between them. Measured from the cursor's position, not
        /// IsMouseOver: the panel inside the card has no background, so IsMouseOver was false in
        /// every gap between swatches and rows and on the card's padding, and the flyout closed
        /// under a pointer resting on it. All three are in the same screen coordinates.
        /// </summary>
        internal static bool RuleFlyoutKeepsOpen(Rect button, Rect card, Point pointer)
        {
            const double Slack = 8;
            if (button.Contains(pointer)) return true;
            var corridor = new Rect(new Point(button.Left, button.Bottom), new Point(button.Right, Math.Max(button.Bottom, card.Top)));
            if (corridor.Contains(pointer)) return true;
#if NET48
            card.Inflate(Slack, Slack);
#else
            card = card.Inflate(Slack);
#endif
            return card.Contains(pointer);
        }

#if !NET48
        // A desktop does not say where the pointer is between the app's windows. The card's panel is painted
        // (InitRuleFlyout), so nothing inside the card reads as outside, and two checks in a row cover the corridor.
        private bool PointerInRuleFlyout() => FmtRuleBtn.IsMouseOver || RuleFlyoutCard.IsMouseOver;
#else
        private bool PointerInRuleFlyout()
        {
            if (!GetCursorPos(out CursorPoint cursor) || PresentationSource.FromVisual(RuleFlyoutCard) == null
                || PresentationSource.FromVisual(FmtRuleBtn) == null) return FmtRuleBtn.IsMouseOver || RuleFlyoutCard.IsMouseOver;
            var pointer = new Point(cursor.X, cursor.Y);
            return RuleFlyoutKeepsOpen(ScreenRect(FmtRuleBtn), ScreenRect(RuleFlyoutCard), pointer);
        }

        // Physical screen pixels, which is what GetCursorPos reports.
        private static Rect ScreenRect(FrameworkElement element) =>
            new(element.PointToScreen(new Point(0, 0)), element.PointToScreen(new Point(element.ActualWidth, element.ActualHeight)));

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct CursorPoint { public int X, Y; }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetCursorPos(out CursorPoint point);
#endif

        private Button RuleChoice(string nameKey, Func<RuleAppearance> choose)
        {
            var sample = new Border { Height = 6 };
            var button = new Button { Style = (Style)FindResource("RuleChoiceButton"), Content = sample };
            button.SetResourceReference(ToolTipProperty, nameKey);
            button.SetResourceReference(AutomationProperties.NameProperty, nameKey);
            button.Click += (_, _) => PickRuleStyle(choose());
            button.DataContext = choose;
            return button;
        }

        private void OpenRuleFlyout()
        {
            if (_currentId < 0 || UsesMarkdownTools) return;
            // A selection holding rules shows the first one's style, so the flyout reads what it
            // is about to change; otherwise it shows the style the next rule will get.
            _ruleShown = SelectedRuleStyle() ?? CurrentRuleStyle();
            RefreshRuleFlyout();
            RulePopup.IsOpen = true;
            if (RulePopup.Child is UIElement card) Anim.FadeIn(card);
            _ruleOutsideTicks = 0;
            _ruleLeave.Start();
        }

#if NET48
        private RuleAppearance? SelectedRuleStyle() =>
            RuleStyle.RulesIn(Editor.Document.Blocks, Editor.Selection).Select(RuleStyle.Read).FirstOrDefault();
        private int RestyleSelectedRules(RuleAppearance appearance) => RuleStyle.Restyle(Editor, Editor.Selection, appearance);
#endif

        private void CloseRuleFlyout()
        {
            _ruleLeave.Stop();
            RulePopup.IsOpen = false;
        }

        private void PickRuleStyle(RuleAppearance appearance)
        {
            _ruleShown = appearance;
            App.SetSetting(RuleStyleSetting, appearance.ToSetting());
            if (CanEditCurrentNote() && RestyleSelectedRules(appearance) > 0) MarkDirty();
            RefreshRuleFlyout();
        }

        private void RefreshRuleFlyout()
        {
            RulePreview.BorderThickness = new Thickness(0, 0, 0, _ruleShown.Thickness);
            RulePreview.BorderBrush = RuleStyle.Brush(_ruleShown);
            foreach (Button choice in RulePatternRow.Children.OfType<Button>().Concat(RuleWeightRow.Children.OfType<Button>()))
            {
                if (choice.DataContext is not Func<RuleAppearance> offer || choice.Content is not Border sample) continue;
                RuleAppearance offered = offer();
                // Each sample draws its own choice in the current color; the pattern row keeps the
                // current weight and the weight row the current pattern.
                sample.BorderThickness = new Thickness(0, 0, 0, offered.Thickness);
                // The current one is drawn in the selection's own text color, which its fill is made for.
                bool onFill = offered == _ruleShown && TryFindResource("CutPaper") is true;
                sample.BorderBrush = RuleStyle.Brush(onFill && TryFindResource("SelectionFg") is SolidColorBrush words
                    ? offered with { Color = words.Color } : offered);
                choice.Tag = offered == _ruleShown ? "on" : null;
                MarkCurrent(choice, offered == _ruleShown);
            }
            // The current color wears the accent ring; the others keep ThemeSwatch's own.
            foreach (Button swatch in RuleColorRow.Children.OfType<Button>())
            {
                bool current = swatch.Background is SolidColorBrush b && b.Color == _ruleShown.Color;
                if (current) swatch.SetResourceReference(BorderBrushProperty, "PrimaryBrush");
                else swatch.ClearValue(BorderBrushProperty);
                MarkCurrent(swatch, current);
            }
        }

        /// <summary>The accent ring is all a sighted user needs; a screen reader hears "Current"
        /// as the item status of the chosen pattern, weight and color.</summary>
        private static void MarkCurrent(Button choice, bool current)
        {
            if (current) choice.SetResourceReference(AutomationProperties.ItemStatusProperty, "Str_Choice_Current");
            else choice.ClearValue(AutomationProperties.ItemStatusProperty);
        }

        private void RuleFlyout_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape) return;
            CloseRuleFlyout();
            FmtRuleBtn.Focus();
            e.Handled = true;
        }

        private void RuleMoreColors_Click(object sender, RoutedEventArgs e)
        {
            RuleAppearance shown = _ruleShown;
            CloseRuleFlyout();
            var dlg = new ColorPickerDialog(this, shown.Color);
            // Confirmed, not ShowDialog() == true: the close fade nulls DialogResult
            // (ColorPickerDialog.Confirmed doc).
            dlg.ShowDialog();
            if (dlg.Confirmed) PickRuleStyle(shown with { Color = dlg.SelectedColor });
        }

        private void RuleFlyoutInsert_Click(object sender, RoutedEventArgs e) => InsertRule_Click(sender, e);
    }
}
