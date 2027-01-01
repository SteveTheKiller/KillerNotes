using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using KillerFamily.Controls;
using KillerNotes.Controls;

namespace KillerNotes.Shell
{
    // The format bar's color and size dropdowns as family cards. The color card keeps its rows of
    // swatches, since a tile for each would cost a click, and gives them the card's labeled rows: Text and Highlight,
    // each a SwatchRow whose outline swatch is Auto or None and whose last button opens the full picker. The size card
    // is one labeled slider row. Both end with the same Docked/Floating and Minimize tiles the bar's own card shows,
    // where the old menus tacked two plain menu rows under a separator.
    public partial class MainWindow
    {
        // The text colors after the accent, and the highlights. The highlights are dark on purpose: text keeps
        // reading on them in the dark themes the app opens in.
        private static readonly Color[] TextSwatches =
        [
            Color.FromRgb(0xDD, 0x50, 0x4B), Color.FromRgb(0xE8, 0x96, 0x2C), Color.FromRgb(0x1E, 0xA5, 0x4C),
            Color.FromRgb(0x50, 0xAE, 0xE8), Color.FromRgb(0x9A, 0x9A, 0x9A),
        ];

        private static readonly Color[] HighlightSwatches =
        [
            Color.FromRgb(0x7A, 0x6A, 0x00), Color.FromRgb(0x0A, 0x5E, 0x2A), Color.FromRgb(0x08, 0x4D, 0x6E),
            Color.FromRgb(0x6E, 0x14, 0x14),
        ];

        /// <summary>Docked or Floating, and Minimize while the bar floats: the tiles every format bar card ends with.</summary>
        private List<CardTile> FormatBarPlacementTiles()
        {
            bool docked = FormatBarDocked;
            var tiles = new List<CardTile>
            {
                new(docked ? "" : "", Loc(docked ? "Str_ToolMenu_Floating" : "Str_ToolMenu_Docked"), "Alt+B",
                    ToggleFormatBarPlacement) { Id = "toolmenu", Icon = docked ? null : "pane-top" },
            };
            if (!docked)
                tiles.Add(new CardTile(_fmtMinimized ? "" : "",
                    Loc(_fmtMinimized ? "Str_Ctx_RestoreToolbar" : "Str_Ctx_MinimizeToolbar"), "F6",
                    () => ToggleFormatBar()) { Id = "minimize" });
            return tiles;
        }

        /// <summary>Rebuilds the color card for the selection: both rows ring the color it already has.</summary>
        private void FillColorCard()
        {
            NoteCards.Prepare(ColorPopup);
            var selection = Editor.Selection;
            Color? textColor = (KillerFamily.Theming.PaneColors.Find("TextBrush") as SolidColorBrush)?.Color;
            string? fg = selection.GetPropertyValue(TextElement.ForegroundProperty) is SolidColorBrush f
                ? (f.Color == textColor ? "" : SwatchRow.Hex(f.Color)) : null;
            object? back = selection.GetPropertyValue(TextElement.BackgroundProperty);
            string? bg = back == null ? "" : back is SolidColorBrush b ? SwatchRow.Hex(b.Color) : null;

            // Text: Auto, the accent, the fixed colors, then the picker.
            Color accent = (KillerFamily.Theming.PaneColors.Find("PrimaryBrush") as SolidColorBrush)?.Color ?? Colors.MediumPurple;
            var text = new SwatchRow { NoneName = Loc("Str_TT_Auto"), PickerName = Loc("Str_TT_MoreColors") };
            text.Show(TextSwatches.Prepend(accent), fg);
            NameSwatches(text);
            if (text.Children[1] is Button accentSwatch)
            {
                accentSwatch.ToolTip = Loc("Str_TT_AccentSwatch");
                AutomationProperties.SetName(accentSwatch, Loc("Str_TT_AccentSwatch"));
            }
            text.ColorChosen += hex =>
            {
                ColorPopup.IsOpen = false;
                // Colored runs store a concrete color; Auto writes the current theme text color back
                // (a theme-reactive reference cannot survive the XamlPackage).
                ApplyToSelection(TextElement.ForegroundProperty, hex.Length == 0
                    ? KillerFamily.Theming.PaneColors.Find("TextBrush") as Brush ?? Brushes.White
                    : new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)));
            };
            text.PickRequested += () => FgMore_Click(this, new RoutedEventArgs());

            // Highlight: None, the highlights, then the picker.
            var highlight = new SwatchRow { NoneName = Loc("Str_TT_None"), PickerName = Loc("Str_TT_MoreColors") };
            highlight.Show(HighlightSwatches, bg);
            NameSwatches(highlight);
            highlight.ColorChosen += hex =>
            {
                ColorPopup.IsOpen = false;
                ApplyToSelection(TextElement.BackgroundProperty,
                    hex.Length == 0 ? null : new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)));
            };
            highlight.PickRequested += () => BgMore_Click(this, new RoutedEventArgs());

            ColorPopup.Items.Add(CardBuilder.Labeled(Loc("Str_Lbl_TextColor"), text));
            ColorPopup.Items.Add(CardBuilder.Labeled(Loc("Str_Lbl_Highlight"), highlight));
            ColorPopup.Items.Add(new Separator());
            ColorPopup.Items.Add(NoteCards.Grid(ColorPopup, FormatBarPlacementTiles()));
        }

        /// <summary>Spoken names on a row's color swatches, "Red, DD504B" rather than a hex read out symbol by
        /// symbol (#22). The outline and the picker keep the names the row gave them.</summary>
        private static void NameSwatches(SwatchRow row)
        {
            foreach (var swatch in row.Children.OfType<Button>().Skip(1))
                if (swatch.Background is SolidColorBrush fill && swatch.ToolTip is string tip && tip.StartsWith("#", System.StringComparison.Ordinal))
                {
                    string name = SpokenColor.Name(fill.Color);
                    swatch.ToolTip = name;
                    AutomationProperties.SetName(swatch, name);
                }
        }

        /// <summary>The size card keeps its slider row from MainWindow.xaml and takes fresh placement tiles under it.</summary>
        private void FillFontSizeCard()
        {
            while (FontSizePopup.Items.Count > 1) FontSizePopup.Items.RemoveAt(FontSizePopup.Items.Count - 1);
            FontSizePopup.Items.Add(new Separator());
            FontSizePopup.Items.Add(NoteCards.Grid(FontSizePopup, FormatBarPlacementTiles()));
        }
    }
}
