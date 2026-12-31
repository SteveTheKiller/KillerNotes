using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace KillerNotes.Shell
{
    // Visual keyboard for the F1 shortcuts overlay, ported from KillerPDF's
    // KeyboardMapOverlay.cs. The board is generated from the tables below (one source
    // of truth) and every brush is wired with SetResourceReference so theme switches
    // repaint live. Category colors are the KnCat* theme brushes; keycap faces ride
    // KeyboardKeyBrush / CardBorderBrush / TextBrush, so the board always looks native to
    // the active theme. Holding a real Ctrl / Shift previews that layer.
    // Where the theme cuts its pieces from paper, the keys, the groups' names and the choice between list and keyboard
    // are the kit's (Controls/PaperKey.cs, SlideSwitch.cs). 98SE and a contrast theme have the plain keys below.
    public partial class MainWindow
    {
        private enum KbLayer { Base, Ctrl, CtrlShift, Alt, AltShift }

        private KbLayer _kbLayer = KbLayer.Base;
        private bool _kbBuilt;
        private TextBlock? _kbDetail;
        private TextBlock? _kbHoverAct;   // caption of the key under the mouse
        private string? _kbHoverId;
        private string? _kbFocusId;       // the key with the keyboard on it
        private bool _kbPaper;            // the board has keys of cut paper, in the colors of the theme it was built in
        private bool _ksOld = true;       // the list's rows are built when it is shown
        private Controls.SlideSwitch? _ksSwitch;
        private RadioButton? _ksListChoice, _ksKeyboardChoice;
        private readonly Dictionary<string, (Border Cap, TextBlock? Act, Rectangle? Bar)> _kbKeys = [];
        private readonly Dictionary<KbLayer, Button> _kbLayerBtns = [];

        private const string KsViewSetting = "ShortcutView";   // "list" (default) | "keyboard"

        // Physical layout (same board as KillerPDF's). (id, cap text, width units);
        // id "" = spacer. Numpad omitted. The arrow/backspace/menu caps are literal
        // Unicode on purpose - common BMP chars round-trip fine through the tooling;
        // only PUA icon-font glyphs need char-cast escapes (family rule).
        private static readonly (string Id, string Cap, double W)[][] KbRows =
        [
            [("Esc","Esc",1), ("","",0.8), ("F1","F1",1),("F2","F2",1),("F3","F3",1),("F4","F4",1), ("","",0.6),
             ("F5","F5",1),("F6","F6",1),("F7","F7",1),("F8","F8",1), ("","",0.6),
             ("F9","F9",1),("F10","F10",1),("F11","F11",1),("F12","F12",1)],
            [("Grave","`",1),("D1","1",1),("D2","2",1),("D3","3",1),("D4","4",1),("D5","5",1),("D6","6",1),
             ("D7","7",1),("D8","8",1),("D9","9",1),("D0","0",1),("Minus","-",1),("Equals","=",1),("Back","⌫",2),
             ("","",0.6), ("Ins","Ins",1),("Home","Home",1),("PgUp","PgUp",1)],
            [("Tab","Tab",1.5),("Q","Q",1),("W","W",1),("E","E",1),("R","R",1),("T","T",1),("Y","Y",1),("U","U",1),
             ("I","I",1),("O","O",1),("P","P",1),("LBr","[",1),("RBr","]",1),("Bslash","\\",1.5),
             ("","",0.6), ("Del","Del",1),("End","End",1),("PgDn","PgDn",1)],
            [("Caps","Caps",1.8),("A","A",1),("S","S",1),("D","D",1),("F","F",1),("G","G",1),("H","H",1),("J","J",1),
             ("K","K",1),("L","L",1),("Semi",";",1),("Quote","'",1),("Enter","Enter",2.2)],
            [("Shift","Shift",2.3),("Z","Z",1),("X","X",1),("C","C",1),("V","V",1),("B","B",1),("N","N",1),("M","M",1),
             ("Comma",",",1),("Period",".",1),("Slash","/",1),("RShift","Shift",2.7),
             ("","",1.6), ("Up","↑",1)],
            [("Ctrl","Ctrl",1.5),("Win","Win",1.2),("Alt","Alt",1.5),("Space","",6.8),("RAlt","Alt",1.5),("Menu","☰",1),("RCtrl","Ctrl",1.5),
             ("","",0.6), ("Left","←",1),("Down","↓",1),("Right","→",1)],
        ];

        private static readonly (KbLayer Layer, string Caption)[] KbLayerButtons =
        [
            (KbLayer.Base, "BASE"), (KbLayer.Ctrl, "CTRL"), (KbLayer.CtrlShift, "CTRL+SHIFT"),
            (KbLayer.Alt, "ALT"), (KbLayer.AltShift, "ALT+SHIFT"),
        ];

        // Modifier keycaps that light up per layer (they define it rather than carry a binding).
        // Alt lights BOTH Alt caps even though only the left one is a real Alt on international
        // layouts - AltGr is a right Alt that Windows reports as Ctrl+Alt, and the Alt bindings
        // deliberately refuse Ctrl so AltGr keeps typing accented characters. Lighting the cap
        // is a drawing, not a promise about AltGr.
        private static readonly Dictionary<KbLayer, string[]> KbLayerMods = new()
        {
            [KbLayer.Base] = [],
            [KbLayer.Ctrl] = ["Ctrl", "RCtrl"],
            [KbLayer.CtrlShift] = ["Ctrl", "RCtrl", "Shift", "RShift"],
            [KbLayer.Alt] = ["Alt", "RAlt"],
            [KbLayer.AltShift] = ["Alt", "RAlt", "Shift", "RShift"],
        };

        private static string KbSectionKeyFor(string cat) => cat switch
        {
            "File" => "Str_Sec_File", "Note" => "Str_Sec_Notes", "Format" => "Str_Sec_Format",
            "View" => "Str_Sec_View", "Search" => "Str_Sec_Search", "Edit" => "Str_Sec_Edit", _ => "Str_Sec_Help",
        };

        // ---- View toggle (LIST / KEYBOARD) ----

        private void KsViewList_Click(object sender, RoutedEventArgs e) => ApplyShortcutView(keyboard: false, persist: true);
        private void KsViewKeyboard_Click(object sender, RoutedEventArgs e) => ApplyShortcutView(keyboard: true, persist: true);

        /// <summary>Shows the list or the keyboard inside the shortcuts card. Called on
        /// every overlay open with the persisted choice, and by the two toggle captions.</summary>
        private void ApplyShortcutView(bool keyboard, bool persist = false)
        {
            if (keyboard && !_kbBuilt) BuildKeyboardView();
            if (!keyboard && _ksOld) BuildShortcutRows();
            bool cut = Controls.PaperKey.Cut(this);
            ShortcutListHost.Visibility    = keyboard ? Visibility.Collapsed : Visibility.Visible;
            ShortcutKeyboardHost.Visibility = keyboard ? Visibility.Visible : Visibility.Collapsed;
            ShowViewSwitch(cut, keyboard);   // after them: it compares what is picked with what is shown
            // The list is wide enough for both columns. Paper keys are a little larger than plain ones.
            ShortcutCardGrid.MaxWidth       = keyboard ? cut ? 1180 : 1000 : cut ? 760 : 680;
            // The LIST is fifty rows and wants every pixel, so it stretches and scrolls. The
            // KEYBOARD is a fixed block about 420px tall, and stretching it left the card running
            // the full height of the window with the board stranded at the top over a large empty
            // field - which is what the overlay was doing on a tall window (2026-08-25).
            // Center sizes the card to the board instead. A window too short for the board still
            // works: a centered child is arranged at min(desired, available), so the scroller
            // inside gets the full height and scrolls rather than clipping.
            ShortcutCardGrid.VerticalAlignment = keyboard ? VerticalAlignment.Center : VerticalAlignment.Stretch;
            KsViewListBtn.SetResourceReference(ForegroundProperty, keyboard ? "MutedTextBrush" : "PrimaryBrush");
            KsViewKeyboardBtn.SetResourceReference(ForegroundProperty, keyboard ? "PrimaryBrush" : "MutedTextBrush");
            if (keyboard) SetKbLayer(KbLayer.Base);
            if (persist) App.SetSetting(KsViewSetting, keyboard ? "keyboard" : "list");
            if (_overlayFocus.ActiveOverlay == ShortcutsOverlay) FocusKeyboardOverlay();
        }

        private void ApplyPersistedShortcutView() =>
            ApplyShortcutView(App.GetSetting(KsViewSetting) == "keyboard");

        /// <summary>List or keyboard is one sliding switch where the theme cuts its pieces from paper, in the place of the two words.</summary>
        private void ShowViewSwitch(bool cut, bool keyboard)
        {
            if (KsViewListBtn.Parent is not StackPanel words || words.Parent is not Grid head) return;
            if (_ksSwitch == null)
            {
                if (!cut) return;
                RadioButton Choice(string caption, bool map, string label, string keys)
                {
                    var choice = new RadioButton { GroupName = "KsView" };
                    choice.SetResourceReference(ContentControl.ContentProperty, caption);
                    // A screen reader picks it without a click.
                    choice.Checked += (_, _2) => { if (ShortcutKeyboardHost.Visibility == Visibility.Visible != map) ApplyShortcutView(map, persist: true); };
                    DescribeSurface(choice, label, keys);
                    return choice;
                }
                _ksListChoice = Choice("Str_KS_ViewList", false, "Str_KS_ShowList", "Ctrl+Shift+F1");
                _ksKeyboardChoice = Choice("Str_KS_ViewKeyboard", true, "Str_KS_ShowKeyboard", "Ctrl+Shift+F2");
                _ksSwitch = new Controls.SlideSwitch
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _ksListChoice, _ksKeyboardChoice } },
                };
                Grid.SetColumn(_ksSwitch, Grid.GetColumn(words));
                head.Children.Add(_ksSwitch);
            }
            (keyboard ? _ksKeyboardChoice : _ksListChoice)!.IsChecked = true;
            _ksSwitch.Visibility = cut ? Visibility.Visible : Visibility.Collapsed;
            words.Visibility = cut ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>The list and the board are built again when they are next shown, or now if they are on the screen. Their pieces
        /// have the colors of the theme and the words of the language they were made in.</summary>
        private void RenewShortcutViews()
        {
            _ksOld = true;
            _kbBuilt = false;
            if (ShortcutsOverlay.Visibility == Visibility.Visible)
                ApplyShortcutView(keyboard: ShortcutKeyboardHost.Visibility == Visibility.Visible);
        }

        // ---- Board construction (once, lazily) ----

        private void BuildKeyboardView()
        {
            _kbBuilt = true;
            _kbPaper = Controls.PaperKey.Cut(this);
            var host = ShortcutKeyboardHost;
            host.Children.Clear();
            _kbKeys.Clear();
            _kbLayerBtns.Clear();

            // Layer captions row.
            var layerRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            foreach (var (layer, caption) in KbLayerButtons)
            {
                var b = new Button
                {
                    Content = caption, FontSize = 11,
                    Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 8, 0),
                    BorderThickness = new Thickness(1), Cursor = Cursors.Hand,
                    FocusVisualStyle = null, Style = (Style)FindResource("KeyMapLayerButton"),
                };
                b.SetResourceReference(FontFamilyProperty, "UiFont");
                b.SetResourceReference(BackgroundProperty, "KeyboardKeyBrush");
                b.SetResourceReference(ForegroundProperty, "MutedTextBrush");
                b.SetResourceReference(BorderBrushProperty, "CardBorderBrush");
                var l = layer;
                b.Click += (_, _2) => SetKbLayer(l);
                _kbLayerBtns[layer] = b;
                layerRow.Children.Add(b);
            }
            var hint = new TextBlock
            {
                Text = Loc("Str_KS_HoldHint"),
                FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0),
            };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "DimTextBrush");
            layerRow.Children.Add(hint);
            host.Children.Add(layerRow);
            if (_kbPaper)
            {
                // Every group with a key on some layer, so the row stays as it is while the layers change.
                var groups = Controls.PaperKey.Groups(this, ShortcutCatOrder
                    .Where(cat => KbMap.Values.Any(layer => layer.Values.Any(key => key.Cat == cat)))
                    .Select(cat => (Loc(KbSectionKeyFor(cat)), "KnCat" + cat)));
                groups.Margin = new Thickness(0, 0, 0, 8);
                host.Children.Add(groups);
            }

            // The board. A DownOnly Viewbox keeps it fitting smaller windows without scrollbars.
            double U = _kbPaper ? Controls.PaperKey.Unit : 46;   // one key unit incl. its 4px gap
            var board = new StackPanel();
            foreach (var row in KbRows)
            {
                var r = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
                foreach (var (id, cap, w) in row)
                {
                    if (id.Length == 0) { r.Children.Add(new Border { Width = U * w }); continue; }
                    if (_kbPaper)
                    {
                        // SetKbLayer puts the paper key of the layer in. This one stays, so the keyboard stays on it.
                        var place = new KeyCap { Margin = new Thickness(0, 0, Controls.PaperKey.Gap, 0) };
                        KbReadOut(place, id);
                        _kbKeys[id] = (place, null, null);
                        r.Children.Add(place);
                        continue;
                    }
                    var capText = new TextBlock
                    {
                        Text = cap,
                        FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 0, 0),
                    };
                    capText.SetResourceReference(TextBlock.FontFamilyProperty, "UiFont");
                    capText.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                    var act = new TextBlock
                    {
                        FontSize = 8.5, HorizontalAlignment = HorizontalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis, Visibility = Visibility.Collapsed,
                        RenderTransform = new TranslateTransform(),
                    };
                    var actHost = new Border   // clips the caption so it can marquee on hover
                    {
                        ClipToBounds = true, VerticalAlignment = VerticalAlignment.Bottom,
                        Margin = new Thickness(2, 0, 2, 5), Child = act,
                    };
                    var bar = new Rectangle
                    {
                        Height = 3, VerticalAlignment = VerticalAlignment.Bottom, RadiusX = Services.AppTheme.Corner(1.5), RadiusY = Services.AppTheme.Corner(1.5),
                        Margin = new Thickness(3, 0, 3, 0), Visibility = Visibility.Collapsed,
                    };
                    var inner = new Grid();
                    inner.Children.Add(capText);
                    inner.Children.Add(actHost);
                    inner.Children.Add(bar);
                    var key = new KeyCap
                    {
                        Width = U * w - 4, Height = 44, CornerRadius = new CornerRadius(Services.AppTheme.Corner(4)),
                        BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 4, 0),
                        Child = inner,
                    };
                    key.SetResourceReference(Border.BackgroundProperty, "KeyboardKeyBrush");
                    key.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
                    // Hover: the keycap lifts a few pixels (killertools.net card behavior).
                    var lift = new TranslateTransform();
                    key.RenderTransform = lift;
                    string keyId = id;
                    KbReadOut(key, id);
                    key.MouseEnter += (_, _2) =>
                    {
                        _kbHoverAct = act;
                        if (KbMap[_kbLayer].ContainsKey(keyId))   // only bound keys lift
                        {
                            lift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-3, Controls.Anim.Length(Controls.Anim.LiftMs)));
                            KbMarqueeStart(act);   // a cut-off caption scrolls, marquee-style
                        }
                    };
                    key.MouseLeave += (_, _2) =>
                    {
                        _kbHoverAct = null;
                        lift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, Controls.Anim.Length(Controls.Anim.LowerMs)));
                        KbMarqueeStop(act);
                    };
                    _kbKeys[id] = (key, act, bar);
                    r.Children.Add(key);
                }
                board.Children.Add(r);
            }
            host.Children.Add(new Viewbox
            {
                Child = board, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Center,
            });

            _kbDetail = new TextBlock
            {
                Text = " ", FontSize = 12.5,
                Margin = new Thickness(2, 10, 0, 0), Height = 18,
            };
            _kbDetail.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush");
            host.Children.Add(_kbDetail);
        }

        /// <summary>The line under the board says what the key under the pointer does, or the one with the keyboard on it.</summary>
        private void KbReadOut(KeyCap key, string id)
        {
#if NET48
            // The kit's ring reaches only controls by itself, and WPF's dotted line hardly shows here.
            key.FocusVisualStyle = KillerFamily.Accessibility.AccessibleControls.FocusStyleFor(key);
#endif
            key.MouseEnter += (_, _2) => { _kbHoverId = id; KbShowDetail(id); };
            key.MouseLeave += (_, _2) =>
            {
                _kbHoverId = null;
                KbShowDetail(_kbFocusId);   // back to the key with the keyboard on it, if there is one
            };
            key.GotKeyboardFocus += (_, _2) => { _kbFocusId = id; KbShowDetail(id); };
            key.LostKeyboardFocus += (_, _2) =>
            {
                _kbFocusId = null;
                key.Focusable = KbMap[_kbLayer].ContainsKey(id);
                KbShowDetail(_kbHoverId);
            };
        }

        // What a paper key says where the action's own name is too long for it. These are the names the same actions have on the
        // cards, so every language has them.
        private static readonly Dictionary<string, string> KbShort = new()
        {
            ["Str_Kb_Preview"] = "Str_Card_Preview", ["Str_Kb_Export"] = "Str_Card_Export", ["Str_Kb_DeleteNote"] = "Str_Btn_Delete",
            ["Str_Kb_Graph"] = "Str_Card_Graph", ["Str_Kb_Tag"] = "Str_Search_FilterTag", ["Str_KS_Rename"] = "Str_Card_Rename",
            ["Str_KS_Replace"] = "Str_Btn_Replace", ["Str_KS_SketchPad"] = "Str_KS_SecSketch",
            ["Str_KS_Esc"] = "Str_Sys_Close", ["Str_KS_NewGroup"] = "Str_Ctx_NewGroup", ["Str_KS_NewSubgroup"] = "Str_Card_Subgroup",
            ["Str_KS_ManageTags"] = "Str_Card_Tags", ["Str_KS_GroupColor"] = "Str_Ctx_GroupColor", ["Str_KS_TitleColor"] = "Str_Ctx_TitleColor",
            ["Str_KS_Link"] = "Str_Card_Link", ["Str_KS_OpenFiles"] = "Str_Btn_Open", ["Str_KS_Mono"] = "Str_Card_Code",
            ["Str_KS_ConvertList"] = "Str_Card_List",["Str_KS_Syntax"] = "Str_Card_Syntax",
            ["Str_KS_Spell"] = "Str_Card_Spelling", ["Str_KS_Theme"] = "Str_TT_Theme", ["Str_KS_ToolMenu"] = "Str_Kb_FormatBar",
            ["Str_KS_ShowList"] = "Str_KS_ViewList", ["Str_KS_ShowKeyboard"] = "Str_KS_ViewKeyboard", ["Str_KS_ConvertFormat"] = "Str_Btn_Convert",
            ["Str_Ctx_NewMarkdownNote"] = "Str_Card_Markdown", ["Str_Ctx_ImportFolder"] = "Str_Card_Import", ["Str_Ctx_NewNoteInGroup"] = "Str_Card_NewNote",
            ["Str_Ctx_RenameGroup"] = "Str_Card_Rename", ["Str_Ctx_DailyGroup"] = "Str_Card_Daily",
            ["Str_Ctx_TemplatesGroup"] = "Str_Card_Templates", ["Str_Ctx_SaveAsTemplate"] = "Str_Card_Template", ["Str_Ctx_DuplicateNote"] = "Str_Card_Duplicate",
            ["Str_Ctx_TitleColorReset"] = "Str_Ctx_GroupColorReset", ["Str_Ctx_ShareNote"] = "Str_Card_Share", ["Str_Btn_Install"] = "Str_Btn_DoInstall",
            ["Str_Ctx_TblRowAbove"] = "Str_Card_RowAbove", ["Str_Ctx_TblRowBelow"] = "Str_Card_RowBelow",
            ["Str_Ctx_TblColLeft"] = "Str_Card_ColLeft", ["Str_Ctx_TblColRight"] = "Str_Card_ColRight", ["Str_TableStyle_Title"] = "Str_Card_TableStyle",
            ["Str_Dict_PlayPause"] = "Str_Card_Play", ["Str_Dict_EditRec"] = "Str_Card_EditRec", ["Str_Dict_SaveAs"] = "Str_Card_SaveAs",
            ["Str_Dict_CopyFile"] = "Str_Card_CopyFile", ["Str_Fonts_Reset"] = "Str_Card_EditResetShort", ["Str_TT_CollapseMentions"] = "Str_Kb_HideMentions",
            ["Str_TT_FontSize"] = "Str_Sys_Size", ["Str_TT_TextColor"] = "Str_Card_Color", ["Str_TT_InsertImage"] = "Str_SketchCard_Image",
            ["Str_TT_Lock"] = "Str_Settings_Lock", ["Str_TT_SidebarReplace"] = "Str_Btn_Replace",
            ["Str_TT_SortAlphaOff"] = "Str_Sort_Title", ["Str_TT_SortCustom"] = "Str_Sort_Custom",
        };

        // And where even that is too long in a language.
        private static readonly Dictionary<string, string> KbShorter = new()
        {
            ["Str_Kb_FormatBar"] = "Str_Card_Format", ["Str_KS_ToolMenu"] = "Str_Card_Format", ["Str_KS_ConvertFormat"] = "Str_Card_Format",
            ["Str_KS_Organize"] = "Str_GraphCard_Groups", ["Str_Ctx_SubTop"] = "Str_Card_Subgroup",
            ["Str_Ctx_EmptyTrash"] = "Str_Kb_Trash", ["Str_TT_Databases"] = "Str_Db_Title", ["Str_Kb_Rule"] = "Str_SketchCard_Line",
            ["Str_Kb_Bullets"] = "Str_Card_List", ["Str_Kb_Numbered"] = "Str_Card_List",
            ["Str_Lock_Now"] = "Str_Settings_Lock", ["Str_KS_GroupColor"] = "Str_Card_Color",
            ["Str_TT_SortCustom"] = "Str_KS_SortCycle_Key", ["Str_Kb_Preview"] = "Str_GraphCard_Show",
            ["Str_Kb_AlignL"] = "Str_Sidebar_Left", ["Str_Kb_AlignR"] = "Str_Sidebar_Right", ["Str_Kb_CtxMenu"] = "Str_Card_Actions",
            ["Str_Ctx_DailyGroup"] = "Str_Bk_Daily", ["Str_KS_ManageTags"] = "Str_Search_FilterTag", ["Str_Ctx_Tags"] = "Str_Search_FilterTag",
        };

        /// <summary>What a paper key can say, the best first: the action's name, or a short one where it has one. A short one that no
        /// card has, or that all Killer apps share, stands beside the long one in the language file, under the same name with _Key
        /// behind it. Only a language whose word is still wider than the key has a third one, with _Short behind it. The line under the
        /// board always has the whole name.</summary>
        private IEnumerable<string> KbKeyWords(string label)
        {
            yield return label switch
            {
                "Str_KS_Calc" => "Killculator",   // a name, the same in every language
                "Str_TT_FindCase" => "Aa",        // as on the find bar
                "Str_KS_ShowList" or "Str_KS_ShowKeyboard" => KbSentence(Loc(KbShort[label])),   // the switch has them in capitals, which are wider
                _ => (TryFindResource(label + "_Key") as string ?? Loc(KbShort.TryGetValue(label, out var brief) ? brief : label)).TrimEnd('.', '…', ' '),
            };
            if (TryFindResource(label + "_Short") is string own) yield return own;
            if (KbShorter.TryGetValue(label, out var briefer)) yield return Loc(briefer);
        }

        /// <summary>LISTE as Liste, by the rules of the app's language: Turkish keeps its dot.</summary>
        private static string KbSentence(string words)
        {
            var culture = System.Globalization.CultureInfo.GetCultureInfo(Services.LocaleManager.LanguageTag);
            return words.Length == 0 ? words : words.Substring(0, 1) + words.Substring(1).ToLower(culture);
        }

        /// <summary>The layer's paper keys. A Ctrl, Shift or Alt key that is held for it has the selection's color.</summary>
        private void PaintPaperKeys(Dictionary<string, (string Cat, string Label)> map)
        {
            int place = 0;
            foreach (var (id, cap, w) in KbRows.SelectMany(row => row).Where(key => key.Id.Length > 0))
            {
                var on = _kbKeys[id].Cap;
                bool lit = map.TryGetValue(id, out var b);
                string spoken = lit ? KbSpoken(_kbLayer, id) + "   " + Loc(b.Label) : "";
                place++;
                Controls.PaperKey key;
                if (lit)
                {
                    var tries = KbKeyWords(b.Label).Select(words => Controls.PaperKey.Key(this, cap, w, place, words, "KnCat" + b.Cat, spoken: spoken)).ToList();
                    key = tries.FirstOrDefault(one => one.WordSize >= Controls.PaperKey.Smallest) ?? tries.OrderByDescending(one => one.WordSize).First();
                }
                else key = Controls.PaperKey.Key(this, cap, w, place, held: Array.IndexOf(KbLayerMods[_kbLayer], id) >= 0, spoken: spoken);
                key.Margin = new Thickness(0);
                on.Child = key;
                on.Focusable = lit || id == _kbFocusId;   // as on the plain board
                System.Windows.Automation.AutomationProperties.SetName(on, spoken);
            }
            KbShowDetail(_kbHoverId ?? _kbFocusId);
        }

        private void KbShowDetail(string? id)
        {
            if (_kbDetail is null) return;
            if (id is not null && KbMap[_kbLayer].TryGetValue(id, out var b))
                _kbDetail.Text = $"{Loc(KbSectionKeyFor(b.Cat))} :: {Loc(b.Label)}";
            else _kbDetail.Text = " ";
        }

        /// <summary>The shortcut in words, such as Ctrl+Shift+N. A cap with a picture on it goes by its name.</summary>
        private static string KbSpoken(KbLayer layer, string id)
        {
            string cap = KbRows.SelectMany(row => row).First(key => key.Id == id).Cap;
            if (cap.Length == 0 || cap[0] > '~') cap = id;
            return string.Join("+", KbLayerMods[layer].Where(mod => mod[0] != 'R').Append(cap));
        }

        /// <summary>A key on the board. A plain Border has no automation peer, so a lit key would never reach a screen reader.</summary>
        private sealed class KeyCap : Border
        {
#if NET48 || WINDOWS
            protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() =>
                new Peer(this);

            // Read as a whole. The paper key in it would say the same once more.
            private sealed class Peer(KeyCap key) : System.Windows.Automation.Peers.FrameworkElementAutomationPeer(key)
            {
                protected override List<System.Windows.Automation.Peers.AutomationPeer>? GetChildrenCore() => null;
            }
#else
            protected override Avalonia.Automation.Peers.AutomationPeer OnCreateAutomationPeer() =>
                new Peer(this);

            private sealed class Peer(KeyCap key) : Avalonia.Automation.Peers.ControlAutomationPeer(key)
            {
                protected override IReadOnlyList<Avalonia.Automation.Peers.AutomationPeer>? GetChildrenCore() => null;
            }
#endif
        }

        // ---- Caption marquee (hover a lit key whose caption is cut off) ----

        /// <summary>Scrolls a truncated caption back and forth inside its clipped host while
        /// the key is hovered. No-op when the full text already fits.</summary>
        private void KbMarqueeStart(TextBlock act)
        {
            // The line under the keyboard has the whole caption, also while nothing moves.
            if (!Controls.Anim.Enabled || act.Visibility != Visibility.Visible || act.Parent is not Border host) return;
            // Measure with a probe TextBlock, NOT FormattedText: the probe inherits the same
            // text formatting mode as the live control, so its width matches what actually
            // renders (FormattedText under-reports by a couple of pixels).
            var probe = new TextBlock
            {
                Text = act.Text, FontFamily = act.FontFamily, FontSize = act.FontSize,
                FontStyle = act.FontStyle, FontWeight = act.FontWeight, FontStretch = act.FontStretch,
            };
            TextOptions.SetTextFormattingMode(probe, TextOptions.GetTextFormattingMode(act));
            probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double over = probe.DesiredSize.Width - host.ActualWidth;
            if (over <= 0.5) return;
            // Reparent the caption into a Canvas for the ride: a Canvas measures children
            // with infinite space, so the TextBlock escapes WPF's layout clip and renders
            // the whole caption; the host border clips the viewport. (Arranged directly in
            // the too-small host, the TextBlock is clipped to its slot BEFORE the transform
            // runs, so the animation just slides a pre-cut snapshot.)
            double h = act.ActualHeight;
            act.TextTrimming = TextTrimming.None;
            host.Child = null;
            var cv = new Canvas { Height = h };
            cv.Children.Add(act);
            Canvas.SetLeft(act, 0);
            Canvas.SetTop(act, 0);
            host.Child = cv;
            if (act.RenderTransform is not TranslateTransform tt) return;
            tt.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(0, -over, Controls.Anim.Length(Math.Max(600, over * 40)))
                { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(350) });
        }

        private void KbMarqueeStop(TextBlock act)
        {
            if (act.RenderTransform is TranslateTransform tt)
            {
                tt.BeginAnimation(TranslateTransform.XProperty, null);
                tt.X = 0;
            }
            act.TextTrimming = TextTrimming.CharacterEllipsis;
            if (act.Parent is Canvas cv && cv.Parent is Border host)
            {
                cv.Children.Clear();
                host.Child = act;   // back to the plain centered, ellipsized layout
            }
        }

        // ---- Layer painting ----

        private void SetKbLayer(KbLayer layer)
        {
            _kbLayer = layer;
            if (!_kbBuilt) return;
            var map = KbMap[layer];
            if (_kbPaper) { PaintPaperKeys(map); PaintKbLayerButtons(); return; }
            foreach (var kv in _kbKeys)   // no KeyValuePair deconstruction on net48
            {
                var (cap, act, bar) = (kv.Value.Cap, kv.Value.Act!, kv.Value.Bar!);
                if (map.TryGetValue(kv.Key, out var b))
                {
                    cap.SetResourceReference(Border.BorderBrushProperty, "KnCat" + b.Cat);
                    bar.SetResourceReference(Shape.FillProperty, "KnCat" + b.Cat);
                    bar.Visibility = Visibility.Visible;
                    act.Text = Loc(b.Label);
                    act.SetResourceReference(TextBlock.ForegroundProperty, "KnCat" + b.Cat);
                    act.Visibility = Visibility.Visible;
                    cap.Focusable = true;
                    System.Windows.Automation.AutomationProperties.SetName(cap, KbSpoken(layer, kv.Key) + "   " + act.Text);
                }
                else
                {
                    cap.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
                    bar.Visibility = Visibility.Collapsed;
                    act.Visibility = Visibility.Collapsed;
                    cap.Focusable = kv.Key == _kbFocusId;   // holding Ctrl for a look at its layer doesn't throw the keyboard out of the board
                    System.Windows.Automation.AutomationProperties.SetName(cap, "");
                }
            }
            KbShowDetail(_kbHoverId ?? _kbFocusId);
            // Modifier caps that define the layer glow accent; the captions follow suit.
            string[] allMods = ["Ctrl", "RCtrl", "Shift", "RShift", "Alt", "RAlt"];
            foreach (var m in allMods)
                if (_kbKeys.TryGetValue(m, out var vis))
                    vis.Cap.SetResourceReference(Border.BorderBrushProperty,
                        Array.IndexOf(KbLayerMods[layer], m) >= 0 ? "PrimaryBrush" : "CardBorderBrush");
            PaintKbLayerButtons();
            // Layer changed while a key is hovered (holding Ctrl / Shift): restart that
            // key's marquee for its NEW caption - MouseEnter alone never re-fires.
            // Deferred one layout pass so the caption reflects the new layer first.
            if (_kbHoverAct is not null && _kbHoverId is not null)
            {
                KbMarqueeStop(_kbHoverAct);
                KbShowDetail(_kbHoverId);
                var act = _kbHoverAct;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (ReferenceEquals(act, _kbHoverAct)) KbMarqueeStart(act);
                }), System.Windows.Threading.DispatcherPriority.Loaded);
            }
        }

        private void PaintKbLayerButtons()
        {
            foreach (var kv in _kbLayerBtns)   // no KeyValuePair deconstruction on net48
            {
                kv.Value.Tag = kv.Key == _kbLayer ? "on" : null;
                kv.Value.SetResourceReference(ForegroundProperty, kv.Key == _kbLayer ? "OnTextBrush" : "MutedTextBrush");
                kv.Value.SetResourceReference(BorderBrushProperty, kv.Key == _kbLayer ? "PrimaryBrush" : "CardBorderBrush");
            }
        }

        /// <summary>Maps the live modifier state to a layer while the keyboard view shows -
        /// called from the Preview key handlers so holding Ctrl / Shift previews that layer.</summary>
        private void KbSyncLayerFromModifiers()
        {
            if (!_kbBuilt || ShortcutKeyboardHost.Visibility != Visibility.Visible) return;
            var m = Keyboard.Modifiers;
            // Ctrl first, so AltGr (which Windows reports as Ctrl+Alt) previews the Ctrl layer
            // rather than the Alt one - matching which layer its keystrokes can actually reach.
            var layer = m.HasFlag(ModifierKeys.Control) && m.HasFlag(ModifierKeys.Shift) ? KbLayer.CtrlShift
                      : m.HasFlag(ModifierKeys.Control) ? KbLayer.Ctrl
                      : m.HasFlag(ModifierKeys.Alt) && m.HasFlag(ModifierKeys.Shift) ? KbLayer.AltShift
                      : m.HasFlag(ModifierKeys.Alt) ? KbLayer.Alt
                      : KbLayer.Base;
            if (layer != _kbLayer) SetKbLayer(layer);
        }
    }
}
