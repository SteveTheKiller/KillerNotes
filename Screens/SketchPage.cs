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
        private static readonly (SketchTool Tool, string Icon, string Name)[] Tools =
        [
            (SketchTool.Select, "select", "Sketch_Select"), (SketchTool.Pen, "pen", "Sketch_Pen"), (SketchTool.Line, "line", "Sketch_Line"),
            (SketchTool.Arrow, "arrow", "Sketch_Arrow"), (SketchTool.Rect, "rect", "Sketch_Rect"), (SketchTool.Ellipse, "ellipse", "Sketch_Ellipse"),
            (SketchTool.Polygon, "polygon", "Sketch_Polygon"), (SketchTool.Bucket, "bucket", "Sketch_Bucket"), (SketchTool.Text, "text", "Sketch_Text"),
            (SketchTool.Eraser, "eraser", "Sketch_Eraser"), (SketchTool.Crop, "crop", "Sketch_Crop"),
        ];

        private readonly NotePane _pane;
        private readonly Grid _all = new();
        private readonly Control _top, _options;
        private readonly UniformGrid _tools = new();
        private readonly Dictionary<SketchTool, Tap> _tool = [];
        private readonly List<(Color Color, Tap Tap)> _swatches = [];
        private Color? _marked;   // the color whose swatch has the ring
        private readonly StackPanel _chosen = new() { Orientation = Orientation.Horizontal }, _colors = new() { Orientation = Orientation.Horizontal };
        private readonly Border _chosenBar;
        private readonly Tap _undo, _redo, _clear, _width, _fill, _alpha, _more;

        // The picture in the note that this is a drawing of, once there is one.
        private NotePosition _at;
        private NoteNode? _picture;

        internal SketchPage(AppView app, NotePane pane, NotePosition at = default, NoteNode? picture = null) : base(app)
        {
            (_pane, _at, _picture) = (pane, at, picture);
            Board = new SketchBoard(K.Pane.P["PaneBrush"], K.Pane.P.Flat("CardBorderBrush"), K.Pane.P.Flat("PrimaryBrush")) { Ink = K.Pane.P.Color("TextBrush") };
            Board.TextWanted += WriteText;

            _undo = K.IconButton("undo", W.Name("Sketch_Undo"), Board.Undo, 19, Small);
            _redo = K.IconButton("redo", W.Name("Sketch_Redo"), Board.Redo, 19, Small);
            _clear = K.IconButton("trash", W["Sketch_Clear"], Board.Clear, 19, Small);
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
            _more = K.Button(new Panel(), W["Sketch_MoreColors"].TrimEnd('.', '…'), MoreColors, Small);
            _options = Options();

            var chosen = new Surface
            {
                Child = new Sideways(_chosen),
                Background = K.Ground("MenuBackgroundBrush"), BorderBrush = K.P["MenuBorderBrush"], BorderThickness = new(1),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(8),
            };
            chosen.Cover(K.P);
            _chosenBar = chosen;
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
            var top = TopLine(52);
            top.LastChildFill = false;
            void Put(Control control, Dock side) { DockPanel.SetDock(control, side); top.Children.Add(control); }
            Put(K.IconButton("back", W["Ctx_NavBack"], () => App.Close(this), 18), Dock.Left);
            Put(_undo, Dock.Left);
            Put(_redo, Dock.Left);
            var print = K.Primary("tick", W["Btn_CalcPrint"], Print);
            print.HorizontalAlignment = HorizontalAlignment.Right;
            print.VerticalAlignment = VerticalAlignment.Center;
            print.MinHeight = 40;
            print.Padding = new(14, 0);
            Put(print, Dock.Right);
            Put(_clear, Dock.Right);
            return top;
        }

        private Sideways Options()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(6, 2), Children = { _width, _fill, _alpha } };
            row.Children.Add(new Rectangle { Width = 1, Height = 24, Margin = new(4, 0), Fill = K.P.Flat("CardBorderBrush"), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(_colors);
            row.Children.Add(_more);
            ShowColors();
            return new Sideways(row);
        }

        // The color of the text and those the picker keeps, as on the pad of the Windows app.
        private void ShowColors()
        {
            _swatches.Clear();
            _colors.Children.Clear();
            _marked = null;
            foreach (var color in ColorPicker.Swatches(App).Prepend(K.P.Color("TextBrush")).Distinct())
            {
                var tap = K.Button(Swatch(color, _swatches.Count, false), ColorPicker.Spoken(W, color), () => Board.Ink = color, Small);
                _swatches.Add((color, tap));
                _colors.Children.Add(tap);
            }
        }

        // A cut piece with raised edges, or with a ring for the color of now. 98SE has squares with a line.
        private Control Swatch(Color color, int place, bool isOn)
        {
            var fill = new SolidColorBrush(color);
            return K.P.Theme == "98SE"
                ? new Border { Width = 30, Height = 30, Background = fill, BorderThickness = new(isOn ? 3 : 1), BorderBrush = K.P.Flat(isOn ? "PrimaryBrush" : "DimTextBrush") }
                : new ColorPiece(fill, place, isOn ? K.P.Flat("PrimaryBrush") : null) { Width = 30, Height = 30 };
        }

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
            _clear.IsEnabled = Board.CanClear;
            foreach (var (tool, icon, _) in Tools) Light(_tool[tool], Board.Tool == tool, color => K.Icon(icon, 20, color));
            Light(_fill, Board.IsFilling, color => new Border { Width = 22, Height = 18, BorderBrush = K.P.Flat(color), BorderThickness = new(1.6), Background = Board.IsFilling ? K.P.Flat(color) : null });
            _width.Content = new Rectangle { Width = 24, Height = Board.Thickness, RadiusX = Board.Thickness / 2, RadiusY = Board.Thickness / 2, Fill = K.P.Flat("TextBrush") };
            string alpha = Math.Round(Board.FillAlpha / 2.55).ToString(CultureInfo.InvariantCulture) + "%";
            _alpha.Content = K.Text(alpha, 13, "MutedTextBrush", TextWrapping.NoWrap);
            AutomationProperties.SetName(_width, W.Name("Sketch_Width") + " " + Board.Thickness.ToString(CultureInfo.CurrentCulture));
            AutomationProperties.SetName(_alpha, W.Name("Sketch_Opacity") + " " + alpha);
            // The last one opens the picker, and shows a color that only came from there.
            if (_marked != Board.Ink)
            {
                _more.Content = _swatches.Any(s => s.Color == Board.Ink) ? K.Icon("theme", 20) : Swatch(Board.Ink, _swatches.Count, true);
                for (int i = 0; i < _swatches.Count; i++) _swatches[i].Tap.Content = Swatch(_swatches[i].Color, i, _swatches[i].Color == Board.Ink);
                _marked = Board.Ink;
            }
            ShowChosen();
        }

        private readonly Dictionary<Tap, bool> _lit = [];

        private void Light(Tap tap, bool isOn, Func<string, Control> face)
        {
            if (_lit.TryGetValue(tap, out bool was) && was == isOn) return;
            _lit[tap] = isOn;
            tap.Content = face(isOn ? K.OnPicked : "TextBrush");
            tap.BorderThickness = default;
            K.SayOn(tap, isOn);
            if (isOn) K.MakePicked(tap); else tap.Colors(null, K.Held);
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

        // Another color may have been kept there, also when none was picked.
        private void MoreColors() => ColorPicker.Show(App, Board.Ink, color => Board.Ink = color, closed: () => { ShowColors(); Follow(); });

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
                    Dialogs.Cancel(App, () => { keeps = false; App.Close(dialog); }),
                    K.Act("tick", W["Btn_OK"], () => App.Close(dialog)),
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
                var made = SketchShapes.InNote(file, Board.Sheet, sketch, isThere ? _picture : null);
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
    }

    /// <summary>Pictures from the phone.</summary>
    internal static class Pictures
    {
        /// <summary>Lets the person pick one and makes it ready for a note. Null when there is none, which
        /// is said when it was not a picture.</summary>
        internal static async Task<(byte[] Bytes, string Extension)?> Pick(AppView app, Control from, string title)
        {
            if (TopLevel.GetTopLevel(from)?.StorageProvider is not { } files) return null;
            var picked = await app.Pick(() => files.OpenFilePickerAsync(new() { Title = title, FileTypeFilter = [Avalonia.Platform.Storage.FilePickerFileTypes.ImageAll] }));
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
