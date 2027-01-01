// ═══════════════════════════════════════════════════════════
//  GRAPH  -  every link between notes, drawn
// ═══════════════════════════════════════════════════════════
//
// The picture of what note_links holds. It is a VIEW and nothing else: it never writes, so no
// layout can damage a note and closing it costs nothing.
//
// WHY THIS IS CHEAP HERE AND EXPENSIVE IN OBSIDIAN: the links are already a table in the same
// SQLite file as the notes, so building the graph is one query. There is no vault to scan, no
// file watcher, and no reindex on open.
//
// ── THE THREE THINGS THAT MAKE IT SMOOTH, all learned the hard way (2026-08-23) ──
//
//  1. THE VISUALS ARE BUILT ONCE. The first version cleared the canvas and recreated every
//     ellipse, label and line 60 times a second, measuring each label as it went. Now every node
//     owns its visuals for the window's lifetime and a frame writes only Canvas.Left/Top and four
//     line coordinates.
//
//  2. THE SIMULATION DOES NOT RUN ON SCREEN. This is the one that actually fixed the sputtering,
//     and the cause is WPF, not the physics:
//
//       AllowsTransparency = true makes this a LAYERED window. Every frame composites through a
//       far slower path than an ordinary window, and this one also carries a full-size
//       DropShadowEffect and a tiled grain ImageBrush over the top. Animating a hundred elements
//       at 60fps through that is close to the worst case WPF has. Tightening the force loop does
//       nothing: for 30 nodes it is microseconds and was never the problem.
//
//     So the layout is SOLVED OFF THE UI THREAD, to completion, over plain double arrays that
//     touch no WPF object. Then the nodes EASE from where they are to where they landed over a
//     third of a second, and the window goes completely static. There is no continuous physics.
//
//     It is also why no graph library is wanted here. A dependency brings its own renderer and
//     meets the same layered-window ceiling; the fix is to stop drawing every frame.
//
//  3. THE LAYOUT COOLS. Fruchterman-Reingold with a falling temperature that clamps how far any
//     node may move per pass, plus a weak gravity toward the middle. Without the gravity there is
//     nothing holding the graph together and it expands until the boundary clamp stops it - which
//     is how every node ended up parked on an edge with the center empty.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using KillerNotes.Shell;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using KillerNotes.Services;
using KillerFamily.Accessibility;
using KillerFamily.Controls;

namespace KillerNotes.Controls
{
    public sealed class GraphWindow : Window
    {
        private sealed class Node
        {
            public long Id;
            public string Title = "";
            public double X, Y;
            public double FromX, FromY, ToX, ToY;   // the ease, once a solve has finished
            public bool Ghost;
            // Velocity, carried BETWEEN ticks. d3-force's velocity Verlet integrator keeps a
            // velocity per node and decays it (velocityDecay), rather than recomputing a
            // displacement from scratch each pass and clamping how far it may travel. That is
            // what makes motion look like momentum settling instead of nodes being teleported a
            // capped distance every frame, and it is why every attempt to tune a step clamp here
            // produced either twitching or lurching (2026-08-23).
            public double VX, VY;

            // FIXED position, d3's fx/fy. Non-null means "this node is held" - the simulation
            // writes its position from here and zeroes its velocity. Set while a node is under
            // the cursor and cleared on release. It is not a mode, has no command, and nothing in
            // the menu refers to it.
            public double? FixX, FixY;

            // THE SHUFFLE'S TARGET, when the visualizer is cycling shapes. Null means this node is
            // not being aimed anywhere and the physics alone decides where it goes.
            //
            // Held in the SPINNING frame, not in screen space: the spin turns these along with the
            // positions, so the shape rotates as one piece. Left fixed on screen, the layout would
            // slide around underneath a stationary template instead.
            public double? TX, TY;

            // LOCKED BY THE USER, from the node's right-click menu. Where FixX/FixY are a
            // transient "the layout may not move this right now", a lock is a decision that
            // outlives the session: nothing moves a locked node - not the simulation, not an
            // arrangement, not a neighbor being dragged, not the visualizer's spin - until it is
            // unlocked. Locked ALWAYS implies FixX/FixY are set to its position, which is what
            // makes the solver honor it for free; SetLock is the only thing allowed to break or
            // restore that pairing.
            public bool Locked;
            public int Degree;
            public string Group = "";
            public string? GroupHex;    // the sidebar color of the group this note lives in
            public System.Windows.Shapes.Path Dot = null!;
            public Point[]? Piece;      // the corners of its cut piece, null while it is a round dot
            public TextBlock Label = null!;
            // RENDER-time position. Writing a TranslateTransform never invalidates layout, where
            // Canvas.SetLeft/SetTop do - which is the difference between a frame that costs a
            // render and a frame that costs a full arrange pass over every element.
            public TranslateTransform DotMove = new();
            public TranslateTransform LabelMove = new();
            public double R;
            public Brush Accent = Brushes.Gray;
            public Brush GroupBrush = Brushes.Gray;
            /// <summary>The group's own name, without the parent path - what the sidebar shows.</summary>
            public string GroupLeaf
            {
                get
                {
                    if (Group.Length == 0) return "";
                    // GroupSep is a string constant, so the offset is its LENGTH, not 1 - it
                    // happens to be one character today and that is not something to rely on.
                    int cut = Group.LastIndexOf(NoteStore.GroupSep, StringComparison.Ordinal);
                    return cut < 0 ? Group : Group[(cut + NoteStore.GroupSep.Length)..];
                }
            }
        }

        private static Brush? ParseBrush(string? hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return null;
            try
            {
                var c = (Color)ColorConverter.ConvertFromString(hex);
                var b = new SolidColorBrush(c);
                b.Freeze();   // frozen: shared across nodes and never mutated
                return b;
            }
            catch (FormatException) { return null; }
        }

        private readonly List<Node> _nodes = [];
        private readonly List<(Node A, Node B)> _edges = [];
        private System.Windows.Shapes.Path _edgeLayer = null!;
        // TRANSPARENT, not null. A Canvas with a null Background receives no mouse input at all,
        // so right-clicking the empty field between nodes hit nothing (2026-08-23).
        private readonly Canvas _canvas = new() { Background = Brushes.Transparent };
        private readonly Random _rng = new(12345);   // seeded: the same database lays out the same way
        private readonly Action<long> _open;
        private readonly Action<string> _create;
        private readonly long _focusId;
        private Node? _drag;

        // A CLICK IS NOT A DRAG. The pointer has to travel past the system drag threshold before
        // any of the drag machinery runs - see BeginDrag. Starting the simulation on mouse-down
        // meant selecting a node ran the forces, and since a circle, grid or group arrangement is
        // not a force equilibrium, one click collapsed it into a blob and manual placement was
        // impossible.
        private Point _dragFrom;
        private bool _dragging;   // the threshold has been crossed and BeginDrag has run
        private Node? _menuNode;

        // The ease. 30fps for a third of a second, then nothing - short enough that even a layered
        // window carries it comfortably.
        private readonly DispatcherTimer _ease = new() { Interval = TimeSpan.FromMilliseconds(33) };
        private readonly DispatcherTimer _resizeSettle = new() { Interval = TimeSpan.FromMilliseconds(180) };

        // Long enough to read a line of text twice without hurrying, short enough that it is gone
        // before you have started arranging anything.
        private static readonly TimeSpan LegendLinger = TimeSpan.FromSeconds(10);
        private readonly DispatcherTimer _legendFade = new() { Interval = LegendLinger };
        private TextBlock _legend = null!;
        private TextBlock _legendHint = null!;   // the "?" the legend leaves behind

        /// <summary>True once the legend has faded and its strip has been given back to the graph.
        /// UsableBox reads it, so the drawable area really does grow rather than the text merely
        /// becoming invisible above reserved space.</summary>
        private bool _legendGone;
        private DateTime _easeStart;
        // Long enough to READ as movement. At 340ms the graph effectively teleported - the
        // rearrangement was over before the eye followed it, so it looked like no animation at
        // all (2026-08-23). This is the one animation in the window, and it is what makes an
        // Arrange feel like the graph reorganizing itself rather than a screen swap. Still a
        // fixed, bounded transition, so it costs nothing like a per-frame simulation would.
        private static readonly TimeSpan EaseTime = TimeSpan.FromMilliseconds(820);

        // How far a fit may ENLARGE a layout to fill the window. Generous, because the usual case
        // is a graph that should fill the space it is given; bounded, because a two-node graph
        // blown up without limit is two dots in opposite corners joined by a very long line.
        private const double MaxFitScale = 4.0;

        private bool _solving, _solveQueued;
        private CancellationTokenSource? _solver;   // of the layout that is being worked out
        // The nodes have been given places: by a layout, a saved one or an arrangement. Until then they
        // are on the ring Seed puts them on, and that is nothing to remember.
        private bool _placed;

        // When set, only notes in this group (or one of its subgroups) are drawn, along with
        // whatever they link to. The whole-notebook graph answers "what is the shape of all
        // this"; a group's graph answers "how does THIS subject hang together", which is the more
        // useful question once a notebook is big enough to need groups at all.
        private readonly string? _groupFilter;

        public GraphWindow(Action<long> openNote, Action<string> createNote, long focusId, string title,
                           string? groupFilter = null)
        {
            _open = openNote;
            _create = createNote;
            _focusId = focusId;
            _groupFilter = groupFilter;
            Title = title;
            SetResourceReference(FontFamilyProperty, "UiFont");
            Width = 1040; Height = 740;
            MinWidth = 520; MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            // FAMILY CHROME, not the OS caption. Every other window in this app draws its own.
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.CanResize;
            Background = Brushes.Transparent;
            // A REFERENCE window, meant to sit open beside the notes while you work - so it needs
            // a taskbar entry and Alt+Tab, and it must not be Owner-ed, which would pin it
            // permanently above the main window. Same reasoning as the SketchPad and Dictation pads.
            ShowInTaskbar = true;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 0,
                ResizeBorderThickness = new Thickness(TryFindResource("UseDialogCaption") is true ? 4 : 24),
                CornerRadius = new CornerRadius(0),
                GlassFrameThickness = new Thickness(0),
                UseAeroCaptionButtons = false,
            });

            Content = BuildChrome(title);
            Build();
            BuildMenus();
            // "Color by group" starts on, but nothing had ever ACTED on that -
            // the nodes were built in the accent and stayed there, so the colors simply never
            // appeared (2026-08-23). The initial state has to be applied, not just declared.
            ApplyNodeColors();

            // FADE IN AND OUT, like every other window in the family. KillerPDF, the SketchPad and
            // the Dictation pad all do this; the graph was the one window that snapped in and out
            // (2026-08-23). Opacity starts at 0 so the first painted frame is already transparent
            // rather than flashing the card at full opacity.
            Opacity = 0;
            _ease.Tick += (_, _) => EaseStep();
            // A resize FITS what is on screen rather than re-solving it. Re-solving skipped every
            // pinned node, so after an arrange - which pins everything - maximizing left the
            // layout at its old coordinates while the canvas grew, and the nodes ended up
            // scattered and off screen (2026-08-23). Fitting is unconditional: pinned or not,
            // everything ends up inside the window.
            _resizeSettle.Tick += (_, _) => { _resizeSettle.Stop(); FitAllIntoView(); };
            _legendFade.Tick += (_, _) => DismissLegend();
            // A remembered layout REPLACES the first solve. Solving and then overwriting the
            // result would throw away the work and, worse, would show the computed layout for a
            // frame before snapping to the saved one.
            Loaded += (_, _) =>
            {
                Anim.FadeIn(this);
                Seed();
                if (!CanRemember || !ApplyLayout(LastLayout)) Resolve();
                _legendFade.Start();
            };
            Closed += (_, _) =>
            {
                _solver?.Cancel();
                // An ease still running means the positions about to be saved are mid-flight, so it
                // is brought to its end before anything reads them.
                if (_ease.IsEnabled) Arrive();
                _resizeSettle.Stop(); _legendFade.Stop(); StopLive();
                if (CanRemember && _placed) SaveLayout(LastLayout);
            };

            _canvas.MouseLeftButtonDown += CanvasDown;
            _canvas.MouseMove += CanvasMove;
            _canvas.MouseLeftButtonUp += (_, e) =>
            {
                if (_banding) { FinishBand(e.GetPosition(_canvas)); _canvas.ReleaseMouseCapture(); return; }
                DropDraggedNode();
            };
            _canvas.MouseLeave += (_, _) => DropDraggedNode();
            _canvas.Children.Add(_band);   // above the edges, below nothing that matters
            // SizeChanged fires on every frame of a window drag, so debounce - re-solving on each
            // one meant the graph never settled while the window was being resized.
            SizeChanged += (_, _) => { _resizeSettle.Stop(); _resizeSettle.Start(); };
            KeyDown += OnKey;
            DialogShortcuts.Bind(this, _miColor, "Y", Key.Y, ModifierKeys.None, () => Flip(_miColor, ApplyNodeColors));
            DialogShortcuts.Bind(this, _miGhosts, "H", Key.H, ModifierKeys.None, () => Flip(_miGhosts, ApplyGhostVisibility));
            // The three Alt keys open the canvas card on the tile they name: Alt+A on the first
            // arrangement tile, Alt+S with the Shape list open, Alt+F with the Forget list open.
            DialogShortcuts.Bind(this, _miArrange, "Alt+A", Key.A, ModifierKeys.Alt,
                () => OpenCanvasCard(card => NoteCards.Tile(card, "connection")?.Focus()));
            DialogShortcuts.Bind(this, _miShape, "Alt+S", Key.S, ModifierKeys.Alt,
                () => OpenCanvasCard(card => OpenTile(card, "shape")), () => _visualizer);
            DialogShortcuts.Bind(this, _canvas, "S", Key.S, ModifierKeys.None, SaveArrangementPrompt, () => SameDb && !NoteStore.IsReadOnly);
            DialogShortcuts.Bind(this, _canvas, "Alt+F", Key.F, ModifierKeys.Alt, () => OpenCanvasCard(card => OpenTile(card, "forget")),
                () => SameDb && !NoteStore.IsReadOnly && NoteStore.ListGraphLayouts().Count > 0);
        }

        // ── Chrome ───────────────────────────────────────────────────────────────────────

        private Button _maxBtn = null!;

        /// <summary>The film grain of a surface. What can be clicked lies over it and stays clean.</summary>
        private static Border Grain()
        {
            var grain = new Border { IsHitTestVisible = false };
            grain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
            grain.SetResourceReference(OpacityProperty, "GrainOpacity");
            return grain;
        }

        private UIElement BuildChrome(string title)
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            // A 5px band of window face between the caption and the client area - Win98 never ran
            // a title bar straight onto the work surface. Nothing is painted here: the row simply
            // lets the window's own BackgroundBrush through, which is #c0c0c0 on 98SE.
            //
            // Left in on the twelve rounded themes rather than keyed off, because there the canvas
            // IS BackgroundBrush, so the band is the same color as what surrounds it and cannot be
            // seen. A theme key would need a ThemeManager default to avoid leaking into whichever
            // theme was picked next, for a gap that is invisible everywhere else anyway.
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(5) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.Children.Add(BuildCaption(title));

            var surface = new Grid();
            // The CANVAS tier, which is not always the window tier. On the twelve rounded themes
            // GraphCanvasBrush resolves to BackgroundBrush, so the caption and the field stay one
            // continuous surface exactly as below - that is deliberate and fixed the "two windows
            // stacked" look. 98SE is the theme where they genuinely differ: it has a real blue
            // caption band, so the client area underneath it belongs on the white work surface,
            // like every other 98SE app and like this app's own note list (2026-08-25).
            surface.SetResourceReference(Panel.BackgroundProperty, "GraphCanvasBrush");
            surface.Children.Add(Grain());
            surface.Children.Add(_canvas);
            // Screen readers hear the keyboard's current node through this polite live region
            // (MoveKeyboardNode). Invisible and unclickable; it exists only to be read.
            _announcer = new TextBlock { Opacity = 0, IsHitTestVisible = false, Width = 1, Height = 1,
                                         HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            System.Windows.Automation.AutomationProperties.SetLiveSetting(_announcer, System.Windows.Automation.AutomationLiveSetting.Polite);
            surface.Children.Add(_announcer);
            // A legend, because a hollow node is not self-explanatory: nothing else says why some
            // nodes are filled and some are not.
            //
            // IT LEAVES. The legend answers a question you have once, and then it is a permanent
            // caption on a view whose whole job is to show as much graph as it can - so it reads
            // its line, waits, and hands the space back (LegendLinger). It behaves like a status
            // message rather than a label, and the text lives on as the canvas tooltip afterwards
            // so nothing is actually lost.
            _legend = new TextBlock
            {
                Text = Str("Str_Graph_Legend",
                           "Filled = a note.   Outlined = linked but not written yet.   Drag to arrange, right-click for more."),
                FontSize = 11,
                IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(14, 0, 0, 10),
            };
            _legend.SetResourceReference(TextBlock.ForegroundProperty, "DimTextBrush");
            surface.Children.Add(_legend);

            // What the legend leaves behind: a single muted "?" in the same corner, holding the
            // same sentence in its tooltip. A tooltip on the whole canvas was the alternative and
            // it had no affordance at all - nothing on screen said the explanation still existed,
            // and it fired wherever the pointer happened to rest. One glyph is a target you can
            // aim at and roughly free of the clutter the legend was.
            //
            // Consolas and a literal ?, the same way the sidebar rail draws its shortcuts button.
            _legendHint = new TextBlock
            {
                Text = "?",
                FontFamily = new FontFamily("Consolas"),
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Opacity = 0,
                Visibility = Visibility.Collapsed,
                Cursor = Cursors.Hand,
                // A TEXTBLOCK WITH NO BACKGROUND IS NOT HIT-TESTABLE - null does not take mouse
                // input, so the first version could not be hovered or clicked at all and the
                // tooltip never had a chance to appear. Transparent does take input, and the
                // padding turns one narrow glyph into a target big enough to actually hit.
                Background = Brushes.Transparent,
                Padding = new Thickness(7, 3, 7, 3),
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
                // Sits where the legend's first character sat, so it reads as what is left of it.
                // The margin is the legend's less the padding, so the glyph lands in the same spot.
                Margin = new Thickness(8, 0, 0, 6),
                ToolTip = _legend.Text,
            };
            _legendHint.SetResourceReference(TextBlock.ForegroundProperty, "DimTextBrush");
            DialogShortcuts.Bind(this, _legendHint, "Alt+L", Key.L, ModifierKeys.Alt, RestoreLegend);
            // Lights on hover, so it says it is worth pointing at rather than looking like a
            // stray character.
            _legendHint.MouseEnter += (_, _) =>
                _legendHint.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush");
            _legendHint.MouseLeave += (_, _) =>
                _legendHint.SetResourceReference(TextBlock.ForegroundProperty, "DimTextBrush");
            // Clicking brings the whole line back for another ten seconds. Hovering for a tooltip
            // is the discoverable half; a click that did nothing was just a dead glyph.
            _legendHint.MouseLeftButtonUp += (_, _) => RestoreLegend();
            surface.Children.Add(_legendHint);
            Grid.SetRow(surface, 2);
            grid.Children.Add(surface);

            // The canvas' SUNKEN edge - the same four borders the main window's content pane
            // carries, so the white work surface reads as recessed into the window face rather
            // than sitting flush on it. That missing recess is why the bevel looked unfinished
            // beside the main window: the outer sizing frame was there, the client edge was not.
            //
            // Siblings of the surface, not children: a bevel nested inside a bordered element
            // draws inside that border and comes up short. All four brushes are transparent on
            // the twelve rounded themes, so this draws nothing there.
            AddSunkenEdge(grid, 2);

            // ONE SURFACE on the twelve rounded themes, and it is BackgroundBrush - the tier the
            // title bar and the app body share. The caption once sat on a caption band over a
            // PaneBrush canvas, which drew a purple band above a teal field and made the window
            // look like two windows stacked (2026-08-23).
            //
            // That is still the rule for those themes, and it is still enforced - but by the
            // BRUSH rather than by hardcoding: DialogTitleBarBrush is transparent on every one of
            // them, so the caption dissolves into this surface exactly as before. 98SE is the one
            // theme where the two tiers genuinely differ, and there the band and the white canvas
            // are both correct (2026-08-25). Do not put Transparent back on the caption: that is
            // what made the graph the only window with a gray title bar under 98SE.
            // NO opaque child painting the background. The fill has to be on the OUTER border
            // itself, because a Border's CornerRadius rounds only its own background - a child
            // Border filling the same rectangle paints straight over the rounded corners and the
            // card comes out square (2026-08-23; the same trap BuildCanvas documents).
            var body = new Grid();
            // The caption's grain. The canvas has its own, under the notes (Grain).
            body.Children.Add(Grain());
            body.Children.Add(grid);

            // A gray patch UNDER the grip, so the border stays skinny everywhere except the corner
            // the grab handle lives in - which is how Win98 itself did it. Without it the hatch
            // sits straight on the white canvas with nothing to read against.
            //
            // The backing follows the classic grip's visibility. Modern frame brushes can be
            // opaque even when their frame thickness is zero.
            var gripCorner = new Border
            {
                Width = 21, Height = 21,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false,
                SnapsToDevicePixels = true,
            };
            gripCorner.SetResourceReference(Border.BackgroundProperty, "WindowFrameBrush");
            gripCorner.SetResourceReference(VisibilityProperty, "GripLinesVisibility");
            // An edge on the two sides that meet the canvas, so the patch reads as a corner of
            // chrome rather than a gray smudge on the work surface. Top and left only: the other
            // two sit against the window frame and have nothing to divide them from.
            gripCorner.BorderThickness = new Thickness(1, 1, 0, 0);
            gripCorner.SetResourceReference(Border.BorderBrushProperty, "PaneBevelDarkBrush");
            body.Children.Add(gripCorner);

            // The grip goes INSIDE the card. Parented to the window root it sat out in the 20px
            // transparent shadow halo, floating clear of the window it belongs to (2026-08-23).
            var grip = DialogFrame.ResizeGrip(this);
            if (grip is FrameworkElement g)
            {
                g.HorizontalAlignment = HorizontalAlignment.Right;
                g.VerticalAlignment = VerticalAlignment.Bottom;
                g.Margin = new Thickness(0, 0, 4, 4);
            }
            body.Children.Add(grip);

            // THE SKETCHPAD'S CHROME, not a new one. That window already solved every part of
            // this and its comments carry the reasons; the first attempt here hand-rolled a halo
            // from DialogHaloMargin (10) while using a 16px blur, and WPF expands an effect's
            // render bounds by the FULL blur radius - so the shadow was wider than the room it had
            // and got clipped square (2026-08-23). The pads use 20 for exactly that reason.
            // NO ClipToBounds. The drop shadow is an Effect on THIS element, and clipping to the
            // element's own bounds clips the effect with it - which is why the shadow was cut off
            // square (2026-08-23). SketchPad's outer border sets neither, for the same reason.
            // THE SHARED WINDOW FRAME, the same builder SketchPad, Dictation and the Whisper
            // dialog all use. This window was the only companion that never got it, so on 98SE it
            // sat as a flat slab with no raised edge while every other window in the app wore the
            // Win98 frame - and WindowEdgeBrush/Thickness below are transparent at zero there, so
            // there was nothing else drawing an edge either (2026-08-25).
            //
            // Every key inside it is transparent at zero thickness by default, so the twelve
            // rounded themes draw nothing new and look exactly as they did.
            var framed = new Grid();
            framed.Children.Add(body);
            framed.Children.Add(DialogFrame.WindowFrame());
            DialogFrame.InsetForFrame(body);

            _outerBorder = new KillerNotes.Controls.PickerBorder { Child = framed };
            _outerBorder.SetResourceReference(Border.BorderBrushProperty, "WindowEdgeBrush");
            _outerBorder.SetResourceReference(Border.BorderThicknessProperty, "WindowEdgeThickness");
            _outerBorder.SetResourceReference(Border.BackgroundProperty, "BackgroundBrush");

            StateChanged += (_, _) => { UpdateWindowCorners(); SyncMaxGlyph(); };
            KillerNotes.Services.ThemeManager.ThemeChanged += UpdateWindowCorners;
            KillerNotes.Services.ThemeManager.ThemeChanged += ApplyNodeTheme;
            Closed += (_, _) =>
            {
                KillerNotes.Services.ThemeManager.ThemeChanged -= UpdateWindowCorners;
                KillerNotes.Services.ThemeManager.ThemeChanged -= ApplyNodeTheme;
            };
            UpdateWindowCorners();

            // NO resize grip. WindowChrome's ResizeBorderThickness above already makes all four
            // edges and corners draggable, so a grip is decoration that does nothing here - and
            // this window has no footer for one to belong to (2026-08-23).
            return _outerBorder;
        }

        private PickerBorder _outerBorder = null!;

        /// <summary>Rounded floating card normally; squared off and flush - no halo, no shadow -
        /// when maximized or on a flat theme. Copied wholesale from SketchPadWindow, including the
        /// 20px halo and the resize-border figure that has to track it: on a flat theme the halo
        /// is 0, so a 24px grab would sit entirely ON the window and swallow the caption.</summary>
        private void UpdateWindowCorners()
        {
            bool max = WindowState == WindowState.Maximized;
            bool flat = Application.Current?.TryFindResource("UseDialogCaption") is true;
            _outerBorder.CornerRadius = max ? new CornerRadius(0) : CardRadius();
            _outerBorder.Margin = max || flat ? new Thickness(0) : new Thickness(20);
            // NULL, never an opacity-0 effect: an Effect always costs an offscreen surface and is
            // one renderer quirk from ghosting; absence cannot ghost.
            _outerBorder.Effect = max || flat ? null : CardShadowOrNull();
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 0,
                ResizeBorderThickness = new Thickness(flat ? 4 : 24),
                CornerRadius = new CornerRadius(0),
                GlassFrameThickness = new Thickness(0),
                UseAeroCaptionButtons = false,
            });
        }

        private static CornerRadius CardRadius() =>
            Application.Current?.TryFindResource("WindowCornerRadius") is CornerRadius r ? r : new CornerRadius(0);

        private static DropShadowEffect? CardShadowOrNull()
        {
            if (Application.Current?.TryFindResource("PaneShadowOpacity") is not double o || o <= 0) return null;
            return new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 16,
                ShadowDepth = 5,
                Direction = 270,
                Opacity = o,
                RenderingBias = System.Windows.Media.Effects.RenderingBias.Quality,
            };
        }

        /// <summary>Wordmark left, the three real window buttons right. Minimize and maximize are
        /// here because this window is meant to STAY OPEN while you work in the notes; a reference
        /// window you cannot minimize or maximize is a dialog pretending to be a tool.</summary>
        private UIElement BuildCaption(string title)
        {
            // DialogTitleBarBrush, which is exactly the two behaviors this needs in one key: the
            // real caption band on a theme that has one (the UseDialogCaption marker), and a
            // TRANSPARENT brush on all twelve rounded themes, where the caption and the canvas are
            // deliberately one surface. Hardcoding Transparent here is what left the graph as the
            // only window in the app whose title bar stayed window-gray under 98SE while every
            // other window wore the blue band (2026-08-25).
            //
            // Transparent as a BRUSH, never null: the bar has to stay hit-testable or the window
            // cannot be dragged by its caption.
            var bar = new Grid();
            bar.SetResourceReference(Panel.BackgroundProperty, "DialogTitleBarBrush");
            bar.SetResourceReference(HeightProperty, "TitleBarHeight");
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ChangedButton != MouseButton.Left) return;
                if (e.ClickCount == 2) ToggleMaximize();
                else if (WindowState != WindowState.Maximized)
                {
                    try { DragMove(); }
                    catch (InvalidOperationException) { }   // the button was already up
                }
            };

            var mark = (FrameworkElement)DialogChrome.Wordmark(title);
            mark.SetResourceReference(MarginProperty, "BuiltTitlePadding");
            Grid.SetColumn(mark, 0);
            bar.Children.Add(mark);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            buttons.Children.Add(CaptionButton("", "ChromeButton", () => WindowState = WindowState.Minimized));
            _maxBtn = CaptionButton("", "ChromeButton", ToggleMaximize);
            buttons.Children.Add(_maxBtn);
            var close = CaptionButton(null, "ChromeCloseButton", Close);
            // ChromeCloseButton's template is a bare ContentPresenter, so the X is content, the
            // same E8BB the main window's close button passes. Without it the button was blank.
            close.Content = "";
            close.SetResourceReference(ToolTipProperty, "Str_Sys_Close");
            buttons.Children.Add(close);
            Grid.SetColumn(buttons, 1);
            bar.Children.Add(buttons);
            Grid.SetRow(bar, 0);
            return bar;
        }

        /// <summary>
        /// Win32's EDGE_SUNKEN as four borders over one grid cell. Two tones each way - #808080
        /// then #000000 down the top and left, #ffffff then #c0c0c0 up the bottom and right -
        /// because a single 2px gray has the right width with the wrong depth.
        /// </summary>
        private static void AddSunkenEdge(Grid grid, int row)
        {
            void Ring(string brushKey, string thicknessKey, string? marginKey)
            {
                var b = new Border { IsHitTestVisible = false };
                b.SetResourceReference(Border.BorderBrushProperty, brushKey);
                b.SetResourceReference(Border.BorderThicknessProperty, thicknessKey);
                if (marginKey != null) b.SetResourceReference(MarginProperty, marginKey);
                Grid.SetRow(b, row);
                Panel.SetZIndex(b, 11);
                grid.Children.Add(b);
            }
            Ring("PaneBevelDarkBrush", "PaneBevelLightThickness", null);
            Ring("PaneBevelLightBrush", "PaneBevelDarkThickness", null);
            Ring("PaneBevelDark2Brush", "PaneBevel2LightThickness", "PaneBevelInnerMargin");
            Ring("PaneBevelLight2Brush", "PaneBevel2DarkThickness", "PaneBevelInnerMargin");
        }

        private static Button CaptionButton(string? glyph, string styleKey, Action onClick)
        {
            var b = new Button();
            if (Application.Current?.TryFindResource(styleKey) is Style s) b.Style = s;
            if (glyph != null)
            {
                b.Content = CaptionGlyph(glyph);
                b.SetResourceReference(ForegroundProperty, "CaptionGlyphBrush");
            }
            b.Click += (_, _) => onClick();
            return b;
        }

        /// <summary>
        /// A caption glyph in BOTH of the app's representations, swapped by the theme - the same
        /// pair MainWindow.xaml builds for its own minimize and maximize buttons.
        ///
        /// This window used to set the button's Content to a bare Segoe MDL2 character, which is
        /// only the first half. A flat theme collapses CaptionFontGlyphVisibility and shows the
        /// DRAWN glyph instead, because Win98's minimize is a short bar resting near the bottom of
        /// the button rather than a vertically centered dash - so on 98SE the graph's minimize sat
        /// visibly higher than the main window's right beside it (2026-08-25).
        ///
        /// The drawn shapes and their offsets are MainWindow's, including the 1px lift on the
        /// maximize box: a 9px box in a 16px button leaves 3.5px each side and WPF rounds that
        /// down on top, which reads as the icon sitting low.
        /// </summary>
        private static UIElement CaptionGlyph(string fontGlyph)
        {
            var host = new Grid();
            host.SetResourceReference(HeightProperty, "CaptionButtonHeight");

            var font = new Glyph
            {
                Text = fontGlyph,
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 10,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            font.SetResourceReference(TextBlock.FontWeightProperty, "CaptionGlyphWeight");
            font.SetResourceReference(VisibilityProperty, "CaptionFontGlyphVisibility");
            host.Children.Add(font);

            // MINIMIZE: a short thick bar on the BOTTOM, not centered.
            if (fontGlyph == "")
            {
                var bar = new System.Windows.Shapes.Rectangle
                {
                    Width = 6, Height = 2,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 0, 3),
                    SnapsToDevicePixels = true,
                };
                bar.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "CaptionGlyphBrush");
                bar.SetResourceReference(VisibilityProperty, "CaptionDrawnGlyphVisibility");
                host.Children.Add(bar);
            }
            else
            {
                // MAXIMIZE / RESTORE: a box with a DOUBLED top edge, the era's title-bar stand-in.
                var box = new Grid
                {
                    Width = 9, Height = 9,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 1),
                    SnapsToDevicePixels = true,
                };
                box.SetResourceReference(VisibilityProperty, "CaptionDrawnGlyphVisibility");
                var outline = new System.Windows.Shapes.Rectangle
                { StrokeThickness = 1, Fill = Brushes.Transparent };
                outline.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "CaptionGlyphBrush");
                box.Children.Add(outline);
                var cap = new System.Windows.Shapes.Rectangle
                { Height = 2, VerticalAlignment = VerticalAlignment.Top };
                cap.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "CaptionGlyphBrush");
                box.Children.Add(cap);
                host.Children.Add(box);
            }
            return host;
        }

        private void ToggleMaximize() =>
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

        // Rebuilds BOTH representations, never a bare glyph string: assigning one here would
        // replace the two-layer Grid the button was built with, and the drawn 98SE box would
        // vanish the first time the window was maximized.
        private void SyncMaxGlyph() =>
            _maxBtn.Content = CaptionGlyph(WindowState == WindowState.Maximized ? "" : "");

        // ── Data ─────────────────────────────────────────────────────────────────────────

        /// <summary>Reads the database once. Ghost nodes stand in for link targets no note carries
        /// - a note you keep pointing at and have not written is worth seeing, not hiding.</summary>
        private void Build()
        {
            // Group colors, so a node can be painted by which part of the notebook it lives in.
            // The colors already exist and already mean something to the reader - they are the
            // ones on the sidebar's group headers - so this needs no new palette and no legend
            // beyond the groups themselves.
            var groupColor = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, _, color) in NoteStore.ListGroups())
                if (!string.IsNullOrWhiteSpace(color)) groupColor[name] = color;

            var byId = new Dictionary<long, Node>();
            foreach (var n in NoteStore.List())
            {
                if (string.IsNullOrWhiteSpace(n.Title)) continue;
                var node = new Node { Id = n.Id, Title = n.Title, Group = n.Notebook ?? "" };
                // Walk up the group path: a note in "Client sites/Northwind Dental" takes that
                // group's color, or its parent's if only the parent is colored.
                string path = node.Group;
                while (path.Length > 0)
                {
                    if (groupColor.TryGetValue(path, out string? c)) { node.GroupHex = c; break; }
                    int cut = path.LastIndexOf(NoteStore.GroupSep, StringComparison.Ordinal);
                    if (cut < 0) break;
                    path = path[..cut];
                }
                byId[n.Id] = node;
            }

            var ghosts = new Dictionary<string, Node>(StringComparer.OrdinalIgnoreCase);
            var pairs = new List<(Node, Node)>();
            foreach (var (srcId, dstId, target) in NoteStore.AllLinks())
            {
                if (!byId.TryGetValue(srcId, out var a)) continue;
                Node b;
                if (dstId >= 0)
                {
                    if (!byId.TryGetValue(dstId, out var found)) continue;
                    b = found;
                }
                else
                {
                    if (!ghosts.TryGetValue(target, out var g))
                        ghosts[target] = g = new Node { Id = -1, Title = target, Ghost = true };
                    b = g;
                }
                if (ReferenceEquals(a, b)) continue;   // a note linking itself is not an edge
                pairs.Add((a, b));
                a.Degree++; b.Degree++;
            }

            // ISOLATED NOTES ARE LEFT OUT on purpose. A new database is a hundred notes with no
            // links, and a hundred unconnected dots says nothing - the graph is about structure.
            foreach (var n in byId.Values.Where(n => n.Degree > 0)) _nodes.Add(n);
            _nodes.AddRange(ghosts.Values);

            // A group filter is applied LAST, over the finished graph, and keeps anything the
            // group touches rather than only the group itself: a subject's shape includes what it
            // reaches out to. Subgroups count as inside, since the path is a prefix.
            if (_groupFilter is string gf && gf.Length > 0)
            {
                bool InGroup(Node v) =>
                    !v.Ghost && (v.Group.Equals(gf, StringComparison.OrdinalIgnoreCase)
                                 || v.Group.StartsWith(gf + NoteStore.GroupSep, StringComparison.OrdinalIgnoreCase));

                var keep = new HashSet<Node>(_nodes.Where(InGroup));
                foreach (var (a, b) in pairs)
                {
                    if (InGroup(a)) keep.Add(b);
                    if (InGroup(b)) keep.Add(a);
                }
                _nodes.RemoveAll(v => !keep.Contains(v));
                pairs.RemoveAll(p => !keep.Contains(p.Item1) || !keep.Contains(p.Item2));
                // Degrees were counted against the whole notebook; recount so node size reflects
                // the graph actually on screen.
                foreach (var v in _nodes) v.Degree = 0;
                foreach (var (a, b) in pairs) { a.Degree++; b.Degree++; }
            }
            BuildVisuals(pairs);
        }

        /// <summary>A theme brush as a FROZEN snapshot. Thousands of dots share it, and an unfrozen
        /// brush keeps a list of every element using it, so sharing one cost time that grew with
        /// the square of the node count.</summary>
        private static Brush Res(string key, Color fallback)
        {
            var brush = Application.Current?.TryFindResource(key) as Brush ?? new SolidColorBrush(fallback);
            if (brush.IsFrozen || !brush.CanFreeze) return brush;
            brush = brush.Clone();
            brush.Freeze();
            return brush;
        }

        /// <summary>Creates every visual ONCE. Nothing here runs again while the window is open.</summary>
        private void BuildVisuals(List<(Node A, Node B)> pairs)
        {
            // THE TEXT AND THE EDGES TAKE LIVE REFERENCES, not Res() snapshots - see the labels
            // below. Res is still right for the two that feed drawing LOGIC rather than a single
            // property: accent is copied onto every node and compared against GroupBrush by the
            // color-by-group mode, which needs a value it can hold, not a deferred lookup.
            var accent = Res("AccentFillBrush", Color.FromRgb(0xB8, 0x29, 0xFF));
            var ghostBrush = Res("MutedTextBrush", Color.FromRgb(0x88, 0x88, 0x88));
            // ONE frozen shadow for every node. Frozen means WPF can share it across the whole
            // canvas instead of tracking one per element, which matters when there are hundreds.
            var dotShadow = new DropShadowEffect
            {
                Color = Colors.Black, BlurRadius = 5, ShadowDepth = 1.5, Direction = 270,
                Opacity = 0.45, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance,
            };
            dotShadow.Freeze();

            // ONE Path for every edge, added first so the nodes sit above the lines. Forty Line
            // elements meant forty things for WPF to measure and arrange on each frame; one Path
            // with a rebuilt geometry is a single render-level change.
            _edgeLayer = new System.Windows.Shapes.Path
            {
                StrokeThickness = 1,
                Opacity = 0.45,
                IsHitTestVisible = false,
            };
            _edgeLayer.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "DimTextBrush");
            _canvas.Children.Add(_edgeLayer);
            foreach (var (a, b) in pairs) _edges.Add((a, b));

            foreach (var n in _nodes)
            {
                n.R = Math.Min(22, 6 + Math.Sqrt(n.Degree) * 3);   // size carries degree: hubs stand out
                n.Accent = accent;
                n.GroupBrush = ParseBrush(n.GroupHex) ?? accent;
                n.Dot = new System.Windows.Shapes.Path
                {
                    Width = n.R * 2, Height = n.R * 2,
                    Fill = n.Ghost ? Brushes.Transparent : accent,
                    Stroke = n.Ghost ? ghostBrush : accent,
                    StrokeThickness = n.Ghost ? 1.4 : 0,
                    StrokeDashArray = n.Ghost ? [3, 2] : null,
                    Cursor = n.Ghost ? Cursors.Arrow : Cursors.Hand,
                    ToolTip = n.Ghost
                        ? n.Title + "  (no note yet)"
                        : (n.GroupLeaf.Length > 0 ? n.Title + "\n" + n.GroupLeaf : n.Title),
                    Tag = n,
                    // A small shadow lifts the nodes off the field so the edges read as passing
                    // BEHIND them. Shared and frozen - one effect object for every node, because
                    // an Effect each would be one offscreen surface each.
                    Effect = dotShadow,
                };
                n.Label = new TextBlock
                {
                    Text = n.Title.Length > 28 ? n.Title[..28] + "..." : n.Title,
                    FontSize = 11, IsHitTestVisible = false,
                };
                // A LIVE reference, not a snapshot. These labels held whatever TextBrush was
                // current when the window was built, so opening the graph once under 98SE - the
                // one theme in the family with BLACK text, where the other twelve are light - left
                // near-black titles on every dark theme afterwards. It looked like twelve palettes
                // needing tweaks and was one stale brush (2026-08-25).
                n.Label.SetResourceReference(TextBlock.ForegroundProperty,
                                             n.Ghost ? "MutedTextBrush" : "TextBrush");
                // NOT measured here. It isn't in the window yet, so it would be measured in another font,
                // and again with the window's first layout. Paint reads the width after that one.
                // Positioned by transform, never by Canvas.Left/Top - see Paint.
                n.Dot.RenderTransform = n.DotMove;
                n.Label.RenderTransform = n.LabelMove;
                n.Dot.MouseEnter += (_, _) => Hover(n, true);
                n.Dot.MouseLeave += (_, _) => Hover(n, false);
                _canvas.Children.Add(n.Dot);
                _canvas.Children.Add(n.Label);
            }
        }

        private double AreaW => Math.Max(80, _canvas.ActualWidth);
        private double AreaH => Math.Max(80, _canvas.ActualHeight);

        // ── The usable box ───────────────────────────────────────────────────────────────
        //
        // ONE definition, shared by the fit and by every arrange. A node is not the whole of what
        // gets drawn: its label hangs BELOW it and spills either side, and the legend owns a strip
        // along the bottom. Centering the nodes therefore does not center the ink - the drawing
        // ends up sitting high with its labels crowding the legend, which is exactly how a
        // perfectly symmetrical circle still looked off-center (2026-08-23).
        //
        // So the box below is where NODE CENTERS may go, already inset for everything that hangs
        // off them, and it is deliberately asymmetric: less room needed above a node than below.
        private const double LabelDrop = 18;    // label height under a node
        private const double LegendBand = 26;   // the legend strip along the bottom
        private const double SideRoom = 86;     // half a long label

        private (double L, double T, double R, double B) UsableBox()
        {
            double maxR = _nodes.Count == 0 ? 12 : _nodes.Max(v => v.R);
            // Once the legend has gone its strip belongs to the graph again - this is the single
            // place that has to know, because every arrangement and every fit reads the box.
            double band = _legendGone ? 0 : LegendBand;
            return (SideRoom,
                    maxR + 10,
                    Math.Max(SideRoom + 1, AreaW - SideRoom),
                    Math.Max(maxR + 11, AreaH - band - LabelDrop - maxR));
        }

        /// <summary>Puts the legend back and starts its clock again, from the "?". The band is
        /// re-reserved and the graph re-fits into the shorter box, which is the same move as the
        /// dismissal in reverse.</summary>
        private void RestoreLegend()
        {
            if (!_legendGone) return;
            _legendGone = false;
            _legendHint.Visibility = Visibility.Collapsed;
            _legend.Visibility = Visibility.Visible;
            Anim.FadeIn(_legend);
            FitAllIntoView();
            _legendFade.Start();
        }

        /// <summary>Fades the legend out and hands its strip back to the graph. Idempotent, so a
        /// second call (the timer having already fired) does nothing.</summary>
        private void DismissLegend()
        {
            _legendFade.Stop();
            if (_legendGone || _legend == null) return;
            Anim.FadeOut(_legend, () =>
            {
                // COLLAPSED, not merely transparent: a zero-opacity TextBlock still occupies its
                // corner and would keep the strip reserved in spirit if the margin ever mattered.
                _legend.Visibility = Visibility.Collapsed;
                _legendGone = true;
                // The sentence is not lost, it moves into the "?" that takes the corner over.
                _legendHint.Visibility = Visibility.Visible;
                Anim.FadeIn(_legendHint);
                // Re-fit into the taller box, so the space is actually reclaimed by the drawing
                // rather than left as a blank margin. EaseStep carries the pins along, so this is
                // safe with Hold positions on.
                FitAllIntoView();
            });
        }

        private void Seed()
        {
            double cx = AreaW / 2, cy = AreaH / 2;
            foreach (var n in _nodes)
            {
                // A ring rather than uniform noise: starting every node near the middle makes the
                // first frames an explosion, which reads as broken.
                double a = _rng.NextDouble() * Math.PI * 2;
                double r = 60 + _rng.NextDouble() * Math.Min(cx, cy);
                n.X = cx + Math.Cos(a) * r;
                n.Y = cy + Math.Sin(a) * r;
            }
            if (_nodes.FirstOrDefault(n => n.Id == _focusId) is Node f) { f.X = cx; f.Y = cy; }
            Paint();
        }

        // ── Solve, then ease ─────────────────────────────────────────────────────────────

        /// <summary>Runs the whole layout (Engine/GraphLayout.cs) on a worker and eases into the result.
        /// Safe to call as often as you like: a request made while one is running collapses into a
        /// single follow-up rather than queueing a backlog. Only the first layout and an Arrange
        /// come here. A drag places a node, and nothing else may move for it.</summary>
        private async void Resolve()
        {
            if (_nodes.Count == 0 || _solving) { _solveQueued = _nodes.Count > 0; return; }
            _solving = true;
            try
            {
                do
                {
                    _solveQueued = false;
                    double w = AreaW, h = AreaH;
                    var index = new Dictionary<Node, int>(_nodes.Count);
                    for (int i = 0; i < _nodes.Count; i++) index[_nodes[i]] = i;
                    var snap = _nodes.Select(v => (v.X, v.Y)).ToArray();
                    var edges = _edges.Select(e => (index[e.A], index[e.B])).ToArray();
                    // The box goes IN. The solver cannot ask the canvas anything from a worker
                    // thread, so the box has to travel with the work.
                    var box = UsableBox();
                    using var stop = _solver = new CancellationTokenSource();
                    double[] x, y;
                    try { (x, y) = await Task.Run(() => GraphLayout.Solve(snap, edges, w, h, box, stop.Token)); }
                    catch (OperationCanceledException) { continue; }
                    finally { _solver = null; }
                    if (stop.IsCancellationRequested) continue;

                    // ONE FIT, and it happens HERE. The solver used to finish with a fit of its
                    // own against a bare 30px margin, which knew nothing about labels or the
                    // legend - so a solved layout kept putting bottom-row labels off the edge
                    // (2026-08-23). The solver now only decides the shape; the usable box decides
                    // where it goes, and it is the same box every arrange uses.
                    FitInto(x, y);
                    for (int i = 0; i < _nodes.Count && i < x.Length; i++)
                    {
                        _nodes[i].FromX = _nodes[i].X;
                        _nodes[i].FromY = _nodes[i].Y;
                        // The solver ignores locks, so a locked note's result is thrown away here.
                        _nodes[i].ToX = _nodes[i].Locked ? _nodes[i].X : x[i];
                        _nodes[i].ToY = _nodes[i].Locked ? _nodes[i].Y : y[i];
                    }
                    _placed = true;
                    _easeStart = DateTime.UtcNow;
                    _ease.Start();
                } while (_solveQueued);
            }
            finally { _solving = false; }
        }

        /// <summary>Centers and scales a solved layout into the usable box. The single placement
        /// step: every path that produces coordinates ends here or in EaseTo, both of which use
        /// UsableBox, so nothing can land outside the window.</summary>
        private void FitInto(double[] x, double[] y)
        {
            int n = Math.Min(x.Length, y.Length);
            if (n == 0) return;
            double minX = x[0], maxX = x[0], minY = y[0], maxY = y[0];
            for (int i = 1; i < n; i++)
            {
                if (x[i] < minX) minX = x[i];
                if (x[i] > maxX) maxX = x[i];
                if (y[i] < minY) minY = y[i];
                if (y[i] > maxY) maxY = y[i];
            }
            var (l, t, r, b) = UsableBox();
            double spanX = Math.Max(1, maxX - minX), spanY = Math.Max(1, maxY - minY);
            // NO 1.0 CEILING. Refusing to enlarge meant growing the window left the graph at its
            // old size, marooned as a small cluster in the middle of all that space - which is
            // exactly what a fit is supposed to prevent (2026-08-23). It does cap eventually, so
            // a two-node graph does not become two dots at opposite corners.
            double scale = Math.Min(Math.Min((r - l) / spanX, (b - t) / spanY), MaxFitScale);
            double cx = (minX + maxX) / 2, cy = (minY + maxY) / 2;
            double tx = (l + r) / 2, ty = (t + b) / 2;
            for (int i = 0; i < n; i++)
            {
                x[i] = tx + (x[i] - cx) * scale;
                y[i] = ty + (y[i] - cy) * scale;
            }
        }

        /// <summary>THE GUARANTEE THAT EVERYTHING IS VISIBLE. Takes whatever positions the nodes
        /// currently hold - solved, arranged, dragged, pinned, any mixture - and centers and
        /// scales them into the canvas. Ignores pinning entirely, because a pin means "keep your
        /// place relative to the others", not "stay off screen".
        ///
        /// Every path that can change the available room ends here, so there is one answer to
        /// "why is a node outside the window" and it is that this did not run.</summary>
        private void FitAllIntoView()
        {
            if (_nodes.Count == 0) return;
            if (AreaW < 40 || AreaH < 40) return;

            // On their way somewhere, it is that place that has to fit. Fitting them where they happen
            // to be left a new graph on the ring it starts from, because the fit after the window's
            // first resize comes in the middle of the move into the first layout.
            bool moving = _ease.IsEnabled;
            double AtX(Node v) => moving ? v.ToX : v.X;
            double AtY(Node v) => moving ? v.ToY : v.Y;

            var (l, t, r, b) = UsableBox();
            double minX = _nodes.Min(AtX), maxX = _nodes.Max(AtX);
            double minY = _nodes.Min(AtY), maxY = _nodes.Max(AtY);
            double spanX = Math.Max(1, maxX - minX), spanY = Math.Max(1, maxY - minY);
            double availX = Math.Max(1, r - l), availY = Math.Max(1, b - t);
            double scale = Math.Min(Math.Min(availX / spanX, availY / spanY), MaxFitScale);

            double cx = (minX + maxX) / 2, cy = (minY + maxY) / 2;
            double tx = (l + r) / 2, ty = (t + b) / 2;
            foreach (var v in _nodes)
            {
                v.FromX = v.X; v.FromY = v.Y;
                v.ToX = tx + (AtX(v) - cx) * scale;
                v.ToY = ty + (AtY(v) - cy) * scale;
            }
            _easeStart = DateTime.UtcNow;
            _ease.Start();
        }

        private void EaseStep()
        {
            double t = (DateTime.UtcNow - _easeStart).TotalMilliseconds / EaseTime.TotalMilliseconds;
            if (t >= 1) { Arrive(); return; }
            // Ease-in-out: a slow start reads as the graph deciding to move, rather than
            // everything snapping away from its old position the instant you click.
            double e = t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
            foreach (var v in _nodes)
            {
                if (ReferenceEquals(v, _drag)) continue;
                v.X = v.FromX + (v.ToX - v.FromX) * e;
                v.Y = v.FromY + (v.ToY - v.FromY) * e;
            }
            Paint();
        }

        /// <summary>The end of a move: every node is where it was going.</summary>
        private void Arrive()
        {
            foreach (var v in _nodes)
            {
                v.X = v.ToX; v.Y = v.ToY;
                // A PINNED NODE'S PIN FOLLOWS IT. Anything that eases a pinned node to a new
                // place - a resize fit, a re-solve - would otherwise leave the pin at the old
                // coordinates, and the next drag would start the simulation, which writes
                // X from FixX and teleports the whole layout back to where it used to be.
                // One rule here covers every mover, so no caller has to remember it.
                if (v.FixX is not null) { v.FixX = v.X; v.FixY = v.Y; }
            }
            // The FIRST layout arrives here with nothing pinned, so hold has to be applied
            // once the nodes have somewhere to be held. Cheap, and it keeps one definition of
            // what the toggle means rather than a second one for startup.
            if (_hold) ApplyHold();
            Paint();
            _ease.Stop();     // static from here: an idle graph window costs nothing
        }

        /// <summary>True while the nodes are on their way to new places.</summary>
        internal bool IsMoving => _ease.IsEnabled;

        /// <summary>Writes positions onto visuals that already exist. No allocation, no measure.</summary>
        /// <summary>Moves everything for one frame, and does it WITHOUT TOUCHING LAYOUT.
        ///
        /// Canvas.SetLeft/SetTop invalidate the arrange pass for every element they touch, and a
        /// Line's X1/Y1 invalidate its measure - so the old version asked WPF to re-lay-out a
        /// hundred-odd elements on every frame of a drag. That is the remaining jumpiness after
        /// the timing was fixed: the math was smooth and the presentation was not.
        ///
        /// Instead each node's visuals carry a TranslateTransform, which is a RENDER-time
        /// property - writing it never invalidates layout - and all the edges are one Path whose
        /// geometry is rebuilt per frame. One geometry beats forty elements that each want
        /// measuring.</summary>
        private void Paint()
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
                foreach (var (a, b) in _edges)
                {
                    if (a.Dot.Visibility != Visibility.Visible || b.Dot.Visibility != Visibility.Visible) continue;
                    ctx.BeginFigure(LineEnd(a, b), false, false);
                    ctx.LineTo(LineEnd(b, a), true, false);
                }
            g.Freeze();   // frozen: WPF can hand it straight to the render thread
            _edgeLayer.Data = g;

            foreach (var v in _nodes)
            {
                v.DotMove.X = v.X - v.R;
                v.DotMove.Y = v.Y - v.R;
                v.LabelMove.X = v.X - v.Label.DesiredSize.Width / 2;
                v.LabelMove.Y = v.Y + v.R + 2 - v.Label.Padding.Top;
            }
        }

        // ── The piece a note is ──────────────────────────────────────────────────────────

        // Five cuts of a square, as parts of its half width from the middle: top left, top right, bottom right, bottom left.
        private static readonly double[][] Cuts =
        [
            [-0.98, -0.80, 0.84, -0.98, 0.98, 0.84, -0.86, 0.96], [-0.86, -0.98, 0.98, -0.82, 0.84, 0.98, -0.98, 0.82],
            [-0.96, -0.94, 0.80, -0.86, 0.98, 0.96, -0.82, 0.84], [-0.80, -0.86, 0.96, -0.98, 0.86, 0.82, -0.98, 0.98],
            [-0.98, -0.96, 0.94, -0.80, 0.82, 0.86, -0.84, 0.98],
        ];

        private static bool CutPaper => Application.Current?.TryFindResource("CutPaper") is true;

        /// <summary>The corners of a note's piece in its own box, the same ones each time the graph opens. Null where a note is
        /// a dot: in 98SE and in a Windows contrast theme.</summary>
        private static Point[]? PieceOf(Node n)
        {
            if (!CutPaper) return null;
            double[] c = Cuts[(n.Ghost ? n.Title.Sum(letter => letter) : (int)(n.Id % Cuts.Length)) % Cuts.Length];
            var corners = new Point[4];
            for (int i = 0; i < 4; i++) corners[i] = new Point(n.R + c[i * 2] * n.R, n.R + c[i * 2 + 1] * n.R);
            return corners;
        }

        /// <summary>Where a line to another note begins. A written note covers the line's end, so that is its middle. A note that
        /// isn't written yet is hollow, and there the line stops at its edge.</summary>
        private static Point LineEnd(Node n, Node other)
        {
            var middle = new Point(n.X, n.Y);
            if (!n.Ghost || n.Piece is not { } piece) return middle;
            double dx = other.X - n.X, dy = other.Y - n.Y;
            for (int i = 0; i < 4; i++)
            {
                Point from = piece[i], to = piece[(i + 1) % 4];
                double ex = to.X - from.X, ey = to.Y - from.Y, fx = from.X - n.R, fy = from.Y - n.R, turn = dx * ey - dy * ex;
                if (Math.Abs(turn) < 1e-9) continue;
                double along = (fx * ey - fy * ex) / turn, at = (fx * dy - fy * dx) / turn;
                if (along is > 0 and < 1 && at is >= 0 and <= 1) return new Point(n.X + dx * along, n.Y + dy * along);
            }
            return middle;
        }

        // ── Input ────────────────────────────────────────────────────────────────────────

        private Node? NodeAt(Point p) =>
            _canvas.InputHitTest(p) is System.Windows.Shapes.Path { Tag: Node n } ? n : null;

        // ── Selection ────────────────────────────────────────────────────────────────────
        //
        // The view options are worth far more against a chosen few than against one node at a
        // time: "show only what links here" over three notes is a real question, over one it is a
        // narrow one. Click selects, Ctrl+click adds, and dragging on empty space bands a
        // rectangle (2026-08-23).
        private readonly HashSet<Node> _selected = [];
        private Point _bandFrom;
        private bool _banding;
        private readonly System.Windows.Shapes.Rectangle _band = new()
        {
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            StrokeThickness = 1,
            StrokeDashArray = [3, 2],
        };

        private Node? _over;   // the note under the pointer

        private void Hover(Node n, bool on)
        {
            _over = on ? n : ReferenceEquals(_over, n) ? null : _over;
            ApplyNodeOutline(n);
        }

        // Another theme can cut the notes or not, and changes the colors picked for them.
        private void ApplyNodeTheme()
        {
            var accent = Res("AccentFillBrush", Color.FromRgb(0xB8, 0x29, 0xFF));
            foreach (var n in _nodes)
            {
                if (ReferenceEquals(n.GroupBrush, n.Accent)) n.GroupBrush = accent;   // its group has no color
                n.Accent = accent;
                ApplyNodeOutline(n);
            }
        }

        private void SetSelected(Node n, bool on)
        {
            if (on) _selected.Add(n); else _selected.Remove(n);
            ApplyNodeOutline(n);
        }

        /// <summary>Draws selection, lock and ghost onto the one outline a dot has. Selection wins
        /// the COLOR because it is what the user is doing right now, and lock owns the DASH, so a
        /// selected locked node still reads as locked instead of one state hiding the other.
        ///
        /// The ring goes outside the fill rather than replacing it, so a node keeps saying which
        /// group it belongs to whatever else is true of it.
        ///
        /// A cut piece that is picked has the selection's color, and so has its name. One with a color of
        /// its group keeps that. The ring is the words' color then, thin while the pointer is on the note.</summary>
        private void ApplyNodeOutline(Node n)
        {
            bool sel = _selected.Contains(n), over = ReferenceEquals(_over, n);
            n.Piece = PieceOf(n);
            bool cut = n.Piece != null;
            if (!n.Ghost)
            {
                bool own = _miColor.IsChecked && !ReferenceEquals(n.GroupBrush, n.Accent);
                n.Dot.Fill = cut && sel && !own ? Res("SelectionBg", Colors.Yellow) : _miColor.IsChecked ? n.GroupBrush : n.Accent;
            }
            n.Dot.Stroke = cut && (sel || over) ? Res("TextBrush", Colors.White)
                         : sel ? Res("SelectionBg", Colors.Yellow)
                         : n.Locked ? Res("PrimaryBrush", Colors.Orange)
                         : n.Ghost ? Res("MutedTextBrush", Colors.Gray)
                         : (Brush?)n.Dot.Fill;
            n.Dot.StrokeThickness = cut && sel ? 2 : sel ? 3 : n.Locked ? 2 : n.Ghost ? 1.4 : cut && over ? 1 : 0;
            double half = n.Dot.StrokeThickness / 2;
            n.Dot.Data = n.Piece is { } piece ? CutTab.Shape(CutFace.Inside(piece, half))
                : new EllipseGeometry(new Point(n.R, n.R), n.R - half, n.R - half);
            // Room round the name for the color it stands on while its note is picked.
            n.Label.Padding = cut ? new Thickness(5, 1, 5, 1) : new Thickness(0);
            if (cut && sel) n.Label.SetResourceReference(TextBlock.BackgroundProperty, "SelectionBg");
            else n.Label.ClearValue(TextBlock.BackgroundProperty);
            n.Label.SetResourceReference(TextBlock.ForegroundProperty, cut && sel ? "SelectionFg" : n.Ghost ? "MutedTextBrush" : "TextBrush");
            // A DoubleCollection is measured in multiples of the stroke thickness, so this stays
            // the same dash pattern at either thickness rather than needing a value per state.
            n.Dot.StrokeDashArray = n.Locked ? [1.6, 1.2] : n.Ghost && !sel ? [3, 2] : null;
        }

        /// <summary>The one place allowed to change a lock, because it is the one place that keeps
        /// Locked and FixX/FixY agreeing with each other. Locking captures where the node is
        /// standing; unlocking hands it back to whatever Pin all Notes is currently set to.</summary>
        private void SetLock(Node n, bool on)
        {
            n.Locked = on;
            if (on) { n.FixX = n.X; n.FixY = n.Y; n.VX = 0; n.VY = 0; }
            else if (_hold) { n.FixX = n.X; n.FixY = n.Y; }
            else { n.FixX = null; n.FixY = null; }
            ApplyNodeOutline(n);
        }

        private void ClearSelection()
        {
            foreach (var n in _selected.ToList()) SetSelected(n, false);
            _selected.Clear();
        }

        /// <summary>What the menu acts on: the selection when there is one, otherwise just the
        /// node under the pointer. So the menu reads the same whether or not anything is selected.
        /// </summary>
        private List<Node> MenuTargets() =>
            _selected.Count > 0 ? [.. _selected]
            : _menuNode != null ? [_menuNode] : [];

        /// <summary>What a lock acts on. The menu's targets minus ghosts: a ghost is a title
        /// somebody linked to and has not written yet, so there is no note to record the lock
        /// against and it could not survive the window closing.</summary>
        private List<Node> LockTargets() => [.. MenuTargets().Where(v => !v.Ghost)];

        private void LockMenuTarget(bool on)
        {
            foreach (var v in LockTargets()) SetLock(v, on);
            Paint();
        }

        // ── THE LIVE DRAG, on d3-force's model ───────────────────────────────────────────
        //
        // Ported as BEHAVIOR, not code. d3 holds a dragged node at a fixed position (fx/fy),
        // keeps the simulation warm at a low fixed alpha for as long as the button is down, and
        // drops alpha to zero on release. The result is the thing every attempt here missed:
        //
        //   Motion happens WHILE YOU HOLD THE NODE, where you can see your own hand causing it,
        //   and stops the instant you let go.
        //
        // Every earlier version ran the layout AFTER the drop, which is why the movement always
        // read as random - it happened when the user was no longer doing anything, so nothing on
        // screen explained it. Same forces, same math; the difference is entirely when it runs.
        //
        // Two more things taken from d3 rather than invented:
        //   - VELOCITY IS CARRIED between ticks and decayed (velocityDecay), instead of a fresh
        //     displacement per pass clamped to a "temperature". Momentum settles; a clamp lurches.
        //   - ALPHA SCALES THE FORCES rather than capping the step, so a cooling simulation eases
        //     off smoothly instead of moving at a fixed rate and then stopping dead.
        // DRIVEN BY THE FRAME CLOCK, not a timer. A DispatcherTimer fires off the dispatcher
        // queue whenever it gets scheduled - the gap between ticks wobbles, and since the
        // integrator advances by a fixed amount per tick, uneven ticks are literally uneven
        // motion. CompositionTarget.Rendering fires exactly once per composition frame, in step
        // with what is actually being drawn, which is the difference between "roughly 30 times a
        // second" and "every frame" (2026-08-23).
        //
        // The step is also SCALED BY REAL ELAPSED TIME, so a dropped frame produces one larger
        // step rather than a stall followed by a lurch.
        private bool _liveOn;
        private TimeSpan _lastFrame;
        private const double LiveAlpha = 0.28;      // d3's drag alphaTarget is 0.3
        private const double VelocityDecay = 0.6;   // d3's default

        // ── THE DRAG IS LOCAL ────────────────────────────────────────────────────────────
        //
        // Only what you grab and what it is JOINED TO may move; everything else is frozen for
        // the duration of the drag. Letting the whole graph respond meant dragging one node in a
        // circle applied the global force model to a shape that is not a force equilibrium, and
        // the entire ring collapsed inward - which is not "the neighbors got out of the way", it
        // is the layout being silently replaced while you hold a node.
        //
        // One hop, because that is the relationship a reader can actually see on screen: the
        // lines leaving the node you are holding are exactly the things that move.
        private const int LiveHops = 1;
        private readonly HashSet<Node> _liveSet = [];

        /// <summary>Exactly the nodes under the cursor right now. The visualizer suspends pinning
        /// for everything EXCEPT these, so a note you have hold of still tracks your hand while
        /// the rest of the graph drifts around it.</summary>
        private readonly HashSet<Node> _carried = [];

        // ── VISUALIZER ───────────────────────────────────────────────────────────────────
        //
        // The graph as something to leave running rather than something to read. Three things
        // together, none of them useful and that is the point:
        //
        //   BREATHING - the ideal link length is modulated by a slow sine, so the whole graph
        //               expands and contracts and never reaches the equilibrium it would
        //               otherwise settle into after a second. This is the squishy motion the
        //               drag used to produce everywhere, given somewhere it belongs.
        //   ROTATION  - the layout turns about the center of the box. Coordinates are rotated
        //               rather than the canvas, so the labels stay upright instead of going
        //               round with it and ending up upside down.
        //   NO PINS   - "Pin all Notes" is suspended while this runs. Holding everything still
        //               and then asking it to drift is a contradiction, and the pins are not
        //               cleared, only ignored, so switching the visualizer off puts the graph
        //               straight back under whatever the toggle says.
        private bool _visualizer;
        private double _breath;                       // phase of the expand/contract cycle
        private const double SpinPerSec = 0.10;       // radians, about 60s for a full turn
        private const double BreathPerSec = 0.55;     // radians
        private const double BreathDepth = 0.22;      // +/- share of the ideal link length
        private double _spinScale = 1;                // fitted link length over the natural one
        private double _spinEase;                     // 0 to 1, ramps the forces in at the start
        private const double SpinEaseSecs = 0.5;      // long enough to absorb the fit, short
                                                      // enough that the graph still feels alive

        /// <summary>The nodes allowed to move during this drag: the carried set plus everything
        /// within LiveHops edges of it.</summary>
        private void BuildLiveSet(List<Node> carried)
        {
            _liveSet.Clear();
            foreach (var v in carried) _liveSet.Add(v);

            var adj = new Dictionary<Node, List<Node>>(_nodes.Count);
            foreach (var (a, b) in _edges)
            {
                if (!adj.TryGetValue(a, out var la)) adj[a] = la = [];
                if (!adj.TryGetValue(b, out var lb)) adj[b] = lb = [];
                la.Add(b); lb.Add(a);
            }

            var frontier = new List<Node>(carried);
            for (int hop = 0; hop < LiveHops && frontier.Count > 0; hop++)
            {
                var next = new List<Node>();
                foreach (var v in frontier)
                    if (adj.TryGetValue(v, out var ns))
                        foreach (var nb in ns)
                            if (_liveSet.Add(nb)) next.Add(nb);
                frontier = next;
            }
        }

        private void SetVisualizer(bool on)
        {
            _visualizer = on;
            // The picker only means anything while the cycle is running.
            _miShape?.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (on)
            {
                // FIT TO A CIRCLE FIRST. The ordinary fit fills the box, and a layout that fills a
                // wide box has corners that leave it the moment it turns - the clamp would then
                // drag those nodes along the edge and the spin would look like it was grinding
                // against the sides. Sizing to the inscribed circle means every rotation of the
                // layout is still inside the box.
                FitForSpin();
                // STARTS FREE, on shape 0, so the visualizer opens on the physics-only layout it
                // always did and the shuffle begins from there - turning it on never yanks the
                // graph straight into a template. Shape 0 sets no targets, which ClearTargets has
                // already done, so there is nothing to apply.
                _shape = 0;
                _shapeAge = 0;
                ClearTargets();
                _legendFade.Stop();
                DismissLegend();   // nothing to read while it is just running
                StartLive();
            }
            else
            {
                StopLive();
                ClearTargets();
                // Back under whatever the pin toggle says, at wherever the spin left things.
                ApplyHold();
                Paint();
            }
        }

        /// <summary>Scales the layout about its centroid so that its furthest node sits inside the
        /// largest circle the usable box holds. Rotation is then closed: no angle can put anything
        /// outside.</summary>
        private void FitForSpin()
        {
            if (_nodes.Count == 0) return;
            var (l, t, r, b) = UsableBox();
            double cx = (l + r) / 2, cy = (t + b) / 2;
            double radius = Math.Max(20, Math.Min(r - l, b - t) / 2);
            double far = _nodes.Max(v => Math.Sqrt((v.X - cx) * (v.X - cx) + (v.Y - cy) * (v.Y - cy)));
            double scale = far < 1 ? 1 : Math.Min(radius / far, MaxFitScale);
            foreach (var v in _nodes)
            {
                v.X = cx + (v.X - cx) * scale;
                v.Y = cy + (v.Y - cy) * scale;
                v.VX = 0; v.VY = 0;
            }

            // How far the fitted layout sits from the link length the simulation would pick on its
            // own, MEASURED rather than accumulated: the visualizer can be toggled repeatedly and a
            // running product would compound every time. Clamped, so a degenerate layout - one edge,
            // or every node stacked - cannot hand the physics an absurd target.
            double natural = NaturalK();
            double mean = _edges.Count == 0 ? 0 : _edges.Average(e =>
            {
                double dx = e.A.X - e.B.X, dy = e.A.Y - e.B.Y;
                return Math.Sqrt(dx * dx + dy * dy);
            });
            _spinScale = mean < 1 || natural < 1 ? 1 : Math.Max(0.5, Math.Min(2.0, mean / natural));
            _spinEase = 0;
            Paint();
        }

        // ── The shuffle ──────────────────────────────────────────────────────────────────

        private int _shape;                           // 0 is the free, physics-only layout
        private double _shapeAge;                     // seconds spent in the current shape
        private const double ShuffleSecs = 22;
        private bool _shaped;                         // a template is up, not the free layout
        private const double ShapePull = 0.18;
        // How much of the ordinary physics survives underneath a template. A SHAPE IS ITSELF A
        // LAYOUT FORCE, and at full strength the others simply beat it: gravity alone is
        // 0.022 per pixel of distance from the center, so on a ring of radius 300 it pulls
        // 6.6 a frame inward while the pull only answers with 0.18 per pixel of ERROR - the ring
        // collapsed about 110px before the two balanced, and the repulsion between close
        // neighbors was stronger still. That is why the first attempt just nudged the blob.
        private const double ShapedForceMix = 0.35;
        private const int ShapeCount = 6;

        /// <summary>
        /// Aims every placeable node at a point. The pull is ADDED to the simulation rather than
        /// written over it, which is the whole design: the springs and the collision still shape
        /// the detail, the shape arrives as a drift instead of a snap, and nothing has to stop the
        /// visualizer to place anything. EaseTo cannot be reused here for exactly that reason - it
        /// turns the visualizer off so there is only ever one writer.
        /// </summary>
        private void SetTargets(List<Node> order, Func<int, int, Point> place)
        {
            ClearTargets();
            for (int i = 0; i < order.Count; i++)
            {
                var p = place(i, order.Count);
                order[i].TX = p.X;
                order[i].TY = p.Y;
            }
        }

        private void ClearTargets()
        {
            foreach (var v in _nodes) { v.TX = null; v.TY = null; }
            _shaped = false;
        }

        private List<Node> ShapeOrder() =>
            [.. Placeable().OrderBy(v => v.Group, StringComparer.OrdinalIgnoreCase)
                           .ThenBy(v => v.Title, StringComparer.OrdinalIgnoreCase)];

        // The Shape row's keys. _miShape stands for the whole row: it is collapsed while the
        // visualizer is off, and DialogShortcuts will not fire a collapsed control, so Alt+S is
        // dead exactly when there is no row to go to. _shapeRows carry Alt+1 to Alt+6. Neither
        // is ever shown; the canvas card draws the row itself (BuildCanvasCard).
        private MenuItem _miShape = null!;
        private readonly List<MenuItem> _shapeRows = [];

        /// <summary>The six shapes' full names, for the tooltips on the Shape row. Three of the six
        /// reuse the Arrange names: they ARE those shapes, and two names for one thing is how a
        /// menu starts lying.</summary>
        private static string[] ShapeNames() =>
        [
            Str("Str_Ctx_GraphShapeFree", "As it falls"),
            Str("Str_Ctx_GraphArrangeCircle", "In a circle"),
            Str("Str_Ctx_GraphArrangeGrid", "In a grid"),
            Str("Str_Ctx_GraphArrangeGroups", "By group"),
            Str("Str_Ctx_GraphShapeSpiral", "Sunflower"),
            Str("Str_Ctx_GraphShapeWave", "Wave"),
        ];

        /// <summary>The same six, as short as a segment needs. Circle, Grid and Groups are the
        /// Arrange strip's captions, for the same reason the full names are shared.</summary>
        private static string[] ShapeCaptions() =>
        [
            Str("Str_GraphCard_Free", "Free"),
            Str("Str_GraphCard_Circle", "Circle"),
            Str("Str_GraphCard_Grid", "Grid"),
            Str("Str_GraphCard_Groups", "Groups"),
            Str("Str_GraphCard_Spiral", "Spiral"),
            Str("Str_GraphCard_Wave", "Wave"),
        ];

        private void BuildShapeKeys()
        {
            _miShape = new MenuItem { Header = Str("Str_Ctx_GraphShape", "Shape"), Visibility = Visibility.Collapsed };
            string[] names = ShapeNames();
            for (int i = 0; i < ShapeCount; i++)
            {
                int shape = i;   // captured per row, not the loop variable's final value
                var row = new MenuItem { Header = names[i] };
                DialogShortcuts.Bind(this, row, ShapeGesture(shape), Key.D1 + shape, ModifierKeys.Alt,
                                     () => PickShape(shape), () => _visualizer);
                _shapeRows.Add(row);
            }
        }

        private static string ShapeGesture(int shape) => "Alt+" + (shape + 1);

        private void PickShape(int shape)
        {
            _shape = shape;
            _shapeAge = 0;   // picking one restarts its full turn on screen
            ApplyShape(shape);
        }

        /// <summary>Advances to the next shape. Called on the timer and by the N key.</summary>
        private void NextShape()
        {
            _shapeAge = 0;
            _shape = (_shape + 1) % ShapeCount;
            ApplyShape(_shape);
        }

        /// <summary>
        /// Every shape is sized to the INSCRIBED circle of the usable box, never to the box, so no
        /// angle of the spin can carry a node outside and leave it grinding along the clamp - the
        /// same reason FitForSpin exists.
        /// </summary>
        private void ApplyShape(int shape)
        {
            var order = ShapeOrder();
            if (order.Count == 0) { ClearTargets(); return; }
            var (bl, bt, br, bb) = UsableBox();
            double cx = (bl + br) / 2, cy = (bt + bb) / 2;
            double rad = Math.Max(40, Math.Min(br - bl, bb - bt) / 2);

            switch (shape)
            {
                // FREE: no targets at all - the shape the physics alone makes, which is what the
                // visualizer showed before it shuffled. Kept in the rotation so the cycle always
                // returns to the honest layout instead of only ever showing templates.
                default:
                    ClearTargets();
                    break;

                case 1:   // one ring, the Arrange menu's circle
                    SetTargets(order, (i, n) =>
                    {
                        double a = i / (double)Math.Max(1, n) * Math.PI * 2 - Math.PI / 2;
                        return new Point(cx + Math.Cos(a) * rad, cy + Math.Sin(a) * rad);
                    });
                    break;

                case 2:   // rows and columns. The side is rad*sqrt(2), so the grid's own corners
                          // land exactly on the inscribed circle and it stays in the box.
                    {
                        int cols = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(order.Count)));
                        double side = rad * 1.41421356;
                        int rows = Math.Max(1, (int)Math.Ceiling(order.Count / (double)cols));
                        double stepX = cols <= 1 ? 0 : side / (cols - 1);
                        double stepY = rows <= 1 ? 0 : side / (rows - 1);
                        SetTargets(order, (i, _) => new Point(
                            cx - side / 2 + i % cols * stepX,
                            cy - side / 2 + i / cols * stepY));
                    }
                    break;

                case 3:   // a small ring per group, the groups themselves spaced around a larger
                          // one. The visualizer's answer to "how is this notebook organized".
                    {
                        var groups = order.GroupBy(v => v.Ghost ? "￿" : v.Group, StringComparer.OrdinalIgnoreCase)
                                          .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase).ToList();
                        ClearTargets();
                        for (int gi = 0; gi < groups.Count; gi++)
                        {
                            var members = groups[gi].ToList();
                            double ga = gi / (double)groups.Count * Math.PI * 2 - Math.PI / 2;
                            double gr = groups.Count == 1 ? 0 : rad * 0.58;
                            double gx = cx + Math.Cos(ga) * gr, gy = cy + Math.Sin(ga) * gr;
                            double mr = Math.Min(rad * 0.34, 18 + members.Count * 4);
                            for (int mi = 0; mi < members.Count; mi++)
                            {
                                if (members.Count == 1) { members[mi].TX = gx; members[mi].TY = gy; continue; }
                                double a = mi / (double)members.Count * Math.PI * 2;
                                members[mi].TX = gx + Math.Cos(a) * mr;
                                members[mi].TY = gy + Math.Sin(a) * mr;
                            }
                        }
                    }
                    break;

                case 4:   // PHYLLOTAXIS - the golden angle, which is what a sunflower head does.
                          // Even density at every radius, so it reads as one disc rather than as
                          // concentric rings, and it turns beautifully.
                    SetTargets(order, (i, n) =>
                    {
                        double a = i * 2.39996322972865332;
                        double r = rad * Math.Sqrt((i + 0.5) / Math.Max(1, n));
                        return new Point(cx + Math.Cos(a) * r, cy + Math.Sin(a) * r);
                    });
                    break;

                case 5:   // a band across the middle, ordered by how linked a note is, so the hubs
                          // ride the crests. Kept inside the inscribed circle: the far corner of
                          // this one sits at about 0.98 of the radius.
                    {
                        var byDegree = Placeable().OrderByDescending(v => v.Degree)
                                                  .ThenBy(v => v.Title, StringComparer.OrdinalIgnoreCase).ToList();
                        SetTargets(byDegree, (i, n) =>
                        {
                            double t = n <= 1 ? 0.5 : i / (double)(n - 1);
                            return new Point(cx + (t - 0.5) * rad * 1.76,
                                             cy + Math.Sin(t * Math.PI * 3) * rad * 0.42);
                        });
                    }
                    break;
            }

            // Derived from what was actually placed rather than set in each branch, so it cannot
            // drift out of step with the targets it describes.
            _shaped = _nodes.Any(v => v.TX is not null);
        }

        /// <summary>The link length the simulation settles at for this window and node count, with
        /// no fit or breathing applied. One definition, because FitForSpin has to compare the
        /// layout against the same number LiveTick pushes toward.</summary>
        private double NaturalK() =>
            Math.Min(Math.Sqrt(AreaW * AreaH / Math.Max(1, _nodes.Count)) * 0.62, 130);

        private void StartLive()
        {
            if (_liveOn) return;
            _liveOn = true;
            _lastFrame = TimeSpan.Zero;
            CompositionTarget.Rendering += OnFrame;
        }

        private void OnFrame(object? sender, EventArgs e)
        {
            // Rendering can fire more than once for the same frame time; skipping the duplicate
            // avoids advancing the simulation twice for one painted frame.
            if (e is not RenderingEventArgs r) return;
            if (r.RenderingTime == _lastFrame) return;
            double dt = _lastFrame == TimeSpan.Zero ? 1
                      : (r.RenderingTime - _lastFrame).TotalMilliseconds / 16.67;
            _lastFrame = r.RenderingTime;
            LiveTick(Math.Max(0.2, Math.Min(3, dt)));   // bounded: a long stall must not explode
        }

        private void LiveTick(double dt)
        {
            int n = _nodes.Count;
            if (n == 0) { StopLive(); return; }
            var (bl, bt, br, bb) = UsableBox();
            double k = NaturalK();
            double alpha = LiveAlpha;
            if (_visualizer)
            {
                // THE FORCES EASE IN, and this is what stopped the visualizer bouncing four or
                // five times before it settled into the spin. FitForSpin snaps the layout onto the
                // inscribed circle; the simulation then pulls it back toward its own equilibrium,
                // and at full strength that correction lands as a single impulse the light damping
                // takes several swings to absorb. Spread over half a second it reads as the graph
                // gathering itself instead.
                _shapeAge += dt / 60.0;
                if (_shapeAge >= ShuffleSecs) NextShape();

                _spinEase = Math.Min(1, _spinEase + dt / (60.0 * SpinEaseSecs));
                alpha *= _spinEase * _spinEase * (3 - 2 * _spinEase);   // smoothstep

                // The other half of that bounce: the fit changed the layout's SIZE, but the
                // natural link length is computed from the window and the node count and knew
                // nothing about it - so the springs immediately hauled everything back out to the
                // unfitted scale. Scaling k by the same factor makes the fitted layout the
                // equilibrium, and there is almost nothing left to correct.
                k *= _spinScale;

                // Moving the target link length is what keeps the graph alive. Push on the
                // springs instead of on the nodes and the motion stays coherent - the whole
                // structure swells and settles rather than individual nodes twitching.
                _breath += BreathPerSec * dt / 60.0;
                k *= 1 + BreathDepth * Math.Sin(_breath);
            }
            // Repulsion and springs run at reduced strength under a template - enough to keep the
            // graph breathing and to stop nodes sitting on each other, not enough to erase the
            // shape. The collision push below is deliberately NOT scaled: overlapping labels are
            // unreadable whatever the mode.
            double force = _visualizer && _shaped ? alpha * ShapedForceMix : alpha;
            double k2 = k * k;
            // The center is needed for gravity and for the spin, both of which only run in the
            // visualizer; during a plain drag the box is used solely for the clamp at the end.
            double cx = (bl + br) / 2, cy = (bt + bb) / 2;

            // During a drag only the live set moves; everything else is frozen below. A pair with
            // no member in the live set can only push nodes that are about to be frozen, so it is
            // never visited: a frozen node pairs only with the live nodes after it.
            int[]? liveIdx = null;
            if (!_visualizer)
            {
                var found = new List<int>();
                for (int i = 0; i < n; i++) if (_liveSet.Contains(_nodes[i])) found.Add(i);
                liveIdx = [.. found];
            }
            for (int i = 0; i < n; i++)
            {
                bool iLive = liveIdx == null || _liveSet.Contains(_nodes[i]);
                int lo = i + 1, hi = n;
                if (!iLive) { int p = Array.BinarySearch(liveIdx!, i); lo = ~p; hi = liveIdx!.Length; }
                for (int jj = lo; jj < hi; jj++)
                {
                    int j = iLive ? jj : liveIdx![jj];
                    var a = _nodes[i]; var b = _nodes[j];
                    double dx = a.X - b.X, dy = a.Y - b.Y;
                    double d2 = dx * dx + dy * dy;
                    double d = Math.Sqrt(d2);
                    if (d < 0.01) continue;

                    // A DISTANCE FLOOR on the repulsion. The force is k^2/d^2, which goes to
                    // infinity as two nodes approach - so a pair that drifted close would fire
                    // each other across the window in a single frame. That is the visible
                    // "jumping". d3's manyBody has the same guard (distanceMin); here the floor
                    // is the two radii, since nodes closer than that are overlapping anyway.
                    double floor = a.R + b.R;
                    double eff = Math.Max(d, floor);
                    double f = k2 / (eff * eff) * force * dt;
                    a.VX += dx / d * f; a.VY += dy / d * f;
                    b.VX -= dx / d * f; b.VY -= dy / d * f;

                    // COLLISION, d3's forceCollide. Without it nodes settle on top of each other,
                    // the repulsion above builds up under the floor, and the pair eventually
                    // springs apart - which reads as a random jolt. Resolving the overlap
                    // directly, gently, means it never accumulates.
                    double touch = floor + 6;
                    if (d < touch)
                    {
                        double push = (touch - d) / d * 0.5 * dt;
                        a.VX += dx * push; a.VY += dy * push;
                        b.VX -= dx * push; b.VY -= dy * push;
                    }
                }
            }

            foreach (var (a, b) in _edges)
            {
                double dx = a.X - b.X, dy = a.Y - b.Y;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d < 0.01) continue;
                double f = (d - k) / d * force * 0.35 * dt;
                a.VX -= dx * f; a.VY -= dy * f;
                b.VX += dx * f; b.VY += dy * f;
            }

            foreach (var v in _nodes)
            {
                // A held node is written from its fixed position and has no velocity - d3's
                // fx/fy branch exactly. This is what makes the node track the cursor precisely
                // while everything else reacts to it.
                // A held node is honored in BOTH modes. Everything else's pin is ignored while
                // the visualizer runs - suspended, not cleared, so turning it off restores
                // whatever "Pin all Notes" was set to.
                // A LOCK outranks the visualizer. Everything else's pin is suspended while it
                // runs, but a locked node was locked precisely so that nothing moves it, and a
                // mode that quietly moves it anyway would make the lock a lie.
                bool honorPin = v.Locked || !_visualizer || _carried.Contains(v);
                if (honorPin && v.FixX is double fx && v.FixY is double fy)
                {
                    v.X = fx; v.Y = fy; v.VX = 0; v.VY = 0;
                    continue;
                }
                // OUTSIDE THE NEIGHBORHOOD: frozen. Forces from the pair loop above may have
                // landed on it, so the velocity is dropped rather than carried - otherwise it
                // would accumulate silently and fire the node off the moment it did become
                // eligible on some later drag. The visualizer moves everything, so it opts out.
                if (!_visualizer && !_liveSet.Contains(v)) { v.VX = 0; v.VY = 0; continue; }
                // GRAVITY ONLY IN THE VISUALIZER. It is a LAYOUT force - it pulls everything
                // toward the middle - so during a drag it is precisely the inward collapse that
                // had to be fixed, and on a one-hop neighborhood it would dent the ring toward
                // the center while you pull a node away from it. Left running with nothing else
                // holding the graph together, though, it is what stops the breathing pushing the
                // whole thing off into the corners.
                if (_visualizer)
                {
                    // GRAVITY STANDS DOWN UNDER A TEMPLATE. Its job is to stop the breathing
                    // carrying the graph off into the corners when nothing else holds it
                    // together - and a shape holds it together. Left running it fights every
                    // target that is not at the exact center, hardest on the ones furthest out,
                    // which is precisely how a ring gets squashed into a blob.
                    if (!_shaped)
                    {
                        v.VX += (cx - v.X) * GraphLayout.Gravity * alpha * dt;
                        v.VY += (cy - v.Y) * GraphLayout.Gravity * alpha * dt;
                    }

                    // The shape's pull runs at FULL alpha, unlike the forces above: while a
                    // template is up it is the layout force, not a hint competing with one.
                    if (v.TX is double tx && v.TY is double ty)
                    {
                        v.VX += (tx - v.X) * ShapePull * alpha * dt;
                        v.VY += (ty - v.Y) * ShapePull * alpha * dt;
                    }
                }
                // Decay raised to dt, so the damping is the same per unit of TIME rather than
                // per tick - otherwise a slow frame damps far less than two fast ones and the
                // motion visibly changes character with the frame rate.
                double decay = Math.Pow(VelocityDecay, dt);
                v.VX *= decay;
                v.VY *= decay;
                v.X += v.VX * dt;
                v.Y += v.VY * dt;
                v.X = Math.Max(bl, Math.Min(br, v.X));
                v.Y = Math.Max(bt, Math.Min(bb, v.Y));
            }

            // SPIN LAST, as a rigid turn of the whole layout about the center - after the forces
            // rather than mixed into them, so it never fights the springs and the shape you are
            // watching is the shape the simulation made. A node you are holding sits it out, or
            // the graph would be rotating out from under your cursor.
            if (_visualizer)
            {
                double a = SpinPerSec * dt / 60.0;
                double ca = Math.Cos(a), sa = Math.Sin(a);
                foreach (var v in _nodes)
                {
                    // The TARGET turns even for a node that is sitting the rotation out, so that
                    // releasing or unlocking it hands back a target still aligned with the shape
                    // rather than one left behind at the angle the spin started from.
                    if (v.TX is double tx && v.TY is double ty)
                    {
                        double tdx = tx - cx, tdy = ty - cy;
                        v.TX = cx + tdx * ca - tdy * sa;
                        v.TY = cy + tdx * sa + tdy * ca;
                    }
                    if (v.Locked || _carried.Contains(v)) continue;
                    double dx = v.X - cx, dy = v.Y - cy;
                    v.X = cx + dx * ca - dy * sa;
                    v.Y = cy + dx * sa + dy * ca;
                }
            }
            Paint();
        }

        /// <summary>Ends the live simulation and clears every velocity, so nothing drifts on
        /// after the button comes up. d3 lets alpha decay to zero instead; stopping dead is the
        /// behavior asked for here - a dropped arrangement stays exactly as dropped.</summary>
        private void StopLive()
        {
            if (_liveOn) { CompositionTarget.Rendering -= OnFrame; _liveOn = false; }
            // VELOCITIES ONLY. This used to null every FixX/FixY as well, which quietly undid the
            // pinning the rest of the window depends on: DropDraggedNode's whole promise is that a
            // node stays where it was dropped, and an arrangement pins what it places - both were
            // wiped by the next mouse-up. Releasing the button ends the MOTION; it is not a
            // decision to unpin anything, and treating it as one is what made a hand-placed
            // layout impossible to keep.
            foreach (var v in _nodes) { v.VX = 0; v.VY = 0; }
            _liveSet.Clear();
            _carried.Clear();
        }

        private void CanvasDown(object sender, MouseButtonEventArgs e)
        {
            var p = e.GetPosition(_canvas);
            var n = NodeAt(p);
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;

            if (n == null)
            {
                // Empty space: start a rubber band. A plain click here also clears the selection,
                // which is what every canvas in every app does.
                if (!ctrl) ClearSelection();
                _banding = true;
                _bandFrom = p;
                _band.Visibility = Visibility.Visible;
                _band.Stroke = Res("SelectionBg", Colors.Yellow);
                _band.Fill = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255));
                PlaceBand(p, p);
                _canvas.CaptureMouse();
                return;
            }

            if (e.ClickCount == 2) { OpenNode(n); return; }

            if (ctrl) SetSelected(n, !_selected.Contains(n));
            else if (!_selected.Contains(n)) { ClearSelection(); SetSelected(n, true); }

            // ARMED ONLY. Nothing is pinned, no simulation starts and no transition is canceled
            // until the pointer actually moves (BeginDrag, from CanvasMove). Everything this
            // gesture does up to here is selection, which must leave the layout untouched.
            _drag = n;
            _dragFrom = p;
            _dragging = false;
            _canvas.CaptureMouse();
        }

        /// <summary>The moment a press becomes a drag. Fires once, from the first move that clears
        /// the system drag threshold.</summary>
        private void BeginDrag()
        {
            _dragging = true;
            // FIX every node being carried, then run the simulation for as long as the button is
            // held. This is the whole d3 drag idiom: held nodes are pinned to the pointer, the
            // rest respond live.
            foreach (var v in DragSet()) { v.FixX = v.X; v.FixY = v.Y; }
            // Only ONE thing may write positions at a time. Grabbing a node during an Arrange
            // transition abandons the transition where it stands rather than letting two timers
            // fight over every node's coordinates.
            _ease.Stop();
            // Only worth running if something is actually free to react. After a deliberate
            // arrangement every node is pinned, so the simulation would spend a frame confirming
            // that nothing moved; CanvasMove paints the carried nodes itself, so the drag is
            // identical without it.
            _carried.Clear();
            foreach (var v in DragSet()) _carried.Add(v);
            BuildLiveSet(DragSet());
            if (_visualizer) return;   // already running, and it moves everything anyway
            // Worth running only if something in the NEIGHBORHOOD is actually free to react.
            // With hold on, or on an unconnected node, there is nothing to simulate and
            // CanvasMove paints the carried nodes itself.
            if (_liveSet.Any(v => v.FixX is null)) StartLive();
        }

        /// <summary>The nodes a drag carries: the whole selection when the grabbed node is part
        /// of it, otherwise just the grabbed node.</summary>
        /// <summary>A locked node carries nothing, including when it is part of a selection:
        /// grabbing the one node that was locked down is the clearest possible way of saying
        /// "not this one", so the gesture does nothing rather than moving its neighbors out
        /// from under it.</summary>
        private List<Node> DragSet() =>
            _drag == null || _drag.Locked ? []
            : _selected.Count > 1 && _selected.Contains(_drag) ? [.. _selected.Where(v => !v.Locked)]
            : [_drag];

        private void CanvasMove(object sender, MouseEventArgs e)
        {
            var p = e.GetPosition(_canvas);
            if (_banding) { PlaceBand(_bandFrom, p); return; }
            if (_drag == null) return;

            // Below the threshold this is still a click being held, so the layout stays frozen.
            // Windows' own drag distances, so it matches every other drag on the machine rather
            // than inventing a feel.
            if (!_dragging)
            {
                if (Math.Abs(p.X - _dragFrom.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(p.Y - _dragFrom.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                BeginDrag();
            }
            // Moves the FIXED positions, not the live ones: the tick writes X/Y from these, so
            // the carried nodes track the cursor exactly while everything else reacts.
            double ddx = p.X - _drag.X, ddy = p.Y - _drag.Y;
            foreach (var v in DragSet()) { v.FixX = v.X + ddx; v.FixY = v.Y + ddy; }
            // Paint immediately as well, so the node under the cursor never lags the pointer by
            // a tick even if the simulation is a frame behind.
            foreach (var v in DragSet())
            {
                if (v.FixX is double fx) v.X = fx;
                if (v.FixY is double fy) v.Y = fy;
            }
            Paint();
        }

        private void PlaceBand(Point a, Point b)
        {
            double x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y);
            _band.Width = Math.Abs(a.X - b.X);
            _band.Height = Math.Abs(a.Y - b.Y);
            Canvas.SetLeft(_band, x);
            Canvas.SetTop(_band, y);
        }

        private void FinishBand(Point to)
        {
            _banding = false;
            _band.Visibility = Visibility.Collapsed;
            var r = new Rect(new Point(Math.Min(_bandFrom.X, to.X), Math.Min(_bandFrom.Y, to.Y)),
                             new Size(Math.Abs(_bandFrom.X - to.X), Math.Abs(_bandFrom.Y - to.Y)));
            if (r.Width < 3 && r.Height < 3) return;   // a click, not a band
            foreach (var v in _nodes)
                if (v.Dot.Visibility == Visibility.Visible && r.Contains(new Point(v.X, v.Y)))
                    SetSelected(v, true);
        }

        /// <summary>Ends a drag and PINS the node where it was dropped. Without the pin the layout
        /// pulled it straight back to where the forces wanted it, and nothing that was moved
        /// stayed where it was put. A pinned node also anchors its neighbors, so
        /// arranging a graph by hand actually holds.</summary>
        private void DropDraggedNode()
        {
            if (_drag == null) return;
            bool moved = _dragging;
            // Captured BEFORE _drag is cleared - DragSet reads _drag, so afterwards it is empty.
            var carried = DragSet();
            _drag = null;
            _dragging = false;
            _canvas.ReleaseMouseCapture();
            _carried.Clear();
            // A press that never moved pinned nothing and started nothing, so there is nothing to
            // unwind - and crucially no StopLive/Paint that could nudge the layout.
            if (!moved) return;
            // The visualizer owns the simulation for as long as it is on; a drop must not stop it.
            if (_visualizer)
            {
                if (!_hold) foreach (var v in carried) { v.FixX = null; v.FixY = null; }
                return;
            }
            // STOPS DEAD. d3 lets alpha decay to zero over a second or so after release; here it
            // ends immediately, because post-release movement is the exact thing that was
            // reported as wrong three times running - it happens when the user is no longer
            // doing anything, so nothing on screen accounts for it.
            //
            // Everything the drag rearranged stays exactly where it ended up.
            StopLive();

            // With HOLD OFF the carried nodes rejoin the simulation instead of staying pinned
            // where they were dropped. Keeping the pin is right when the user has asked for
            // things to stay put, and wrong when they have asked for a live graph - it made
            // "by connection" get progressively stickier with every drag until nothing reacted
            // any more, which is a mode quietly turning into the other mode.
            if (!_hold)
                foreach (var v in carried) { v.FixX = null; v.FixY = null; }
        }

        private void OnKey(object? sender, KeyEventArgs e)
        {
            if (e.Handled || Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) return;
            // Esc is "show everything" and NOTHING ELSE. It used to fall through to closing the
            // window, which contradicted the menu row that advertises it as Show everything and
            // meant the key for undoing a view could also throw the window away (2026-08-23).
            // This window is meant to stay open beside the notes; it closes by its X, like the
            // SketchPad and the Dictation pad.
            if (e.Key == Key.Escape)
            {
                ClearIsolation();
                ClearSelection();
                e.Handled = true;
                return;
            }
            // Keyboard access to single nodes: Tab and Shift+Tab step through them in title order,
            // Home and End jump to either end, the Apps key or Shift+F10 opens the current node's
            // menu, and Enter (below) opens it.
            if (e.Key == Key.Tab && (Keyboard.Modifiers & ~ModifierKeys.Shift) == 0)
            {
                MoveKeyboardNode(Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1);
                e.Handled = true;
                return;
            }
            if (e.Key is Key.Home or Key.End && Keyboard.Modifiers == ModifierKeys.None)
            {
                _keyNode = null;
                MoveKeyboardNode(e.Key == Key.Home ? 1 : -1);
                e.Handled = true;
                return;
            }
            if (_keyNode != null && (e.Key == Key.Apps || (e.SystemKey == Key.F10 &&Keyboard.Modifiers == ModifierKeys.Shift)))
            {
                ShowNodeMenuFor(_keyNode);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.A && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                foreach (var v in _nodes.Where(v => v.Dot.Visibility == Visibility.Visible)) SetSelected(v, true);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                CopyMenuNodeLink();
                e.Handled = true;
                return;
            }
            // The letter shortcuts below are for the bare key. With Ctrl held it is one of the
            // usual chords (refresh, print, paste, find), which must not rearrange or toggle
            // anything here. Enter still opens the node.
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && e.Key != Key.Enter) return;
            if (e.Key == Key.R) { ArrangeForce(); e.Handled = true; return; }
            if (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Control) == 0) { ArrangeCircle(); e.Handled = true; return; }
            if (e.Key == Key.G) { ArrangeGrid(); e.Handled = true; return; }
            if (e.Key == Key.B) { ArrangeByGroup(); e.Handled = true; return; }
            if (e.Key == Key.T) { ArrangeOutward(); e.Handled = true; return; }
            if (e.Key == Key.L) { Flip(_miLabels, ApplyLabelVisibility); e.Handled = true; return; }
            if (e.Key == Key.P) { SetHold(!_hold); e.Handled = true; return; }
            if (e.Key == Key.V) { SetVisualizer(!_visualizer); e.Handled = true; return; }
            // Skips to the next shape. Only while the visualizer runs - outside it there is no
            // cycle to advance, and a key that silently did nothing would just look broken.
            if (e.Key == Key.N && _visualizer) { NextShape(); e.Handled = true; return; }
            // Toggles on what is SELECTED, so K works from the keyboard with no menu open. Mixed
            // F was advertised on its menu row and on killernotes.net and had NO handler at all -
            // the one graph key that did nothing when pressed (2026-08-25). Driven from the same
            // MenuTargets the row uses, which prefers the selection, so it works from the keyboard
            // without a right-click first, exactly as K does.
            if (e.Key == Key.F)
            {
                if (MenuTargets().Count > 0) { IsolateMenuNode(); e.Handled = true; }
                return;
            }
            // selections lock, matching the card's chip: the useful direction is the one that
            // makes the whole selection agree.
            if (e.Key == Key.K)
            {
                if (LockTargets().Count > 0) { ToggleLock(); e.Handled = true; }
                return;
            }
            var n = _menuNode ?? _drag;
            if (n == null) return;
            switch (e.Key)
            {
                case Key.Enter: OpenNode(n); e.Handled = true; break;
            }
        }

        // ── Keyboard node navigation (U008) ──────────────────────────────────────────────

        private Node? _keyNode;
        private TextBlock _announcer = null!;

        /// <summary>Visible nodes in the order Tab visits them: by title, then by id so two
        /// notes with the same title keep a stable order.</summary>
        private List<Node> KeyboardOrder() =>
            [.. _nodes.Where(n => n.Dot.Visibility == Visibility.Visible)
                      .OrderBy(n => n.Title, StringComparer.CurrentCultureIgnoreCase)
                      .ThenBy(n => n.Id)];

        /// <summary>Moves the keyboard's current node forward or back, wrapping at the ends. The
        /// node becomes the selection (the ring is the visible focus) and the menu's target, so
        /// F, K, Ctrl+C and Enter act on it, and its title and link count are announced.</summary>
        internal void MoveKeyboardNode(int direction)
        {
            var order = KeyboardOrder();
            if (order.Count == 0) return;
            int at = _keyNode == null ? -1 : order.IndexOf(_keyNode);
            int next = at < 0 ? (direction > 0 ? 0 : order.Count - 1)
                              : ((at + direction) % order.Count + order.Count) % order.Count;
            _keyNode = order[next];
            _menuNode = _keyNode;
            ClearSelection();
            SetSelected(_keyNode, true);
            Announce(_keyNode.Ghost
                ? string.Format(Str("Str_Graph_GhostAnnounce", "{0}, not written yet"), _keyNode.Title)
                : string.Format(Str("Str_Graph_NodeAnnounce", "{0}, {1} links"), _keyNode.Title, _keyNode.Degree));
        }

        internal string KeyboardNodeTitle() => _keyNode?.Title ?? "";

        internal string AnnouncedText() => _announcer.Text ?? "";

        internal void ActivateKeyboardNode()
        {
            if (_keyNode != null) OpenNode(_keyNode);
        }

        private void Announce(string text)
        {
            _announcer.Text = text;
            var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(_announcer)
                       ?? System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(_announcer);
            peer?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
        }

        /// <summary>The node menu for a node chosen from the keyboard, opened beside its dot.</summary>
        private void ShowNodeMenuFor(Node n)
        {
            _menuNode = n;
            var card = BuildNodeCard(n);
            card.PlacementTarget = n.Dot;
            card.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            card.IsOpen = true;
        }

        private void OpenNode(Node n)
        {
            if (n.Ghost) { _create(n.Title); Close(); return; }
            _open(n.Id);
            Close();
        }

        // ── The cards ────────────────────────────────────────────────────────────────────
        //
        // Two right-click cards in the shape of the sidebar's note card (KillerNotes 1.7.0): one
        // about the node under the pointer, one about the graph when the click lands on empty
        // canvas. Each is BUILT WHEN IT OPENS rather than kept and retargeted. Its chips and
        // segments show state at open time, and the keys and the visualizer's timer change that
        // state while no card is up, so a card kept between opens would need every one of those
        // paths to keep it in step. Only one card is ever open, so this costs a handful of
        // elements per right-click, never one menu per node.
        //
        // Every control runs exactly what its key runs, and its tooltip names the key, so the
        // card is also the list of what the keyboard can do.

        // THE DISPLAY STATE, on rows that are never shown. The Y and H keys are bound to them
        // (DialogShortcuts needs a control to describe and to gate on), Apply* read them, and the
        // canvas card reads them when it opens, so the keys and the chips cannot disagree about
        // what is on.
        private MenuItem _miColor = null!, _miLabels = null!, _miGhosts = null!;

        // The saved arrangements, as the rows RefreshArrangeMenu builds. Alt+A is bound here. The
        // canvas card builds its own copy of the same rows (ArrangementRows), since a MenuItem can
        // only sit in one menu.
        private MenuItem _miArrange = null!;

        /// <summary>The hidden arrangement row's name, which Alt+A is described by.</summary>
        private static string CardArrangeStrip => Str("Str_Ctx_GraphArrange", "Arrange");

        private void BuildMenus()
        {
            _miColor = new MenuItem { Header = Str("Str_Ctx_GraphColor", "Color by group"), IsCheckable = true, IsChecked = true };
            _miLabels = new MenuItem { Header = Str("Str_Ctx_GraphLabels", "Show labels"), IsCheckable = true, IsChecked = true };
            _miGhosts = new MenuItem { Header = Str("Str_Ctx_GraphGhosts", "Show notes not written yet"), IsCheckable = true, IsChecked = true };
            _miArrange = new MenuItem { Header = CardArrangeStrip };
            BuildShapeKeys();

            // OPENED BY HAND, and not through the ContextMenu property. Two reasons, both of which
            // cost a round trip on 2026-08-23:
            //
            //   1. A Canvas with a null Background is NOT HIT-TESTABLE. Right-clicking the empty
            //      field never reached the canvas at all, so no menu could open there however it
            //      was wired. The canvas is given a transparent background in its constructor for
            //      exactly this - transparent is hit-testable, null is not.
            //   2. Swapping _canvas.ContextMenu inside ContextMenuOpening is too late; WPF has
            //      already decided which menu it is opening. Choosing here, before anything opens,
            //      is deterministic.
            _canvas.MouseRightButtonUp += (_, e) =>
            {
                var p = e.GetPosition(_canvas);
                _menuNode = NodeAt(p);
                ContextMenu card;
                if (_menuNode != null)
                {
                    // RIGHT-CLICK SELECTS, the way it does in every list and canvas: a node that
                    // is not already part of the selection becomes the selection, and a node that
                    // IS part of it leaves the selection alone - so right-clicking one of several
                    // chosen nodes still acts on all of them. Without this the menu could act on
                    // a node with no visible sign of which one (2026-08-23). Done BEFORE the card
                    // is built, because the lock chip reads the selection.
                    if (!_selected.Contains(_menuNode))
                    {
                        ClearSelection();
                        SetSelected(_menuNode, true);
                    }
                    card = BuildNodeCard(_menuNode);
                }
                else card = BuildCanvasCard();
                card.PlacementTarget = _canvas;
                card.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
                card.IsOpen = true;
                e.Handled = true;
            };
        }

        /// <summary>The node card: the note's title over five tiles, Open (Create on a note not
        /// written yet), Copy link, Links here, Distance and Lock in place.</summary>
        private ContextMenu BuildNodeCard(Node n)
        {
            var card = NoteCards.Menu();
            card.Items.Add(NoteCards.Header(card, n.Title, n.Ghost ? Str("Str_GraphCard_NotWritten", "Not written yet") : NodeMeta(n)));

            // LOCK, not "pin". The old pin row was an internal flag wearing a menu row - "may the
            // layout move this node" - so it needed the reader to know there was a physics
            // simulation with a per-node frozen bit before it meant anything, and unlock either
            // rearranged the whole graph or appeared to do nothing until the next layout run
            // (2026-08-23). A lock says what it does in one word, does it in every mode, and
            // survives closing the window, so none of that applies to it.
            //
            // On only when EVERY node it would act on is already locked, so on a mixed selection
            // the chip reads off and one click locks the lot - which is the useful direction, and
            // what K does. A ghost has no note to remember a lock against, so the chip is
            // disabled rather than silently doing nothing that outlives the window.
            //
            // Five tiles on the family card rules (Shell/NoteCards.cs): Open, Copy link and Links
            // here over Distance and Lock, two wider tiles so the row has no gap. Lock flips in
            // place and the card stays open.
            var targets = LockTargets();
            card.Items.Add(NoteCards.Grid(card, new[]
            {
                n.Ghost
                    ? Tile("create", "", Str("Str_GraphCard_Create", "Create"), Str("Str_Ctx_GraphCreate", "Create this note"), "Enter", () => OpenNode(n))
                    : Tile("open", "", Str("Str_GraphCard_Open", "Open"), Str("Str_Ctx_GraphOpen", "Open note"), "Enter", () => OpenNode(n)),
                Tile("copylink", "", Str("Str_GraphCard_CopyLink", "Copy link"), Str("Str_Ctx_GraphCopy", "Copy as [[link]]"), "Ctrl+C", CopyMenuNodeLink) with { Drawing = IconDrawing.CopyLink },
                Tile("linkshere", "", Str("Str_GraphCard_LinksHere", "Links here"), Str("Str_Ctx_GraphIsolate", "Show only what links here"), "F", IsolateMenuNode),
                // "Arrange by distance" belongs HERE, on the note, not on the canvas card. It lays
                // the graph out in rings by how many links each note is from ONE note - so it is
                // meaningless without a note chosen, and on the canvas it had to be titled "Rings
                // by distance from one note" just to explain which note it meant (2026-08-23).
                Tile("distance", "", Str("Str_GraphCard_Distance", "Distance"), Str("Str_Ctx_GraphDistance", "Arrange by distance"), "T", ArrangeOutward),
                Tile("lock", "", Str("Str_Ctx_GraphLock", "Lock in place"),
                     Str("Str_Ctx_GraphLockTip", "Nothing moves a locked note - not an arrangement, not its neighbors."), "K", ToggleLock, targets.Count > 0)
                    with { Checked = targets.Count > 0 && targets.All(v => v.Locked), KeepsOpen = true },
            }));
            return card;
        }

        /// <summary>A graph card tile: its full name and key in the tooltip, its Id for the tests.</summary>
        private static CardTile Tile(string id, string glyph, string caption, string tip, string? keys, Action run, bool enabled = true) =>
            new(glyph, caption, keys, run, false, enabled) { Id = id, Hint = CardBuilder.Tip(tip, keys) };

        /// <summary>The dim line under a node card's title: its group, then how many links it has.</summary>
        private static string NodeMeta(Node n)
        {
            string links = n.Degree == 1
                ? Str("Str_GraphCard_OneLink", "1 link")
                : string.Format(CultureInfo.CurrentCulture, Str("Str_GraphCard_Links", "{0} links"), n.Degree);
            return n.GroupLeaf.Length > 0 ? n.GroupLeaf + "  ·  " + links : links;
        }

        /// <summary>The canvas card on the family card rules (Shell/NoteCards.cs): the window's
        /// title over five full rows of tiles. How to arrange, with Show all and Pin all; what is
        /// shown; the visualizer with its Shape list and Next shape, dimmed while it is off; and
        /// the saved arrangements, Save, and Forget last.</summary>
        private ContextMenu BuildCanvasCard()
        {
            var card = NoteCards.Menu();
            int shown = _nodes.Count(v => v.Dot.Visibility == Visibility.Visible);
            card.Items.Add(NoteCards.Header(card, Title ?? "", shown == 1
                ? Str("Str_Card_OneNote", "1 note")
                : string.Format(CultureInfo.CurrentCulture, Str("Str_Card_NotesCount", "{0} notes"), shown)));

            // ARRANGE, with real alternatives. Force-directed answers "what is the shape of this",
            // but it is bad at "read every title in order" - two questions, two layouts. Circle
            // and grid are deterministic, so they are also the way to get a graph back to
            // something legible after it has been dragged into a mess. Show all follows because it
            // is the other way back to a readable graph, and Pin all, which holds what is there.
            //
            // The on/off tiles flip in place and the card stays open, except Visualizer: turning
            // it on wakes the Shape tiles, so that one closes the card and the next card shows them.
            // The Shape list and Next shape keep their places, dimmed, while the visualizer is off.
            // The shape ticked is the one on screen when the card opened; the timer moves on by
            // itself, which is why the card is built at open time.
            bool canSave = SameDb && !NoteStore.IsReadOnly;
            var saved = SameDb ? NoteStore.ListGraphLayouts() : new List<string>();
            card.Items.Add(NoteCards.Grid(card, new[]
            {
                Tile("connection", "\uF003", Str("Str_GraphCard_Connection", "Connection"), Str("Str_Ctx_GraphArrangeForce", "By connection"), "R", ArrangeForce),
                Tile("circle", "\uEA3A", Str("Str_GraphCard_Circle", "Circle"), Str("Str_Ctx_GraphArrangeCircle", "In a circle"), "C", ArrangeCircle),
                Tile("grid", "\uE80A", Str("Str_GraphCard_Grid", "Grid"), Str("Str_Ctx_GraphArrangeGrid", "In a grid"), "G", ArrangeGrid) with { Icon = "grid" },
                Tile("groups", "\uF12B", Str("Str_GraphCard_Groups", "Groups"), Str("Str_Ctx_GraphArrangeGroups", "By group"), "B", ArrangeByGroup) with { Drawing = IconDrawing.Groups },
                Tile("showall", "\uE9A6", Str("Str_GraphCard_ShowAll", "Show all"), Str("Str_Ctx_GraphShowAll", "Show everything"), "Esc",
                     () => { ClearIsolation(); ClearSelection(); }),
                Tile("pinall", "\uE718", Str("Str_GraphCard_PinAll", "Pin all"), Str("Str_TT_GraphHold", "Keep every note where it is put. Off, dragging a note makes the notes it links to move out of the way."), "P",
                     () => SetHold(!_hold)) with { Checked = _hold, KeepsOpen = true },
                Tile("labels", "\uE8EC", Str("Str_GraphCard_Labels", "Labels"), Str("Str_Ctx_GraphLabels", "Show labels"), "L",
                     () => Flip(_miLabels, ApplyLabelVisibility)) with { Checked = _miLabels.IsChecked, KeepsOpen = true },
                Tile("unwritten", "\uE7C3", Str("Str_GraphCard_Unwritten", "Unwritten"), Str("Str_Ctx_GraphGhosts", "Show notes not written yet"), "H",
                     () => Flip(_miGhosts, ApplyGhostVisibility)) with { Checked = _miGhosts.IsChecked, KeepsOpen = true },
                Tile("colors", "\uE790", Str("Str_GraphCard_Colors", "Colors"), Str("Str_Ctx_GraphColor", "Color by group"), "Y",
                     () => Flip(_miColor, ApplyNodeColors)) with { Checked = _miColor.IsChecked, KeepsOpen = true },
                Tile("visualizer", "\uE768", Str("Str_Ctx_GraphSpin", "Visualizer"), Str("Str_TT_GraphSpin", "Let the graph drift and turn on its own. Pinning is suspended while it runs."), "V",
                     () => SetVisualizer(!_visualizer)) with { Checked = _visualizer },
                NoteCards.Flyout("\uF158", Str("Str_Ctx_GraphShape", "Shape"), "Alt+S", ShapeRows(), _visualizer, "shape"),
                Tile("nextshape", "\uE72A", Str("Str_Ctx_GraphShapeNext", "Next shape"), Str("Str_Ctx_GraphShapeNext", "Next shape"), "N", NextShape, _visualizer),
                NoteCards.Flyout("\uE8F1", Str("Str_St_Saved", "Saved"), null, SavedRows(saved, "Alt+A, \u2191/\u2193, Enter", pick => { if (ApplyLayout(pick)) FitAllIntoView(); }), id: "saved"),
                Tile("save", "\uE74E", Str("Str_Btn_Save", "Save"), Str("Str_Ctx_GraphSaveArrange", "Save this arrangement..."), "S", SaveArrangementPrompt, canSave),
                NoteCards.Flyout("\uE74D", Str("Str_Ctx_GraphForget", "Forget arrangement"), "Alt+F",
                    SavedRows(saved, "Alt+F, \u2191/\u2193, Enter", ForgetArrangement), canSave, "forget"),
            }));
            return card;
        }

        /// <summary>The Shape tile's list: the six shapes by their full names, the one on screen ticked.</summary>
        private List<object> ShapeRows()
        {
            string[] names = ShapeNames();
            var rows = new List<object>();
            for (int i = 0; i < ShapeCount; i++)
            {
                int shape = i;   // captured per row, not the loop variable's final value
                var row = new MenuItem { Header = names[i], IsCheckable = true, IsChecked = i == _shape, StaysOpenOnClick = false };
                DialogShortcuts.Describe(row, ShapeGesture(i));
                row.Click += (_, _) => PickShape(shape);
                rows.Add(row);
            }
            return rows;
        }

        /// <summary>One row per saved arrangement for the Saved and Forget lists. Built fresh with
        /// every card, because arrangements can be saved and forgotten while this window is up.</summary>
        private static List<object> SavedRows(IEnumerable<string> saved, string keys, Action<string> run)
        {
            var rows = new List<object>();
            foreach (string name in saved)
            {
                string pick = name;   // captured per iteration on purpose: the handler outlives this loop
                var row = new MenuItem { Header = pick };
                DialogShortcuts.Describe(row, keys);
                row.Click += (_, _) => run(pick);
                rows.Add(row);
            }
            return rows;
        }

        private static void Flip(MenuItem state, Action apply)
        {
            state.IsChecked = !state.IsChecked;
            apply();
        }

        /// <summary>Locks every lockable target, or unlocks them all when every one is already
        /// locked. K and the node card's chip both come here.</summary>
        private void ToggleLock()
        {
            var lockable = LockTargets();
            if (lockable.Count > 0) LockMenuTarget(!lockable.All(v => v.Locked));
        }

        /// <summary>Opens the canvas card from the keyboard and hands it to focus once it is up.
        /// The focus has to wait: until the popup has opened and laid out, nothing on the card can
        /// take focus.</summary>
        private void OpenCanvasCard(Action<ContextMenu> focus)
        {
            var card = BuildCanvasCard();
            card.PlacementTarget = _canvas;
            card.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            card.Opened += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => focus(card)));
            card.IsOpen = true;
        }

        /// <summary>Focuses a flyout tile on an open card and clicks it, which opens its list.</summary>
        private static void OpenTile(ContextMenu card, string id)
        {
            if (NoteCards.Tile(card, id) is not { IsEnabled: true } tile) return;
            tile.Focus();
            tile.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }

        // ── Hold positions ───────────────────────────────────────────────────────────────
        //
        // The one switch that decides whether dragging a node disturbs anything else. It used to
        // be inferred from the arrangement - deliberate layouts held, "by connection" reacted -
        // which was a rule nobody could see and nobody chose.
        //
        //   ON  - every node is pinned. Dragging moves only what you are carrying, in EVERY
        //         arrangement. A circle stays a circle.
        //   OFF - the d3 idiom: held nodes follow the cursor, free neighbors move out of the
        //         way, and a dropped node rejoins the simulation rather than staying put.
        //
        // Picking an arrangement always places nodes regardless: the solver never consults pins,
        // and EaseStep re-syncs them afterwards. So the toggle governs DRAGGING, not layout.
        // Defaults ON, because "what I put somewhere stays there" is the assumption people bring
        // to a canvas, and remembered per app.
        private bool _hold = App.GetSetting("GraphHoldPositions") != "0";

        private void SetHold(bool on)
        {
            _hold = on;
            App.SetSetting("GraphHoldPositions", on ? "1" : "0");
            ApplyHold();
        }

        /// <summary>Pins every node where it currently sits, or releases them all. Called on every
        /// change of the toggle, so the switch takes effect on the layout already on screen rather
        /// than only on the next arrange.</summary>
        private void ApplyHold()
        {
            foreach (var v in _nodes)
            {
                // A locked node keeps its pin through BOTH edges of the toggle. Pin all Notes is a
                // default for the notes that have not been decided about; a lock is the decision,
                // and turning the default off must not undo it.
                if (v.Locked) continue;
                if (_hold) { v.FixX = v.X; v.FixY = v.Y; }
                else { v.FixX = null; v.FixY = null; }
            }
        }

        /// <summary>Paints every node by its group's sidebar color, or all in the accent. The
        /// colors are the ones already on the group headers, so this needs no new palette and the
        /// sidebar itself is the legend.</summary>
        private void ApplyNodeColors()
        {
            // A ghost belongs to no group; it stays an outline. The outline decides the fill and the
            // ring together, so a picked or locked note still looks picked or locked.
            foreach (var v in _nodes) ApplyNodeOutline(v);
        }

        private void ApplyLabelVisibility()
        {
            bool on = _miLabels.IsChecked;
            foreach (var v in _nodes)
                if (v.Dot.Visibility == Visibility.Visible)
                    v.Label.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ApplyGhostVisibility()
        {
            bool on = _miGhosts.IsChecked;
            foreach (var v in _nodes.Where(v => v.Ghost))
            {
                v.Dot.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                v.Label.Visibility = on && _miLabels.IsChecked ? Visibility.Visible : Visibility.Collapsed;
            }
            Paint();   // the edge geometry drops any edge whose endpoints are not both visible
        }

        /// <summary>The force layout, from scratch. Unpins everything first: an arrange that
        /// honored the pins would leave the mess it was asked to clean up.</summary>
        // ── Saved layouts ────────────────────────────────────────────────────────────────
        //
        // Two things share one table (graph_layouts, in Services/NoteStore.cs), told apart only by
        // the name: "" is the layout the window was last left in, restored silently the next time
        // it opens, and any other name is an arrangement the user chose to keep.
        //
        // They live in the NOTE DATABASE, not in app settings. Coordinates mean nothing without
        // the notes they belong to, and KillerNotes opens more than one database - in settings a
        // layout would follow the user into every notebook they opened and try to place notes that
        // are not in it.
        //
        // GHOSTS ARE NOT SAVED: a ghost is a title that has been linked to and not written yet, so
        // it has no note id to key against, and it stops being a ghost the moment the note exists.
        // They are laid out fresh every time.

        /// <summary>The name the remembered layout is stored under. Empty, so it can never
        /// collide with something the user names.</summary>
        private const string LastLayout = "";

        /// <summary>The database this window was opened against. The graph is modeless and nothing
        /// closes it when the user switches notebooks, so DbPath can be a different file by the
        /// time this window closes - and a note id means something else entirely in another file.
        /// NoteStore guards its own lock path the same way, for the same reason.</summary>
        private readonly string _dbAtOpen = NoteStore.DbPath;

        private bool SameDb => NoteStore.DbPath == _dbAtOpen;

        /// <summary>Only the whole-notebook graph owns the remembered layout. A group graph shows a
        /// SUBSET of the notes and saving replaces a layout wholesale, so letting one write the
        /// remembered layout would throw away the position of every note outside that group.</summary>
        private bool CanRemember => _groupFilter == null && SameDb;

        private void SaveLayout(string name) =>
            NoteStore.SaveGraphLayout(name, _nodes.Where(v => !v.Ghost)
                .Select(v => new NoteStore.GraphNodePos(v.Id, v.X, v.Y, v.Locked)));

        /// <summary>Puts saved positions and locks back. Returns false when there was nothing
        /// stored for that name, which is what tells the opening path to solve a fresh layout
        /// instead.
        ///
        /// Places INSTANTLY rather than through the ease. A restore is not a rearrangement being
        /// computed in front of you, and going through the ease would mean choosing an order for
        /// setting positions and setting locks, where locking captures wherever the node happens
        /// to be standing at that moment.</summary>
        internal bool ApplyLayout(string name)
        {
            var rows = NoteStore.LoadGraphLayout(name);
            if (rows.Count == 0) return false;

            var byId = new Dictionary<long, Node>();
            foreach (var v in _nodes) if (!v.Ghost) byId[v.Id] = v;

            var known = new HashSet<Node>();
            foreach (var r in rows)
            {
                if (!byId.TryGetValue(r.NoteId, out var v)) continue;   // note deleted since
                v.X = r.X; v.Y = r.Y;
                SetLock(v, r.Locked);   // the only thing that keeps Locked and FixX/FixY agreeing
                known.Add(v);
            }
            if (known.Count == 0) return false;
            if (known.Count < _nodes.Count) PlaceTheRest(known);

            // Clearing the ease targets for EVERYTHING is what stops the next arrangement dragging
            // any of them back to a stale target.
            foreach (var v in _nodes) { v.FromX = v.ToX = v.X; v.FromY = v.ToY = v.Y; }
            _ease.Stop();
            _solver?.Cancel();   // a layout still being worked out would move everything again
            _solveQueued = false;
            _placed = true;
            StopLive();
            Paint();
            return true;
        }

        /// <summary>A saved layout doesn't have the notes written since, and never the ones that are only named in
        /// a link, because those have no id to save them under. They come beside the notes they are linked to,
        /// except a locked one, which stays where it was locked.</summary>
        private void PlaceTheRest(HashSet<Node> known)
        {
            var index = new Dictionary<Node, int>(_nodes.Count);
            for (int i = 0; i < _nodes.Count; i++) index[_nodes[i]] = i;
            var x = _nodes.Select(v => v.X).ToArray();
            var y = _nodes.Select(v => v.Y).ToArray();
            GraphLayout.PlaceTheRest(x, y, [.. _nodes.Select(v => v.Locked || known.Contains(v))], [.. _edges.Select(e => (index[e.A], index[e.B]))]);
            for (int i = 0; i < x.Length; i++) { _nodes[i].X = x[i]; _nodes[i].Y = y[i]; }
        }

        private void RefreshArrangeMenu()
        {
            _miArrange.Items.Clear();
            foreach (var row in ArrangementRows()) _miArrange.Items.Add(row);
        }

        /// <summary>The short list at the bottom of the canvas card: each saved arrangement, then
        /// Save this arrangement and the Forget list. Built fresh on every call, because
        /// arrangements can be saved and forgotten while this window is up and a list built once
        /// would go stale the first time either happened.</summary>
        private List<object> ArrangementRows()
        {
            var rows = new List<object>();
            // A window left open across a notebook switch offers no layouts at all rather than
            // ones belonging to a file whose note ids have nothing to do with what is on screen.
            if (!SameDb) return rows;

            var saved = NoteStore.ListGraphLayouts();
            foreach (string name in saved)
            {
                // Captured per iteration on purpose: the handler outlives this loop.
                string pick = name;
                var row = new MenuItem { Header = pick };
                DialogShortcuts.Describe(row, "Alt+A, ↑/↓, Enter");
                // Saved coordinates are canvas pixels from whatever size the window was then, so
                // they are fitted to the room there is now.
                row.Click += (_, _) => { if (ApplyLayout(pick)) FitAllIntoView(); };
                rows.Add(row);
            }
            if (saved.Count > 0) rows.Add(new Separator());
            var save = new MenuItem { Header = Str("Str_Ctx_GraphSaveArrange", "Save this arrangement..."), Icon = "\uE74E" };
            DialogShortcuts.Describe(save, "S");
            save.Click += (_, _) => SaveArrangementPrompt();
            rows.Add(save);

            if (saved.Count > 0)
            {
                var forget = new MenuItem { Header = Str("Str_Ctx_GraphForget", "Forget arrangement"), Icon = "\uE74D" };
                DialogShortcuts.Describe(forget, "Alt+F");
                foreach (string name in saved)
                {
                    string drop = name;
                    var row = new MenuItem { Header = drop };
                    DialogShortcuts.Describe(row, "Alt+F, ↑/↓, Enter");
                    row.Click += (_, _) => ForgetArrangement(drop);
                    forget.Items.Add(row);
                }
                rows.Add(forget);
            }
            return rows;
        }

        private void SaveArrangementPrompt()
        {
            var dlg = new InputDialog(Str("Str_Dlg_GraphSaveArrangeHead", "Name this arrangement"),
                                      "", Str("Str_Btn_Save", "Save")) { Owner = this };
            dlg.ShowDialog();
            if (!dlg.Confirmed) return;
            string name = dlg.Value.Trim();
            // Trimming already rules out whitespace, so this only has to stop the empty string -
            // which is the name the remembered layout is stored under and must stay unreachable.
            if (name.Length == 0) return;

            if (NoteStore.GraphLayoutExists(name))
            {
                var ask = new ConfirmDialog(
                    string.Format(Str("Str_Graph_OverwriteHead", "Replace \"{0}\"?"), name),
                    Str("Str_Graph_OverwriteBody", "The positions saved under that name are replaced by the ones on screen now."),
                    Str("Str_Btn_Replace", "Replace")) { Owner = this };
                ask.DefaultToCancel();
                ask.ShowDialog();
                if (!ask.Confirmed) return;
            }
            SaveLayout(name);
        }

        private void ForgetArrangement(string name)
        {
            var ask = new ConfirmDialog(
                string.Format(Str("Str_Graph_ForgetHead", "Forget \"{0}\"?"), name),
                Str("Str_Graph_ForgetBody", "The notes themselves are not touched, only the saved positions."),
                // The existing Delete caption, not a new "Forget" one: the button really does
                // delete the saved arrangement, and it already reads correctly in twelve languages.
                Str("Str_Btn_Delete", "Delete")) { Owner = this };
            ask.DefaultToCancel();
            ask.ShowDialog();
            if (!ask.Confirmed) return;
            NoteStore.DeleteGraphLayout(name);
        }

        /// <summary>The nodes an arrangement is allowed to place. A locked node keeps the position
        /// it was locked at, so the others lay out around it and its space is simply left empty.
        ///
        /// Filtered HERE, at each arrangement, rather than inside EaseTo: two of the arrangements
        /// build a parallel list of points and hand EaseTo a closure that indexes into it, so
        /// removing entries underneath them would shift every point by one.</summary>
        private List<Node> Placeable() => [.. _nodes.Where(v => !v.Locked)];

        private void ArrangeForce()
        {
            // The solver ignores pins, so this lays out the same either way; ApplyHold decides
            // what happens AFTERWARDS, and EaseStep carries each pin to wherever its node lands.
            if (_visualizer) SetVisualizer(false);   // same reason as EaseTo: one writer at a time
            Resolve();
        }

        /// <summary>Every node on one ring, ordered by group then title, so a notebook reads
        /// around the edge and the links draw as chords across the middle. Deterministic, which
        /// is what makes it a way back from a graph that has been dragged into knots.</summary>
        private void ArrangeCircle()
        {
            var order = Placeable().OrderBy(v => v.Group, StringComparer.OrdinalIgnoreCase)
                              .ThenBy(v => v.Title, StringComparer.OrdinalIgnoreCase).ToList();
            // Centered in the USABLE box, which is already inset for the labels and the legend.
            var (bl, bt, br, bb) = UsableBox();
            double cx = (bl + br) / 2, cy = (bt + bb) / 2;
            double r = Math.Max(50, Math.Min((br - bl) / 2, (bb - bt) / 2));
            EaseTo(order, (i, n) =>
            {
                double a = i / (double)Math.Max(1, n) * Math.PI * 2 - Math.PI / 2;
                return new Point(cx + Math.Cos(a) * r, cy + Math.Sin(a) * r);
            });
        }

        /// <summary>Rows and columns, grouped and alphabetical. The layout for scanning titles
        /// rather than for seeing structure.</summary>
        private void ArrangeGrid()
        {
            var order = Placeable().OrderBy(v => v.Group, StringComparer.OrdinalIgnoreCase)
                              .ThenBy(v => v.Title, StringComparer.OrdinalIgnoreCase).ToList();
            int cols = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(order.Count * (AreaW / Math.Max(1, AreaH)))));
            int rows = Math.Max(1, (int)Math.Ceiling(order.Count / (double)cols));
            var (bl, bt, br, bb) = UsableBox();
            double stepX = cols <= 1 ? 0 : (br - bl) / (cols - 1);
            double stepY = rows <= 1 ? 0 : (bb - bt) / (rows - 1);
            double x0 = cols <= 1 ? (bl + br) / 2 : bl;
            double y0 = rows <= 1 ? (bt + bb) / 2 : bt;
            EaseTo(order, (i, _) => new Point(x0 + i % cols * stepX, y0 + i / cols * stepY));
        }

        /// <summary>One cluster per group, the clusters themselves laid out on a ring. This is the
        /// layout that answers "how is my notebook actually organized" - and it shows up the notes
        /// that link across group boundaries, which are the interesting ones.</summary>
        private void ArrangeByGroup()
        {
            var groups = Placeable().GroupBy(v => v.Ghost ? "￿" : v.Group, StringComparer.OrdinalIgnoreCase)
                               .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                               .ToList();
            if (groups.Count == 0) return;

            var (bl, bt, br, bb) = UsableBox();
            double cx = (bl + br) / 2, cy = (bt + bb) / 2;
            // One ring of clusters, each cluster its own little ring. A single group must not sit
            // out on the rim of a circle of one - it belongs in the middle.
            double ringR = groups.Count == 1 ? 0 : Math.Max(60, Math.Min((br - bl) / 2, (bb - bt) / 2) * 0.62);
            var placed = new List<Node>();
            var points = new List<Point>();

            for (int gi = 0; gi < groups.Count; gi++)
            {
                double ga = gi / (double)groups.Count * Math.PI * 2 - Math.PI / 2;
                double gx = cx + Math.Cos(ga) * ringR;
                double gy = cy + Math.Sin(ga) * ringR;
                var members = groups[gi].OrderBy(v => v.Title, StringComparer.OrdinalIgnoreCase).ToList();
                // Cluster radius grows with how many are in it, so a big group does not overlap
                // itself and a group of one is a single dot at the cluster's center.
                double cr = members.Count <= 1 ? 0 : Math.Min(96, 16 + members.Count * 5.5);
                for (int i = 0; i < members.Count; i++)
                {
                    double a = i / (double)members.Count * Math.PI * 2;
                    placed.Add(members[i]);
                    points.Add(new Point(gx + Math.Cos(a) * cr, gy + Math.Sin(a) * cr));
                }
            }
            EaseTo(placed, (i, _) => points[i]);
        }

        /// <summary>Rings outward from one note: its direct links on the first ring, theirs on the
        /// next, and so on. The layout for "what is reachable from here, and how far away is it" -
        /// which is the question a second brain is actually for. Starts from the selection when
        /// there is one, otherwise from the most-linked note.</summary>
        private void ArrangeOutward()
        {
            if (_nodes.Count == 0) return;
            var root = _selected.FirstOrDefault()
                       ?? _menuNode
                       ?? _nodes.OrderByDescending(v => v.Degree).First();

            // Breadth-first, so a node's ring IS its distance from the root in links.
            var depth = new Dictionary<Node, int> { [root] = 0 };
            var queue = new Queue<Node>();
            queue.Enqueue(root);
            var neighbors = new Dictionary<Node, List<Node>>();
            foreach (var (a, b) in _edges)
            {
                if (!neighbors.TryGetValue(a, out var la)) neighbors[a] = la = [];
                if (!neighbors.TryGetValue(b, out var lb)) neighbors[b] = lb = [];
                la.Add(b); lb.Add(a);
            }
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                if (!neighbors.TryGetValue(cur, out var adj)) continue;
                foreach (var nx in adj)
                    if (!depth.ContainsKey(nx)) { depth[nx] = depth[cur] + 1; queue.Enqueue(nx); }
            }
            // Anything the root cannot reach goes on an outer ring of its own rather than being
            // dropped - an unreachable note is information too.
            int maxDepth = depth.Count == 0 ? 0 : depth.Values.Max();
            foreach (var v in _nodes) if (!depth.ContainsKey(v)) depth[v] = maxDepth + 1;

            var (bl, bt, br, bb) = UsableBox();
            double cx = (bl + br) / 2, cy = (bt + bb) / 2;
            int rings = Math.Max(1, depth.Values.Max());
            double step = Math.Min((br - bl) / 2, (bb - bt) / 2) / rings;

            var placed = new List<Node>();
            var points = new List<Point>();
            foreach (var ring in depth.GroupBy(kv => kv.Value).OrderBy(g => g.Key))
            {
                // Locked nodes still COUNT for distance - they are part of the link structure, and
                // dropping them from the walk would put the notes behind them on the wrong ring -
                // they are simply not placed.
                var members = ring.Select(kv => kv.Key)
                                  .Where(v => !v.Locked)
                                  .OrderBy(v => v.Group, StringComparer.OrdinalIgnoreCase)
                                  .ThenBy(v => v.Title, StringComparer.OrdinalIgnoreCase).ToList();
                if (members.Count == 0) continue;   // a whole ring may be locked, root included
                if (ring.Key == 0) { placed.Add(members[0]); points.Add(new Point(cx, cy)); continue; }
                double rr = step * ring.Key;
                for (int i = 0; i < members.Count; i++)
                {
                    double a = i / (double)members.Count * Math.PI * 2 - Math.PI / 2;
                    placed.Add(members[i]);
                    points.Add(new Point(cx + Math.Cos(a) * rr, cy + Math.Sin(a) * rr));
                }
            }
            EaseTo(placed, (i, _) => points[i]);
        }

        /// <summary>Sends an explicit arrangement through the same ease the solver uses, and pins
        /// everything: a deliberate arrangement is not a starting guess for the physics to undo.
        /// </summary>
        private void EaseTo(List<Node> order, Func<int, int, Point> place)
        {
            if (order.Count == 0) return;
            // Asking for an arrangement is asking for the graph to hold a shape, which the
            // visualizer is the opposite of - and two writers on the same coordinates fight.
            if (_visualizer) SetVisualizer(false);
            _solver?.Cancel();   // the first layout of a big graph can still be on its way
            _solveQueued = false;
            _placed = true;

            // NORMALIZED into the usable box, whatever the arrangement asked for. Circle and grid
            // already span the box, but "by group" and "outward" size themselves from how many
            // nodes and rings there are - so on a big window they came out as a small cluster
            // marooned in the middle (2026-08-23). Fitting here means every arrangement fills the
            // window, and each one only has to get the SHAPE right.
            var xs = new double[order.Count];
            var ys = new double[order.Count];
            for (int i = 0; i < order.Count; i++)
            {
                var p = place(i, order.Count);
                xs[i] = p.X; ys[i] = p.Y;
            }
            FitInto(xs, ys);

            // STAND STILL, everything this arrangement is not placing. EaseStep interpolates all
            // of _nodes from From to To, so a node left out - a locked one - would otherwise still
            // be carrying From/To from the PREVIOUS arrangement and would slide back to that old
            // target the moment this ease started. Giving it From = To = where it already is makes
            // the ease a no-op for it without EaseStep needing to know about locks.
            foreach (var v in _nodes) { v.FromX = v.ToX = v.X; v.FromY = v.ToY = v.Y; }

            for (int i = 0; i < order.Count; i++)
            {
                order[i].FromX = order[i].X;
                order[i].FromY = order[i].Y;
                order[i].ToX = xs[i];
                order[i].ToY = ys[i];
                // Pin what we place WHEN HOLD IS ON. Unpinned, the first tick of the live
                // simulation applies charge, link and gravity forces to a shape that is not a
                // force equilibrium, and a circle collapses into a blob - which is the whole
                // reason the toggle exists. With hold off that reaction is what was asked for.
                order[i].FixX = _hold ? xs[i] : (double?)null;
                order[i].FixY = _hold ? ys[i] : (double?)null;
            }
            _easeStart = DateTime.UtcNow;
            _ease.Start();
        }

        private static string Str(string key, string fallback) =>
            Application.Current?.TryFindResource(key) as string ?? fallback;

        /// <summary>Copies every selected title as wikilinks, one per line - so a rubber band
        /// round a cluster becomes a block of links ready to paste into an index note, which is
        /// the whole reason to select several at once.</summary>
        private void CopyMenuNodeLink()
        {
            var targets = MenuTargets();
            if (targets.Count == 0) return;
            string text = string.Join(Environment.NewLine,
                targets.Select(t => WikiLinks.Wrap(t.Title)));
            try { Clipboard.SetText(text); }
            catch (System.Runtime.InteropServices.COMException) { /* another app holds the clipboard */ }
        }

        /// <summary>Hides everything that is not this node or a direct neighbor. The graph of a
        /// whole notebook answers "what is the shape of this"; isolating answers "what touches
        /// THIS", which is the question you actually have with a node under the pointer.</summary>
        private void IsolateMenuNode()
        {
            var seeds = MenuTargets();
            if (seeds.Count == 0) { ClearIsolation(); return; }
            var seedSet = new HashSet<Node>(seeds);
            var keep = new HashSet<Node>(seeds);
            foreach (var (a, b) in _edges)
            {
                if (seedSet.Contains(a)) keep.Add(b);
                if (seedSet.Contains(b)) keep.Add(a);
            }
            foreach (var v in _nodes)
            {
                bool on = keep.Contains(v);
                v.Dot.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                if (!on) v.Label.Visibility = Visibility.Collapsed;
            }
            ApplyLabelVisibility();   // the Show labels toggle still owns the labels of what is kept
            // Edges need no hiding of their own now: they are one geometry, and Paint skips any
            // edge whose endpoints are not both visible.
            Paint();
            _isolated = true;
        }

        private bool _isolated;

        private void ClearIsolation()
        {
            if (!_isolated) return;
            foreach (var v in _nodes) v.Dot.Visibility = Visibility.Visible;
            ApplyLabelVisibility();   // the Show labels toggle still owns whether labels are shown
            _isolated = false;
            ApplyGhostVisibility();   // the ghost toggle still owns whether those are shown
            Paint();
        }

        /// <summary>Node and edge counts, for the caller's status line.</summary>
        private bool _closeFaded;

        /// <summary>Cancel the first close, fade out, then close for real - the shared pattern
        /// from Anim, the same one the SketchPad and every dialog use.</summary>
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (Anim.FadeOutAndClose(this, ref _closeFaded)) { e.Cancel = true; return; }
            base.OnClosing(e);
        }

        // NO MaxWidth/MaxHeight CLAMP. Constraining the window to the work area was an attempt to
        // stop a chromeless window maximizing past the taskbar, and it backfired: WPF applies the
        // maximum during the maximize itself, so snapping and maximizing were both blocked
        // (2026-08-23). WindowChrome already handles the maximized bounds - the SketchPad relies
        // on exactly that and has never needed a clamp. If a maximized window ever does overhang
        // again, the fix is WM_GETMINMAXINFO, not a WPF maximum.

        public string Summary =>
            string.Format(CultureInfo.CurrentCulture, "{0} notes, {1} links", _nodes.Count, _edges.Count);

        public bool IsEmpty => _nodes.Count == 0;
    }
}
