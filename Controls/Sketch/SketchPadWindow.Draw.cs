using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using KillerNotes.Models;

namespace KillerNotes.Controls.Sketch
{
    internal sealed partial class SketchPadWindow
    {
        // Live preview element for the in-progress gesture (never part of _objects).
        private void UpdatePreview(Point cur)
        {
            // A stroke only ever gains points, so the one preview line takes the new ones; building
            // it again from every point so far made each mouse move cost more than the last.
            if (_tool == Tool.Pen && _previewEl is Polyline live && live.Points.Count * 2 < _gesturePts.Count
                && _canvas.Children.Contains(live))
            {
                for (int i = live.Points.Count * 2; i + 1 < _gesturePts.Count; i += 2)
                    live.Points.Add(new Point(_gesturePts[i], _gesturePts[i + 1]));
                return;
            }
            RemovePreview();
            UIElement? el = _tool switch
            {
                Tool.Pen => SketchModel.BuildElement(new SketchObject
                {
                    Kind = SketchKind.Freehand, Color = SketchModel.HexOf(_penColor), Width = _penWidth,
                    Pts = [.._gesturePts],
                }),
                Tool.Line or Tool.Arrow or Tool.Rect or Tool.Ellipse => SketchModel.BuildElement(TempShape(cur)),
                // The crop marquee IS the dashed rectangle - the one place in this app where that
                // icon and that gesture are correct. It is chrome, not artwork: it is never added
                // to _objects and never reaches the note.
                Tool.Crop => CropMarquee(cur),
                _ => null,
            };
            if (el != null) { el.IsHitTestVisible = false; _previewEl = el; _canvas.Children.Add(el); }
        }

        private void RemovePreview()
        {
            if (_previewEl != null) { _canvas.Children.Remove(_previewEl); _previewEl = null; }
        }

        private SketchObject TempShape(Point end)
        {
            var o = new SketchObject
            {
                Color = SketchModel.HexOf(_penColor), Width = _penWidth,
                Pts = [_start.X, _start.Y, end.X, end.Y],
                Kind = _tool switch
                {
                    Tool.Line => SketchKind.Line,
                    Tool.Arrow => SketchKind.Arrow,
                    Tool.Rect => SketchKind.Rect,
                    Tool.Ellipse => SketchKind.Ellipse,
                    _ => SketchKind.Line,
                },
            };
            if (o.Kind is SketchKind.Rect or SketchKind.Ellipse) o.Fill = FillHex();
            return o;
        }

        /// <summary>The crop rubber band: a dashed outline over a dimmed surround, so what is
        /// about to be thrown away is visibly outside the box.</summary>
        private UIElement CropMarquee(Point cur)
        {
            var r = CropRectFrom(cur);
            var box = new System.Windows.Shapes.Rectangle
            {
                Width = Math.Max(1, r.Width), Height = Math.Max(1, r.Height),
                Stroke = Brushes.White, StrokeThickness = 1.4,
                StrokeDashArray = [4, 3],
                Fill = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)),
            };
            Canvas.SetLeft(box, r.X);
            Canvas.SetTop(box, r.Y);
            return box;
        }

        /// <summary>The normalized crop rectangle, clamped to the canvas so a drag off the edge
        /// cannot produce a crop larger than the artwork.</summary>
        private Rect CropRectFrom(Point cur)
        {
            double x1 = Math.Max(0, Math.Min(_start.X, cur.X));
            double y1 = Math.Max(0, Math.Min(_start.Y, cur.Y));
            double x2 = Math.Min(_canvasW, Math.Max(_start.X, cur.X));
            double y2 = Math.Min(_canvasH, Math.Max(_start.Y, cur.Y));
            return new Rect(x1, y1, Math.Max(0, x2 - x1), Math.Max(0, y2 - y1));
        }

        /// <summary>Applies the crop: everything shifts up and left by the box's origin and the
        /// canvas becomes the box. Objects are NOT clipped to it - a shape half outside simply
        /// hangs off the new edge, which is recoverable, where clipping would destroy it. One
        /// undo entry, so Ctrl+Z puts the whole frame back.</summary>
        private void ApplyCrop(Rect r)
        {
            if (r.Width < 8 || r.Height < 8) return;   // a stray click is not a crop
            PushUndo();
            foreach (var o in _objects) Translate(o, -r.X, -r.Y);
            SetCanvasSize((int)Math.Round(r.Width), (int)Math.Round(r.Height));
            ResizeCanvasTo(_canvasW, _canvasH);
            RenderCanvas();
            UpdateUndoButtons();
        }

        private void CommitGesture(Point end)
        {
            if (_tool == Tool.Crop) { ApplyCrop(CropRectFrom(end)); return; }

            SketchObject? obj = null;
            if (_tool == Tool.Pen)
            {
                if (_gesturePts.Count >= 4)
                    obj = new SketchObject
                    {
                        Kind = SketchKind.Freehand, Color = SketchModel.HexOf(_penColor),
                        Width = _penWidth, Pts = [.._gesturePts],
                    };
            }
            else if ((end - _start).Length >= 3)
            {
                obj = TempShape(end);
            }
            if (obj != null) { PushUndo(); _objects.Add(obj); }
            RenderCanvas();
        }

        /// <summary>The drawing as it was when the eraser went down, pushed as the undo step by the
        /// first EraseStep that removes something and then dropped.</summary>
        private List<SketchObject>? _eraseSnapshot;

        private void EraseStep(Point p)
        {
            var res = SketchModel.EraseAt(_objects, p, EraseRadius);
            // EraseAt re-emits an untouched freehand stroke as a copy, so a change is judged by
            // what is left (objects and points), never by reference.
            bool erased = res.Count != _objects.Count || res.Sum(o => o.Pts.Count) != _objects.Sum(o => o.Pts.Count);
            if (!erased) return;
            if (_eraseSnapshot != null)
            {
                _undo.Push(_eraseSnapshot);
                _redo.Clear();
                UpdateUndoButtons();
                _eraseSnapshot = null;
            }
            _objects.Clear();
            _objects.AddRange(res);
            RenderCanvas();
        }

        // Eraser ring: a thin outline the size of the erase area, drawn under the pointer so the edges
        // of what the eraser will remove are visible. Hit-test-invisible so it never blocks a drag.
        private Ellipse MakeEraseCursor()
        {
            var ring = new Ellipse
            {
                Width = EraseRadius * 2,
                Height = EraseRadius * 2,
                StrokeThickness = 1,
                Fill = null,
                IsHitTestVisible = false,
            };
            ring.SetResourceReference(Shape.StrokeProperty, "TextBrush");   // follows the live theme
            return ring;
        }

        private void ShowEraseCursor(Point p)
        {
            _eraseCursor ??= MakeEraseCursor();
            if (!_canvas.Children.Contains(_eraseCursor)) _canvas.Children.Add(_eraseCursor);
            Canvas.SetLeft(_eraseCursor, p.X - EraseRadius);
            Canvas.SetTop(_eraseCursor, p.Y - EraseRadius);
        }

        private void HideEraseCursor()
        {
            if (_eraseCursor != null && _canvas.Children.Contains(_eraseCursor)) _canvas.Children.Remove(_eraseCursor);
        }

        // Paint bucket: a raster flood fill from the click point (MS Paint style). Rasterize the current
        // drawing, flood the connected region the click lands in - bounded by whatever strokes/shapes
        // surround it - and add just that region as a fill layer behind the lines. An OPEN scribble
        // leaks out to the canvas edge exactly like a real bucket; enclose the area to contain the fill.
        private void BucketFill(Point p)
        {
            if (Flood(p) is not { } fill) return;

            // Sit the fill behind the strokes (but above any backdrop) so the lines stay as its edges.
            PushUndo();
            int at = 0;
            while (at < _objects.Count && _objects[at].Kind == SketchKind.Image && _objects[at].Backdrop) at++;
            _objects.Insert(at, fill);
            RenderCanvas();
        }

#if !NET48
        private SketchObject? Flood(Point p) => KillerNotes.Screens.SketchShapes.Flood(_objects, new PixelSize(_canvasW, _canvasH), p,
            Color.FromArgb(_fillAlpha, _penColor.R, _penColor.G, _penColor.B));
#else
        /// <summary>The region around a point in the pen's color, as a picture. Null when it has that color already.</summary>
        private SketchObject? Flood(Point p)
        {
            int w = _canvasW, h = _canvasH;
            int cx = Math.Max(0, Math.Min(w - 1, (int)p.X));
            int cy = Math.Max(0, Math.Min(h - 1, (int)p.Y));

            var src = SketchModel.RenderObjects(_objects, w, h);
            var straight = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            var px = new int[w * h];
            straight.CopyPixels(px, w * 4, 0);

            int fillInt = unchecked((_fillAlpha << 24) | (_penColor.R << 16) | (_penColor.G << 8) | _penColor.B);
            int target = px[cy * w + cx];
            if (ColorClose(target, fillInt)) return null;   // the region is already this color

            var region = new int[w * h];
            var stack = new Stack<int>();
            stack.Push(cy * w + cx);
            int minx = w, miny = h, maxx = -1, maxy = -1;
            bool any = false;
            while (stack.Count > 0)
            {
                int idx = stack.Pop();
                if (region[idx] != 0 || !ColorClose(px[idx], target)) continue;
                region[idx] = fillInt;
                any = true;
                int x = idx % w, y = idx / w;
                if (x < minx) minx = x; if (x > maxx) maxx = x;
                if (y < miny) miny = y; if (y > maxy) maxy = y;
                if (x > 0) stack.Push(idx - 1);
                if (x < w - 1) stack.Push(idx + 1);
                if (y > 0) stack.Push(idx - w);
                if (y < h - 1) stack.Push(idx + w);
            }
            if (!any) return null;

            int cw = maxx - minx + 1, ch = maxy - miny + 1;
            var crop = new int[cw * ch];
            for (int y = 0; y < ch; y++)
                for (int x = 0; x < cw; x++)
                    crop[y * cw + x] = region[(miny + y) * w + (minx + x)];
            var bmp = BitmapSource.Create(cw, ch, 96, 96, PixelFormats.Bgra32, null, crop, cw * 4);
            bmp.Freeze();
            return ToPngB64(bmp) is { } b64 ? new SketchObject { Kind = SketchKind.Image, Img = b64, X = minx, Y = miny, W = cw, H = ch } : null;
        }

        private static bool ColorClose(int a, int b)
        {
            const int tol = 48;
            return Math.Abs(((a >> 24) & 0xFF) - ((b >> 24) & 0xFF)) <= tol
                && Math.Abs(((a >> 16) & 0xFF) - ((b >> 16) & 0xFF)) <= tol
                && Math.Abs(((a >> 8) & 0xFF) - ((b >> 8) & 0xFF)) <= tol
                && Math.Abs((a & 0xFF) - (b & 0xFF)) <= tol;
        }
#endif

        // ---- Polygon (multi-click: click each corner, click the first / double-click / Enter to close) ----

        private void PolyClick(Point p)
        {
            if (_polyPts.Count == 0)
            {
                _polyLine = new Polyline { Stroke = new SolidColorBrush(_penColor), StrokeThickness = _penWidth, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false };
                _polyLine.Points.Add(p);
                _polyRubber = new Line
                {
                    Stroke = new SolidColorBrush(Color.FromArgb(0x88, _penColor.R, _penColor.G, _penColor.B)),
                    StrokeThickness = Math.Max(1, _penWidth / 2), StrokeDashArray = [4, 3],
                    IsHitTestVisible = false, X1 = p.X, Y1 = p.Y, X2 = p.X, Y2 = p.Y,
                };
                _polySnap = new Ellipse { Width = 14, Height = 14, StrokeThickness = 2, Fill = Brushes.Transparent, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
                _polySnap.SetResourceReference(Shape.StrokeProperty, "PrimaryBrush");
                Canvas.SetLeft(_polySnap, p.X - 7); Canvas.SetTop(_polySnap, p.Y - 7);
                _canvas.Children.Add(_polyLine);
                _canvas.Children.Add(_polyRubber);
                _canvas.Children.Add(_polySnap);
                _polyPts.Add(p);
                return;
            }
            if (_polyPts.Count >= 3 && (p - _polyPts[0]).Length <= PolySnapPx) { CommitPoly(); return; }
            _polyPts.Add(p);
            _polyLine!.Points.Add(p);
            _polyRubber!.X1 = p.X; _polyRubber.Y1 = p.Y;
        }

        private void PolyRubber(Point p)
        {
            if (_polyRubber == null) return;
            _polyRubber.X2 = p.X; _polyRubber.Y2 = p.Y;
            _polySnap?.Visibility = _polyPts.Count >= 3 && (p - _polyPts[0]).Length <= PolySnapPx
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private void CommitPoly()
        {
            var pts = new List<Point>(_polyPts);
            ResetPoly();
            while (pts.Count >= 2 && (pts[^1] - pts[^2]).Length < 3) pts.RemoveAt(pts.Count - 1);
            if (pts.Count < 3) { RenderCanvas(); return; }
            var o = new SketchObject { Kind = SketchKind.Polygon, Color = SketchModel.HexOf(_penColor), Width = _penWidth };
            foreach (var pt in pts) { o.Pts.Add(pt.X); o.Pts.Add(pt.Y); }
            if (_fill) o.Fill = FillHex();
            PushUndo();
            _objects.Add(o);
            RenderCanvas();
        }

        private void CancelPoly()
        {
            if (!PolyActive) return;
            ResetPoly();
            RenderCanvas();
        }

        private void PolyBackspace()
        {
            if (_polyPts.Count == 0) return;
            if (_polyPts.Count == 1) { CancelPoly(); return; }
            _polyPts.RemoveAt(_polyPts.Count - 1);
            _polyLine!.Points.RemoveAt(_polyLine.Points.Count - 1);
            var last = _polyPts[^1];
            _polyRubber!.X1 = last.X; _polyRubber.Y1 = last.Y;
        }

        private void ResetPoly()
        {
            if (_polyLine != null) _canvas.Children.Remove(_polyLine);
            if (_polyRubber != null) _canvas.Children.Remove(_polyRubber);
            if (_polySnap != null) _canvas.Children.Remove(_polySnap);
            _polyPts.Clear();
            _polyLine = null; _polyRubber = null; _polySnap = null;
        }
    }
}
