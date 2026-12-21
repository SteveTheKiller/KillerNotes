// The rendered side of the preview: the note's markdown or HTML as a note that can only be read, drawn by the same
// surface as the editor. Shell/Preview.cs has the modes, the picker and the rest.
using KillerNotes.Documents;
using KillerNotes.Services;

namespace KillerNotes.Shell;

public partial class MainWindow
{
    private NoteView PreviewViewerLazy()
    {
        if (_previewViewer is { } made) return made;
        var viewer = _previewViewer = new NoteView("UiFont") { PagePadding = new Thickness(12, 12, 18, 12) };
        viewer.IsReadOnly = true;
        viewer.Surface.LiveColors = true;   // Themed puts the theme's colors in as it is now
        viewer.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (viewer.Selection.IsEmpty && viewer.LinkAt(e.GetPosition(viewer)) is { } address)
                OpenLink(Uri.TryCreate(address, UriKind.Absolute, out var uri) ? uri : null);   // Links.cs
        };
        viewer.PreviewMouseMove += (_, e) => viewer.Cursor = viewer.LinkAt(e.GetPosition(viewer)) != null ? Cursors.Hand : null;
        viewer.PreviewKeyDown += PreviewViewer_PreviewKeyDown;
        FillCard();
        LocaleManager.LocaleChanged += FillCard;   // the tiles carry their captions as text
        ThemeManager.ThemeChanged += Recolor;      // and the note its colors

        // The same film grain every other surface carries, behind the text.
        var grain = new Border { IsHitTestVisible = false };
        grain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
        grain.SetResourceReference(OpacityProperty, "GrainOpacity");
        grain.Bind(Border.CornerRadiusProperty, PreviewPane.GetObservable(Border.CornerRadiusProperty));
        var host = new Grid();
        host.Children.Add(grain);
        host.Children.Add(viewer);
        PreviewPane.Child = host;
        return viewer;

        void FillCard()
        {
            if (Dropped()) return;
            string copyName = Loc("Str_Ctx_Copy");
            var menu = NoteCards.Build(null, new[]
            {
                new KillerFamily.Controls.CardTile("\uE8C8", copyName, "Ctrl+C", () => ApplicationCommands.Copy.Execute(null, viewer)),
                new KillerFamily.Controls.CardTile("\uE8B3", Loc("Str_Ctx_SelectAll"), "Ctrl+A", () => ApplicationCommands.SelectAll.Execute(null, viewer)),
            });
            menu.Opened += (_, _) =>
            {
                foreach (var tile in NoteCards.Tiles(menu))
                    if (Avalonia.Automation.AutomationProperties.GetName(tile) == copyName) tile.IsEnabled = !viewer.Selection.IsEmpty;
            };
            viewer.ContextMenu = menu;
        }

        void Recolor()
        {
            if (!Dropped()) RenderPreview(EditorPlainText(), preserveScroll: true);
        }

        // Going back to Source drops the viewer, and its hooks go with it.
        bool Dropped()
        {
            if (ReferenceEquals(_previewViewer, viewer)) return false;
            LocaleManager.LocaleChanged -= FillCard;
            ThemeManager.ThemeChanged -= Recolor;
            return true;
        }
    }

    /// <summary>Reading keys: Home, End, the arrows and Space scroll, where a note's surface moves its caret.</summary>
    private void PreviewViewer_PreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (_previewViewer is not { } viewer || (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt)) != 0) return;
        double page = Math.Max(40, viewer.Viewport.Height - 40);
        double? to = e.Key switch
        {
            Key.Home => 0,
            Key.End => viewer.Extent.Height,
            Key.PageUp => viewer.Offset.Y - page,
            Key.PageDown => viewer.Offset.Y + page,
            Key.Up => viewer.Offset.Y - 40,
            Key.Down => viewer.Offset.Y + 40,
            Key.Space => viewer.Offset.Y + (e.KeyModifiers == KeyModifiers.Shift ? -page : page),
            _ => null,
        };
        if (to is not { } offset) return;
        viewer.ScrollToVerticalOffset(Math.Max(0, offset));
        e.Handled = true;
    }

    private double PreviewWorkAreaWidth() =>
        this.Screens.ScreenFromWindow(this) is { } screen ? Math.Max(1, screen.WorkingArea.Width / screen.Scaling) : 1920;

    private void RenderPreview(string text, bool preserveScroll = false)
    {
        try
        {
            var viewer = PreviewViewerLazy();
            double keep = preserveScroll ? viewer.Offset.Y : 0;
            viewer.Open(Themed(PreviewDocument.Render(text)));
            ApplyPreviewCorners();
            if (keep > 0) Avalonia.Threading.Dispatcher.UIThread.Post(() => viewer.ScrollToVerticalOffset(keep), Avalonia.Threading.DispatcherPriority.Loaded);
            // Rendered mode hides the editor, so the preview takes the keyboard.
            if (_previewMode == PreviewMode.Rendered && !preserveScroll
                && !PreviewModeBtn.IsDropDownOpen && !PreviewTitleBtn.IsDropDownOpen
                && !PreviewModeBtn.IsKeyboardFocusWithin && !PreviewTitleBtn.IsKeyboardFocusWithin)
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    // Arrowing through the notes list stays in the list.
                    if (!SidebarPanel.IsKeyboardFocusWithin) _previewViewer?.Focus();
                }, Avalonia.Threading.DispatcherPriority.Input);
        }
        catch (Exception ex) { StatusText.Text = string.Format(Loc("Str_St_PreviewFailed"), ex.Message); }
    }

    /// <summary>Code on the code tint and tables in the text color, as the theme has them now.</summary>
    private NoteNode Themed(NoteNode note)
    {
        string? code = Shade("CardBorderBrush"), ink = Shade("TextBrush");
        return Walk(note);

        string? Shade(string key) => TryFindResource(key) is ISolidColorBrush brush ? Hex(brush.Color) : null;

        NoteNode Walk(NoteNode node)
        {
            var children = new NoteNode[node.Children.Count];
            bool changed = false;
            for (int i = 0; i < children.Length; i++) changed |= !ReferenceEquals(children[i] = Walk(node.Children[i]), node.Children[i]);
            if (changed) node = node.WithChildren(children);
            if (node.Kind is NodeKind.Paragraph or NodeKind.Run && IsMono(node["FontFamily"])) return node.With("Background", code);
            return node.Kind is NodeKind.Table or NodeKind.TableCell ? node.With("BorderBrush", ink) : node;
        }
    }
}
