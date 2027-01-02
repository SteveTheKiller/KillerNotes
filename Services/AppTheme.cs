using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace KillerNotes.Services
{
    /// <summary>
    /// KillerNotes' side of the family theme engine. ThemeManager.cs is the KillerUI template and
    /// is never edited here; everything particular to KillerNotes comes in through its hooks:
    /// the saved settings, the Black/Purple first run, the values in Themes/App, and the tokens
    /// KillerNotes' own views derive (the editor pane, the notes list, the mentions strip, the
    /// database rows).
    /// </summary>
    internal static class AppTheme
    {
        /// <summary>A small piece the app draws itself is square. In 98SE it keeps the rounding it always had there.</summary>
        internal static double Corner(double classic) => ThemeManager.Current == Theme.SE98 ? classic : 0;

        /// <summary>Call once before ThemeManager.Initialize or InitializeInstaller.</summary>
        internal static void Configure()
        {
            ThemeManager.GetSetting = App.GetSetting;
            ThemeManager.SetSetting = App.SetSetting;
            ThemeManager.SetDefaults(Theme.Black, dark: Accent.Green, light: Accent.Green, black: Accent.Purple, se98: Accent.Blue);
            ThemeManager.AppTokens = AppTokens;
            ThemeManager.AppDerivedTokens = AppDerivedTokens;
            // Trash Polka's background ink on every dialog, picker and tool window, not just the main window.
            Controls.ThemeMotif.EnableForAllWindows();
            // Dialog captions (Controls/DialogChrome.cs): the file picker's and ConfirmDialog's
            // title icon and wordmark come from here.
            Controls.DialogChrome.AppName = "KillerNotes";
            Controls.DialogChrome.WordmarkSplit = 6;
            Controls.DialogChrome.IconUri = new Uri("pack://application:,,,/Resources/kn-icon.ico");
            // The icon and the name in one piece, in the title bar, the dialogs and the cards.
            Controls.AppMark.Art = KillerFamily.Controls.WordmarkArt.Own;
        }

        /// <summary>
        /// Rewrites a saved theme name KillerNotes no longer uses before ThemeManager reads it.
        /// Ectoplasm and Malaise once held each other's palettes, so that swap is undone once, and
        /// the four surviving palette-lab IDs move to their permanent names. ThemeManager reads the
        /// two as Delirium in teal and purple, which they are now. Any other unknown name falls back
        /// to the first-run theme there.
        /// </summary>
        internal static void MigrateSavedTheme()
        {
            string? saved = ThemeManager.GetSetting("Theme");
            if (ThemeManager.GetSetting("ThemeNameSwapFixed") is null)
            {
                if (saved == "Ectoplasm") saved = "Malaise";
                else if (saved == "Malaise") saved = "Ectoplasm";
                ThemeManager.SetSetting("ThemeNameSwapFixed", "1");
            }
            string? migrated = saved switch
            {
                "Retro06" => "Malaise",
                "Retro10" or "CoffeeSignboard" => "Sepulchre",
                "Retro16" or "MovingQuickly" => "Delirium",
                "Retro24" or "MultiEthnic" => "Mourning",
                "Retro" => "Ectoplasm",
                "Earthy" => "Decay",
                _ => saved,
            };
            if (migrated is not null && migrated != ThemeManager.GetSetting("Theme"))
                ThemeManager.SetSetting("Theme", migrated);
        }

        private static string FileName(Theme theme) => theme == Theme.SE98 ? "98SE" : theme.ToString();

        // Before the family contract: KillerNotes' per-theme values, then its accent values, then
        // its defaults for whatever a theme left unsaid.
        private static void AppTokens(ResourceDictionary d, Theme theme, Accent accent)
        {
            Merge(d, $"Themes/App/{FileName(theme)}.xaml", overwrite: true);
            if (ThemeManager.SupportsAccents(theme))
                Merge(d, $"Themes/App/Accents/{FileName(theme)}/{accent}.xaml", overwrite: true);
            Merge(d, "Themes/App/Defaults.xaml", overwrite: false);

            // The notes list has no color of its own, so the window behind it shows. A theme that names one means a list
            // that is a pane, as KillerShell's. 98SE's is a white field.
            if (theme != Theme.SE98) d["ListPaneBrush"] = Frozen(Color.FromArgb(0, 0xFF, 0xFF, 0xFF));

            // KillerNotes' own layout tokens that follow a family brush. Set before the family
            // contract so its KillerShell defaults for the same names do not apply here.
            ThemeManager.Mirror(d, "BarEdgeBrush", "PaneBorderBrush");
            // The search field and the dialogs' text boxes take the darkest tone, SurfaceBrush, unless a theme states it.
            // A light theme's are the family's pale field, the same as its other text boxes and drop-downs.
            ThemeManager.Mirror(d, "SearchFieldBrush", d["MarkerBrush"] is SolidColorBrush ? "TextFieldBrush" : "SurfaceBrush");
            // The note counts and the lock's circle: the pane color, not a gray button's lighter fill, so
            // their dim text stays readable. 98SE's pane is white here, so its chip is button-face gray.
            ThemeManager.Mirror(d, "ChipBrush", theme == Theme.SE98 ? "SurfaceBrush" : "PaneBrush");
            // Every dialog's caption X is a floating block, so it rounds all four corners.
            ThemeManager.SetIfAbsent(d, "DialogCloseCornerRadius",
                d.Contains("SmallCornerRadius") ? d["SmallCornerRadius"] : new CornerRadius(0));
            // The main window's title icon keeps its own size and margin: TitleIcon* are the dialog
            // caption's, pinned to the band's top, and the main title block follows KillerPDF's instead.
            // In 98SE, whose icon fills the caption, both are the title bar's own (Controls/TitleBarSize.cs).
            ThemeManager.SetIfAbsent(d, "MainTitleIconSize", 27.0);
            ThemeManager.SetIfAbsent(d, "MainTitleIconMargin", new Thickness(0, 0, 7, 0));
        }

        // After the family contract: tokens built from family ones.
        private static void AppDerivedTokens(ResourceDictionary d, Theme theme, Accent accent)
        {
            bool flat = d.Contains("UseDialogCaption") && d["UseDialogCaption"] is bool f && f;

            // The mentions strip's shadow, cast up and to the left from the note's bottom-right
            // corner, at the pane shadow's opacity. Frozen, and null on a flat theme, for the same
            // reason the family pane shadow is.
            if (d["PaneShadowOpacity"] is double cso && cso > 0)
            {
                var cornerShadow = new DropShadowEffect
                { Color = Colors.Black, BlurRadius = 12, ShadowDepth = 3, Direction = 135, Opacity = cso };
                cornerShadow.Freeze();
                d["CornerShadowEffect"] = cornerShadow;
            }
            else d["CornerShadowEffect"] = null;

            // The mentions strip rounds only its top-left and bottom-right corners, and squares
            // off on a square theme.
            if (!d.Contains("MentionsCornerRadius"))
            {
                double r = d["SmallCornerRadius"] is CornerRadius mcr ? mcr.TopLeft : 0;
                d["MentionsCornerRadius"] = new CornerRadius(r, 0, r, 0);
            }

            // The icon of a format button while it is held. Its paper is ToolPressedFaceBrush, a shade of the bar, which
            // SelectionFg can't be read on where a theme's selection is pale. 98SE has the selection's own fill there.
            d["FormatHeldTextBrush"] = d[theme == Theme.SE98 ? "SelectionFg" : "TextBrush"];

            // The colored lines beside groups in the note list end square. 98SE's keep the ends they always had.
            double end = theme == Theme.SE98 ? 1.5 : 0;
            d["GroupLineTopCorners"] = new CornerRadius(end, end, 0, 0);
            d["GroupLineBottomCorners"] = new CornerRadius(0, 0, end, end);
            d["GroupLineBothCorners"] = new CornerRadius(end);

            // The strokes behind the names of notes and groups (Controls/NameOnStroke.cs). One without a color of its own has
            // the gray of the theme's buttons, and Light a dark one. Trash Polka's buttons are artwork, so its gray is made here.
            // The note counts beside the groups are square, too. 98SE has no strokes and keeps its round counts.
            d["CountCorners"] = new CornerRadius(theme == Theme.SE98 ? 7 : 0);
            if (theme != Theme.SE98)
            {
                d["PlainStrokeBrush"] = d["MarkerBrush"] is SolidColorBrush ? d["ChromeTextBrush"]
                    : d["OutlinedButtons"] is not true && d["SecondaryGrayBrush"] is SolidColorBrush gray ? gray : Frozen(PlainGray(d));
                d["TitleGroundBrush"] = d["ContentPaneBrush"] is SolidColorBrush { Color.A: < 255 } ? d["BackgroundBrush"] : d["ContentPaneBrush"];
            }

            // The ends of the sidebar's resize line fade in 98SE and are sharp everywhere else.
            d["SidebarGripFade"] = null;
            if (theme == Theme.SE98)
            {
                var ends = new LinearGradientBrush { StartPoint = GradientPoint.At(0, 0), EndPoint = GradientPoint.At(0, 1) };
                ends.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
                ends.GradientStops.Add(new GradientStop(Colors.Black, 0.045));
                ends.GradientStops.Add(new GradientStop(Colors.Black, 0.955));
                ends.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
                ends.Freeze();
                d["SidebarGripFade"] = ends;
            }

            // The editor pane's inner sunken ring sits PaneBevelInnerMargin inside its outer one.
            if (!d.Contains("ContentPaneInnerMargin"))
            {
                var cm = d["ContentPaneMargin"] is Thickness cpm ? cpm : new Thickness(0);
                var im = d["PaneBevelInnerMargin"] is Thickness pim ? pim : new Thickness(0);
                d["ContentPaneInnerMargin"] = new Thickness(
                    cm.Left + im.Left, cm.Top + im.Top, cm.Right + im.Right, cm.Bottom + im.Bottom);
            }

            // Overlays bleed back over the window frame's inset.
            if (!d.Contains("OverlayBleed"))
            {
                var fp = d["WindowFramePadding"] is Thickness wfp ? wfp : new Thickness(0);
                d["OverlayBleed"] = new Thickness(-fp.Left, -fp.Top, -fp.Right, -fp.Bottom);
            }

            // Caption pieces of KillerNotes' main window, graph window and tool windows.
            ThemeManager.SetIfAbsent(d, "CaptionAppGroupGap", new Thickness(0, 0, 6, 0));
            d["CaptionFontGlyphVisibility"] = flat ? Visibility.Collapsed : Visibility.Visible;
            d["CaptionDrawnGlyphVisibility"] = flat ? Visibility.Visible : Visibility.Collapsed;
            ThemeManager.Mirror(d, "CaptionPressedTextBrush", "SelectionFg");
            // 98SE's sunken cell parts the version from the rest of the footer.
            d["FooterVersionDividerVisibility"] = flat ? Visibility.Collapsed : Visibility.Visible;
            double toolCaptionHeight = d["TitleBarHeight"] is double toolHeight ? toolHeight : 36.0;
            // Title bands built in code. In 98SE they have the insets of every other dialog's caption.
            d["BuiltTitlePadding"] = flat ? d["DialogTitleBarPadding"] : new Thickness(14, 0, 0, 0);
            d["ToolWindowCloseMargin"] = flat ? new Thickness(0, 0, 2, 0) :
                new Thickness(0, 0, Math.Max(0, (toolCaptionHeight - 28.0) / 2), 0);

            // Surfaces of KillerNotes' own views.
            ThemeManager.Mirror(d, "GraphCanvasBrush", "BackgroundBrush");
            ThemeManager.Mirror(d, "SidePaneBrush", "BgFlyout");
            ThemeManager.Mirror(d, "SketchMenuSeparatorBrush", "CardBorderBrush");
            // The keyboard map's keys and buttons. They stay clean where the pane they match carries film grain (98SE).
            ThemeManager.Mirror(d, "KeyboardKeyBrush", "PaneBrush");
            // The calculator's = and Print keys under the mouse and held. Ink gets paler and full, never darker.
            bool ink = d["MarkerBrush"] is SolidColorBrush;
            d["KalcAccentHoverBrush"] = d[ink ? "OutlineHoverBrush" : "PrimaryBrush"];
            d["KalcAccentPressedBrush"] = d[ink ? "MarkerBrush" : "PrimaryPressedBrush"];

            // The selection in a note, in the preview and in an older version of a note. WPF draws it over the words there, so it is only as
            // strong as the words allow. The strength is in the color, because a pane brings its own brushes. 98SE keeps its own.
            d["EditorSelectionBrush"] = d["TextSelectionBrush"];
            d["ReadingSelectionBrush"] = SystemColors.HighlightBrush;
            d["ReadingSelectionOverlay"] = theme != Theme.SE98 && d["EditorSelectionOverlay"] is true;
            if (theme != Theme.SE98 && Controls.GrainTexture.PlainColor(d["TextSelectionBrush"]) is { } fill && d["TextBrush"] is SolidColorBrush words)
            {
                var grounds = new System.Collections.Generic.List<Color>();
                foreach (string key in new[] { "PaneBrush", "SidePaneBrush" })
                    if (Controls.GrainTexture.PlainColor(d[key]) is { A: 255 } ground) grounds.Add(ground);
                double most = d["EditorSelectionOpacity"] is double stated ? stated : 0.35;
                // With the words drawn on top of a solid selection (Shell/EditorSelectionText.cs), only a picture shows this one.
                double strength = d["EditorSelectionOverlay"] is true ? most : SelectionStrength(words.Color, fill, grounds, most, over: true);
                Brush Of(double opacity) => Frozen(Color.FromArgb((byte)Math.Round(255 * Math.Min(1, strength / opacity)), fill.R, fill.G, fill.B));
                d["EditorSelectionBrush"] = Of(most);
                d["ReadingSelectionBrush"] = Of(ReadingSelectionOpacity);
            }

            // The sidebar and header slots, which the Fonts dialog can override (Shell/Fonts.cs).
            // Killer Sans UI for the sidebar; at 18 for group and Trash headings too, except 98SE, which
            // keeps Killer Sans bold.
            ThemeManager.SetIfAbsent(d, "SidebarFont", UiFontStack.Family(new Uri("pack://application:,,,/"),
                "/KillerNotes;component/Fonts/#Killer Sans UI, Segoe UI"));
            ThemeManager.SetIfAbsent(d, "HeaderFont", HeaderFont(flat));
            ThemeManager.SetIfAbsent(d, "HeaderFontWeight", flat ? FontWeights.Bold : FontWeights.Normal);
            ThemeManager.SetIfAbsent(d, "HeaderFontSize", 18.0);
            ThemeManager.SetIfAbsent(d, "HeaderTextMargin", new Thickness(0, -1, 0, -1));

            // The soft text outline the picker rows in Controls/Controls.xaml use.
            if (!d.Contains("TextStroke"))
                d["TextStroke"] = new DropShadowEffect
                {
                    Color = Colors.Black, BlurRadius = 3, ShadowDepth = 0.8, Direction = 270, Opacity = 0.7,
                };

            // The note tab strip (Shell/NoteTabStrip.xaml). The divider between inactive tabs fades
            // out toward the top, so the tabs read as one strip that only splits near the card (#528);
            // 98SE keeps its solid frame. This is KillerUI's own definition: KillerNotes' copy of
            // ThemeManager predates it, so it is supplied here until that copy is brought up to date,
            // and a newer engine that sets it first wins.
            if (!d.Contains("TabDividerFadeBrush") && d.Contains("PaneEdgeBrush"))
            {
                if (!flat && d["PaneEdgeBrush"] is SolidColorBrush divider)
                {
                    var c = divider.Color;
                    var fade = new LinearGradientBrush { StartPoint = GradientPoint.At(0, 0), EndPoint = GradientPoint.At(0, 1) };
                    fade.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 0));
                    fade.GradientStops.Add(new GradientStop(c, 0.6));
                    fade.GradientStops.Add(new GradientStop(c, 1));
                    fade.Freeze();
                    d["TabDividerFadeBrush"] = fade;
                }
                else d["TabDividerFadeBrush"] = d["PaneEdgeBrush"];
            }
            // The strip flips this locally for bottom tabs; the theme's own value is the identity.
            ThemeManager.SetIfAbsent(d, "TabPlacementTransform", Transform.Identity);

            // The Databases dialog's rows (Services/DatabaseRowPalette.cs).
            DatabaseRowPalette.Complete(d);
            // The picked one looks like every other picked piece. 98SE keeps the fill it always had.
            if (d["CutPaper"] is true)
            {
                d["DatabaseSelectionBrush"] = d["SelectionBg"];
                d["DatabaseSelectionTextBrush"] = d["SelectionFg"];
            }
        }

        /// <summary>WPF's own for a selection in a document. The preview and Controls/HistoryDialog.xaml, which use ReadingSelectionBrush, have it.</summary>
        internal const double ReadingSelectionOpacity = 0.4;

        /// <summary>How strong a selection can be with its words still readable on every ground. Drawn over the words, it takes contrast
        /// from them too.</summary>
        internal static double SelectionStrength(Color words, Color fill, System.Collections.Generic.IReadOnlyCollection<Color> grounds, double most, bool over)
        {
            Color Under(Color c, double part) => Color.FromRgb((byte)Math.Round(fill.R * part + c.R * (1 - part)),
                (byte)Math.Round(fill.G * part + c.G * (1 - part)), (byte)Math.Round(fill.B * part + c.B * (1 - part)));
            bool Readable(double part)
            {
                foreach (Color ground in grounds)
                    if (ColorContrast.Contrast(over ? Under(words, part) : words, Under(ground, part)) < 4.6) return false;
                return true;
            }
            double strength = most;
            while (strength > 0.12 && !Readable(strength)) strength -= 0.01;
            return strength;
        }

        private static Color PlainGray(ResourceDictionary d)
        {
            var under = new System.Collections.Generic.List<(byte, byte, byte)>();
            foreach (string key in new[] { "BackgroundBrush", "PaneBrush", "ContentPaneBrush" })
                if (Controls.GrainTexture.PlainColor(d[key]) is { A: 255 } c) under.Add((c.R, c.G, c.B));
            var (r, g, b) = Controls.StrokeColor.Gray(under);
            return Color.FromRgb(r, g, b);
        }

        /// <summary>The group names' font.</summary>
        internal static FontFamily HeaderFont(bool flat) => UiFontStack.Family(new Uri("pack://application:,,,/"),
            flat ? "/KillerNotes;component/Fonts/#Killer Sans"
                 : "/KillerNotes;component/Fonts/#Killer Sans UI");

        private static void Merge(ResourceDictionary d, string path, bool overwrite)
        {
            ResourceDictionary source;
            try { source = new ResourceDictionary { Source = new Uri($"pack://application:,,,/{path}") }; }
            catch (IOException) { return; }   // no file for this theme or accent
            foreach (object key in source.Keys)
                if (overwrite || !d.Contains(key)) d[key] = source[key];
        }

        private static SolidColorBrush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}
