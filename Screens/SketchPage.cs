using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input.TextInput;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;
using NotePicture = KillerNotes.Documents.NotePicture;

namespace KillerNotes.Screens
{
    /// <summary>
    /// The sketchpad over the whole screen. Whatever was drawn goes into the note when the pad is left,
    /// whichever way that happens, so nothing has to be saved. A picture that is already in the note is
    /// drawn on and then put back in its place.
    /// </summary>
    internal sealed class SketchPage : Page
    {
        private const double Small = 44;
        private const int LongestSide = 2000;
        private static readonly string[] Colors = ["#DD504B", "#E8962C", "#E8D44B", "#1EA54C", "#50AEE8", "#9A6AE8", "#E85CA8", "#9A9A9A", "#FFFFFF"];
        private static readonly (SketchTool Tool, string Icon, string Name)[] Tools =
        [
            (SketchTool.Select, "select", "Sketch_Select"), (SketchTool.Pen, "pen", "Sketch_Pen"), (SketchTool.Line, "line", "Sketch_Line"),
            (SketchTool.Arrow, "arrow", "Sketch_Arrow"), (SketchTool.Rect, "rect", "Sketch_Rect"), (SketchTool.Ellipse, "ellipse", "Sketch_Ellipse"),
            (SketchTool.Polygon, "polygon", "Sketch_Polygon"), (SketchTool.Bucket, "bucket", "Sketch_Bucket"), (SketchTool.Text, "label", "Sketch_Text"),
            (SketchTool.Eraser, "eraser", "Sketch_Eraser"), (SketchTool.Crop, "crop", "Sketch_Crop"),
        ];

        private readonly NotePane _pane;
        private readonly Grid _all = new();
        private readonly Control _top, _options;
        private readonly UniformGrid _tools = new();
        private readonly Dictionary<SketchTool, Tap> _tool = [];
        private readonly List<(Color Color, Border Face)> _swatches = [];
        private readonly StackPanel _chosen = new() { Orientation = Orientation.Horizontal };
        private readonly Border _chosenBar;
        private readonly Tap _undo, _redo, _width, _fill, _alpha;

        // The picture in the note that this is a drawing of, once there is one.
        private NotePosition _at;
        private NoteNode? _picture;

        internal SketchPage(AppView app, NotePane pane, NotePosition at = default, NoteNode? picture = null) : base(app)
        {
            (_pane, _at, _picture) = (pane, at, picture);
            Board = new SketchBoard(K.P["PaneBrush"], K.P.Flat("CardBorderBrush"), K.P.Flat("PrimaryBrush")) { Ink = K.P.Color("TextBrush") };
            Board.TextWanted += WriteText;

            _undo = K.IconButton("undo", W.Name("Sketch_Undo"), Board.Undo, 19, Small);
            _redo = K.IconButton("redo", W.Name("Sketch_Redo"), Board.Redo, 19, Small);
            _top = Top();
            foreach (var (tool, icon, name) in Tools)
            {
                var tap = K.Button(K.Icon(icon), W.Name(name), () => Board.Tool = tool, Small);
                tap.HorizontalAlignment = HorizontalAlignment.Stretch;
                tap.Margin = new(1);
                _tools.Children.Add(_tool[tool] = tap);
            }
            _tools.Children.Add(K.IconButton("image", W.Name("Sketch_AddImage"), () => _ = AddImage(), 20, Small));

            _width = K.Button(new Panel(), W.Name("Sketch_Width"), Board.NextWidth, Small);
            _fill = K.Button(new Panel(), W.Name("Sketch_Fill"), Board.ToggleFill, Small);
            _alpha = K.Button(new Panel(), W.Name("Sketch_Opacity"), Board.NextAlpha, Small);
            _options = Options();

            _chosenBar = new Border
            {
                Child = new ScrollViewer { Content = _chosen, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled },
                Background = K.Ground("MenuBackgroundBrush"), BorderBrush = K.P["MenuBorderBrush"], BorderThickness = new(1), CornerRadius = K.P.Corner("PanelCornerRadius"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(8),
            };
            _all.Children.AddRange([_top, Board, _chosenBar, _tools, _options]);
            Child = _all;
            Board.Changed += Follow;
            if (picture != null) OpenPicture(picture);
            Follow();
        }

        internal SketchBoard Board { get; }

        // ---- What is on the screen ----

        private DockPanel Top()
        {
            var top = new DockPanel { Height = 52, Margin = new(6, 0), LastChildFill = false };
            void Put(Control control, Dock side) { DockPanel.SetDock(control, side); top.Children.Add(control); }
            Put(K.IconButton("back", W["Ctx_NavBack"], () => App.Close(this), 18), Dock.Left);
            Put(_undo, Dock.Left);
            Put(_redo, Dock.Left);
            var print = K.Primary(W["Btn_CalcPrint"], Print);
            print.HorizontalAlignment = HorizontalAlignment.Right;
            print.VerticalAlignment = VerticalAlignment.Center;
            print.MinHeight = 40;
            print.Padding = new(14, 0);
            Put(print, Dock.Right);
            Put(K.IconButton("more", W["Btn_More"].TrimEnd('.', '…'), More, 20, Small), Dock.Right);
            return top;
        }

        private ScrollViewer Options()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(6, 2), Children = { _width, _fill, _alpha } };
            row.Children.Add(new Rectangle { Width = 1, Height = 24, Margin = new(4, 0), Fill = K.P.Flat("CardBorderBrush"), VerticalAlignment = VerticalAlignment.Center });
            foreach (var color in Colors.Select(Color.Parse).Prepend(Board.Ink).Distinct())
            {
                var face = new Border { Width = 28, Height = 28, CornerRadius = new(14), Background = new SolidColorBrush(color), BorderBrush = K.P.Flat("DimTextBrush"), BorderThickness = new(1) };
                _swatches.Add((color, face));
                row.Children.Add(K.Button(face, NameOf(color), () => Board.Ink = color, Small));
            }
            row.Children.Add(K.IconButton("theme", W["Sketch_MoreColors"].TrimEnd('.', '…'), MoreColors, 20, Small));
            return new ScrollViewer { Content = row, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
        }

        private static string NameOf(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

        // On a phone held sideways the tools stand beside the sheet, which needs the height.
        protected override Size MeasureOverride(Size available)
        {
            bool wide = available.Width > available.Height;
            if (_all.RowDefinitions.Count == 0 || wide != _isWide)
            {
                _isWide = wide;
                _all.RowDefinitions = new(wide ? "Auto,*,Auto" : "Auto,*,Auto,Auto");
                _all.ColumnDefinitions = new(wide ? "Auto,*" : "*");
                (_tools.Columns, _tools.Rows) = wide ? (2, 6) : (6, 2);
                _tools.Margin = wide ? new(6, 0, 0, 0) : new(6, 4, 6, 0);
                _tools.Width = wide ? 2 * (Small + 4) : double.NaN;
                _tools.VerticalAlignment = wide ? VerticalAlignment.Center : VerticalAlignment.Stretch;
                void Place(Control control, int row, int column, int rows = 1, int columns = 1)
                {
                    Grid.SetRow(control, row);
                    Grid.SetColumn(control, column);
                    Grid.SetRowSpan(control, rows);
                    Grid.SetColumnSpan(control, columns);
                }
                Place(_top, 0, 0, columns: wide ? 2 : 1);
                Place(_tools, wide ? 1 : 2, 0, rows: wide ? 2 : 1);
                Place(Board, 1, wide ? 1 : 0);
                Place(_chosenBar, 1, wide ? 1 : 0);
                Place(_options, wide ? 2 : 3, wide ? 1 : 0);
            }
            return base.MeasureOverride(available);
        }

        private bool _isWide;
        private string _chosenWas = "";

        private void Follow()
        {
            _undo.IsEnabled = Board.CanUndo;
            _redo.IsEnabled = Board.CanRedo;
            foreach (var (tool, icon, _) in Tools) Light(_tool[tool], Board.Tool == tool, color => K.Icon(icon, 20, color));
            Light(_fill, Board.IsFilling, color => new Border { Width = 22, Height = 18, BorderBrush = K.P.Flat(color), BorderThickness = new(1.6), Background = Board.IsFilling ? K.P.Flat(color) : null });
            _width.Content = new Rectangle { Width = 24, Height = Board.Thickness, RadiusX = Board.Thickness / 2, RadiusY = Board.Thickness / 2, Fill = K.P.Flat("TextBrush") };
            _alpha.Content = K.Text(Math.Round(Board.FillAlpha / 2.55).ToString(CultureInfo.InvariantCulture) + "%", 13, "MutedTextBrush", TextWrapping.NoWrap);
            foreach (var (color, face) in _swatches)
            {
                bool isOn = color == Board.Ink;
                (face.BorderThickness, face.BorderBrush) = (new(isOn ? 3 : 1), K.P.Flat(isOn ? "PrimaryBrush" : "DimTextBrush"));
            }
            ShowChosen();
        }

        private readonly Dictionary<Tap, bool> _lit = [];

        private void Light(Tap tap, bool isOn, Func<string, Control> face)
        {
            if (_lit.TryGetValue(tap, out bool was) && was == isOn) return;
            _lit[tap] = isOn;
            tap.Content = face(isOn ? K.OnPrimary : "TextBrush");
            tap.BorderThickness = default;
            if (isOn) K.MakePrimary(tap); else tap.Colors(null, K.Veil(0.14));
        }

        // What can be done with the selected object.
        private void ShowChosen()
        {
            var o = Board.Selected;
            _chosenBar.IsVisible = o != null;
            string now = o == null ? "" : $"{o.Kind}/{o.Pts.Count >= 6}/{o.Bold}/{o.Opacity}";
            if (now == _chosenWas) return;
            _chosenWas = now;
            _chosen.Children.Clear();
            if (o == null) return;
            void Add(string icon, string name, Action action) => _chosen.Children.Add(K.IconButton(icon, name, action, 19, Small, "MenuTextBrush"));
            Add("trash", W["Sketch_Delete"], Board.Delete);
            Add("duplicate", W["Sketch_Duplicate"], Board.Duplicate);
            Add("tofront", W["Sketch_Front"], Board.ToFront);
            Add("toback", W["Sketch_Back"], Board.ToBack);
            if (o.Kind == SketchKind.Text)
            {
                Add("rename", W["Sketch_EditText"], () => WriteText(default, Board.Selected));
                var b = new TextBlock { Text = "B", FontSize = 18, FontWeight = o.Bold ? FontWeight.Normal : FontWeight.Bold, Foreground = K.P.Flat("MenuTextBrush") };
                _chosen.Children.Add(K.Button(b, W[o.Bold ? "Sketch_Unbold" : "Sketch_Bold"], Board.ToggleBold, Small));
            }
            if (o.Kind is SketchKind.Line or SketchKind.Arrow && o.Pts.Count >= 6) Add("straighten", W["Sketch_Straighten"], Board.Straighten);
            if (o.Kind == SketchKind.Image)
            {
                string much = Math.Round((o.Opacity <= 0 ? 1 : o.Opacity) * 100).ToString(CultureInfo.InvariantCulture) + "%";
                var pale = K.Button(K.Text(much, 14, "MenuTextBrush", TextWrapping.NoWrap), W["SketchCard_Image"] + " " + much, Board.NextOpacity, Small);
                pale.Padding = new(8, 0);
                _chosen.Children.Add(pale);
            }
        }

        private void More() => Dialogs.List(App, W["Sketch_Title"], new (string, string?, bool, Action)[]
        {
            (W["Sketch_ZoomFit"], "search", false, Board.ShowAll),
            (W["Sketch_Clear"], "trash", false, Board.Clear),
        });

        private void MoreColors()
        {
            Dialog dialog = null!;
            var all = new UniformGrid { Columns = 8 };
            void Add(Color color) =>
                all.Children.Add(K.Button(new Border { Width = 28, Height = 28, CornerRadius = new(4), Background = new SolidColorBrush(color), BorderBrush = K.P.Flat("DimTextBrush"), BorderThickness = new(1) },
                    NameOf(color), () => { App.Close(dialog); Board.Ink = color; }, 34));
            foreach (double light in (double[])[0.85, 0.7, 0.55, 0.4, 0.25])
                foreach (double hue in (double[])[0, 30, 55, 120, 180, 215, 270, 325]) Add(HslColor.ToRgb(hue, 0.75, light));
            for (int i = 0; i < 8; i++) { byte grey = (byte)(255 - i * 255 / 7); Add(Color.FromRgb(grey, grey, grey)); }
            dialog = Dialogs.Custom(App, W["Sketch_MoreColors"].TrimEnd('.', '…'), all);
        }

        private void WriteText(Point at, SketchObject? label)
        {
            var box = K.Box("", 18);
            (box.Text, box.AcceptsReturn, box.TextWrapping, box.MaxHeight) = (label?.Text ?? "", true, TextWrapping.Wrap, 160);
            box.VerticalContentAlignment = VerticalAlignment.Top;
            string title = W[label == null ? "SketchCard_Text" : "Sketch_EditText"];
            AutomationProperties.SetName(box, title);
            TextInputOptions.SetMultiline(box, true);
            var field = K.Field(box);
            field.Padding = new(12, 10);
            // Touching beside the card or Back keeps what was typed, as everywhere on the pad.
            bool keeps = true;
            Dialog dialog = null!;
            var answers = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 4, Margin = new(0, 6, 0, 0),
                Children =
                {
                    K.TextButton(W["Btn_Cancel"], () => { keeps = false; App.Close(dialog); }, "MutedTextBrush"),
                    K.TextButton(W["Btn_OK"], () => App.Close(dialog)),
                },
            };
            dialog = Dialogs.Custom(App, title, new StackPanel { Children = { field, answers } }, closed: () =>
            {
                if (keeps) _writing?.Invoke();
                _writing = null;
            });
            _writing = () => label = Board.PutText(at, label, box.Text ?? "");
            Kit.Focus(box);
            box.CaretIndex = box.Text.Length;
        }

        // Puts the words that are being typed on the sheet, also while the card is still open.
        private Action? _writing;

        private async Task AddImage()
        {
            if (await Pictures.Pick(App, this, W["Sketch_AddImageMenu"].TrimEnd('.', '…')) is not { } picked || Parent == null) return;
            Board.AddPicture(picked.Bytes);
        }

        // ---- Into the pad and back into the note ----

        private void OpenPicture(NoteNode picture)
        {
            var bytes = picture.Picture!.Bytes;
            using var shown = new Bitmap(new MemoryStream(bytes));
            var size = shown.PixelSize;
            if (_pane.Current!.HeldBy(picture) is { Kind: AttachmentKind.Sketch } sketch && SketchData.Deserialize(sketch.Payload) is { Count: > 0 } objects)
            {
                Board.Open(objects, size);
                return;
            }
            // Any other picture becomes what is drawn on. One from a camera is far larger than a note shows.
            double by = Math.Min(1, (double)LongestSide / Math.Max(size.Width, size.Height));
            if (by < 1)
            {
                size = new(Math.Max(1, (int)(size.Width * by)), Math.Max(1, (int)(size.Height * by)));
                using var smaller = shown.CreateScaledBitmap(size);
                bytes = SketchShapes.Png(smaller);
            }
            Board.Open([new SketchObject { Kind = SketchKind.Image, Img = Convert.ToBase64String(bytes), W = size.Width, H = size.Height }], size);
        }

        private void Print()
        {
            Board.Finish();
            if (Board.IsEmpty) { App.Toast(W["St_SketchEmpty"]); return; }
            App.Close(this);
        }

        /// <summary>The pad was closed. A drawing that could not be put into the note stays on the screen.</summary>
        internal void Closed()
        {
            if (!Keep(say: true)) App.Show(this, Closed);
        }

        /// <summary>Puts what was drawn into the note. False when that did not work.</summary>
        internal override bool Keep(bool say = false)
        {
            _writing?.Invoke();
            Board.Finish();
            if (!Board.IsChanged || Board.IsEmpty || _pane.Current is not { CanEdit: true } note || _pane.Editor is not { } editor) return true;
            try
            {
                byte[] png;
                using (var flat = SketchShapes.Flatten(Board.Objects, Board.Sheet)) png = SketchShapes.Png(flat);
                var sketch = new Attachment(AttachmentKind.Sketch, SketchData.Serialize(Board.Objects));
                note.Hold(sketch);
                var file = new NotePicture(png, "png");
                bool isThere = _picture != null && ReferenceEquals(editor.PictureAt(_at), _picture);
                var made = (isThere ? InPlaceOf(_picture!, file) : NoteNode.Image(file).With("MaxWidth", "640").With("Stretch", "Uniform"))
                    .With("ToolTip", Attachments.Marker(sketch.Kind, sketch.Hash));
                if (isThere) editor.ReplacePicture(_at, made);
                else
                {
                    editor.MoveTo(editor.End);   // a selection would be replaced
                    editor.InsertInline(made);
                    _at = new(editor.Caret.Block, editor.Caret.Offset - 1);
                }
                _picture = made;
                Board.Kept();
                if (say) App.Toast(W[isThere ? "St_SketchUpdated" : "St_CalcPrinted"]);
                return true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                App.Toast(W.Of("Phone_SaveFailed", ex.Message));
                return false;
            }
        }

        // The size the old one had in the note stays, unless the sheet has another shape now.
        private NoteNode InPlaceOf(NoteNode old, NotePicture file)
        {
            var made = NoteNode.Read(NodeKind.Image, old.Attributes, old.Properties, old.Children, old.Text, file);
            PixelSize was;
            using (var picture = new Bitmap(new MemoryStream(old.Picture!.Bytes))) was = picture.PixelSize;
            bool hasWidth = double.TryParse(old["Width"], NumberStyles.Float, CultureInfo.InvariantCulture, out double width);
            if (Math.Abs((double)was.Width / was.Height - (double)Board.Sheet.Width / Board.Sheet.Height) > 0.01)
            {
                made = made.With("Height", null);
                if (hasWidth) made = made.With("Width", Math.Round(Math.Min(width, Board.Sheet.Width), 2).ToString(CultureInfo.InvariantCulture));
            }
            return hasWidth || old["MaxWidth"] != null || old["Height"] != null ? made : made.With("MaxWidth", "640");
        }
    }

    /// <summary>Pictures from the phone.</summary>
    internal static class Pictures
    {
        /// <summary>Lets the person pick one and makes it ready for a note. Null when there is none, which
        /// is said when it was not a picture.</summary>
        internal static async Task<(byte[] Bytes, string Extension)?> Pick(AppView app, Control from, string title)
        {
            if (TopLevel.GetTopLevel(from)?.StorageProvider is not { } files) return null;
            var picked = await files.OpenFilePickerAsync(new() { Title = title, FileTypeFilter = [Avalonia.Platform.Storage.FilePickerFileTypes.ImageAll] });
            if (picked.Count == 0) return null;
            try
            {
                var all = new MemoryStream();
                await using (var file = await picked[0].OpenReadAsync()) await file.CopyToAsync(all);
                return await Task.Run(() =>
                {
                    var ready = app.Host.PreparePicture(all.ToArray());
                    using var opens = new Bitmap(new MemoryStream(ready.Bytes));
                    return ready;
                });
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                app.Toast(app.Kit.W["St_OnlyImages"]);
                return null;
            }
        }
    }
}
