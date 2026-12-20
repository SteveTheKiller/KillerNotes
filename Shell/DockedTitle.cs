using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace KillerNotes.Shell
{
    /// <summary>
    /// The title scrolls with the note while the format bar is docked. Floating, the bar hangs
    /// over the title, so a title that stays put under it makes sense; docked, the bar is the
    /// pane's fixed strip and the title is part of the page. So with the bar docked, the title
    /// moves out of the bar's row into TitleScrollHost at the top of the editor column, the
    /// document's top padding grows by the title's height to make room for it (UpdatePagePadding,
    /// Editor.View.cs), and it shifts by the editor's own scroll offset, so the two move together
    /// by construction. The title stays ahead of the editor in the tree, so Tab and screen readers
    /// still go bar, title, body. With the editor hidden (preview-only view, the empty notepad)
    /// there is no page to ride on, and the title goes back under the bar.
    /// </summary>
    public partial class MainWindow
    {
        private readonly TranslateTransform _titleShift = new();
        private bool _titleInEditor;
        private bool _dockedTitleReady;
        /// <summary>Extra top padding the document carries for the riding title; 0 otherwise.</summary>
        private double _titleInset;

        /// <summary>Whether the title rides at the top of the note instead of sitting under the bar.</summary>
        internal static bool TitleRidesWithNote(bool docked, bool editorVisible, bool titleVisible) =>
            docked && editorVisible && titleVisible;

        /// <summary>The document padding with room for the riding title at the top.</summary>
        internal static Thickness WithTitleInset(Thickness padding, double inset) =>
            inset <= 0 ? padding : new Thickness(padding.Left, padding.Top + inset, padding.Right, padding.Bottom);

        /// <summary>How far the riding title moves: exactly as far as the note has scrolled.</summary>
        internal static double TitleShift(double verticalOffset) => -verticalOffset;

        /// <summary>After InitPageWidth, which reads the document's own padding as its base and must
        /// not see the title's inset in it.</summary>
        private void InitDockedTitle()
        {
            TitleArea.RenderTransform = _titleShift;
            TitleArea.SizeChanged += (_, e) => { if (e.HeightChanged) SyncTitleInset(); };
            DependencyPropertyDescriptor.FromProperty(VisibilityProperty, typeof(UIElement))
                .AddValueChanged(TitleArea, (_, _) => PlaceTitle());
            DependencyPropertyDescriptor.FromProperty(VisibilityProperty, typeof(UIElement))
                .AddValueChanged(Editor, (_, _) => PlaceTitle());
            Editor.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) =>
            {
                if (!_titleInEditor) return;
                _titleShift.Y = TitleShift(Editor.VerticalOffset);
                SyncTitleScrollbarGap();
            }));
            // The title sits over the note, so a wheel turned over it scrolls the note, as it would
            // over the text. Ctrl and Shift wheels are left to whatever already handles them.
            TitleScrollHost.PreviewMouseWheel += (_, e) =>
            {
                if (Keyboard.Modifiers != ModifierKeys.None) return;
#if NET48
                Editor.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                    { RoutedEvent = MouseWheelEvent, Source = Editor });
#else
                // 50 a notch, as Avalonia scrolls under the pointer.
                Editor.ScrollToVerticalOffset(Editor.VerticalOffset - e.Delta * 50.0 / 120);
#endif
                e.Handled = true;
            };
            _dockedTitleReady = true;
            PlaceTitle();
        }

        /// <summary>Puts the title under the bar or at the top of the note for the current state.
        /// Called when the bar docks or floats and when the editor or title shows or hides.</summary>
        private void PlaceTitle()
        {
            if (!_dockedTitleReady) return;
            bool ride = TitleRidesWithNote(FormatBarHost.Docked,
                Editor.Visibility == Visibility.Visible, TitleArea.Visibility == Visibility.Visible);
            if (ride != _titleInEditor)
            {
                bool hadFocus = TitleArea.IsKeyboardFocusWithin;
                if (ride)
                {
                    FormatBarHost.Content = null;
                    TitleScrollHost.Children.Add(TitleArea);
                    TitleScrollHost.Visibility = Visibility.Visible;
                }
                else
                {
                    TitleScrollHost.Children.Remove(TitleArea);
                    TitleScrollHost.Visibility = Visibility.Collapsed;
                    FormatBarHost.Content = TitleArea;
                }
                _titleInEditor = ride;
#if NET48
                PlaceEditorFocusRing(titleAbove: !ride);   // Editor.cs
#else
                Editor.PlaceFocusRing(titleAbove: !ride);  // Linux/NoteView.cs
#endif
                // Moving the title out of the tree drops its focus; a rename in progress keeps it.
                if (hadFocus) Dispatcher.BeginInvoke(new Action(() => TitleBox.Focus()),
                    System.Windows.Threading.DispatcherPriority.Input);
            }
            _titleShift.Y = ride ? TitleShift(Editor.VerticalOffset) : 0;
            SyncTitleScrollbarGap();
            SyncTitleInset();
        }

        private void SyncTitleInset()
        {
            double inset = _titleInEditor ? TitleArea.ActualHeight : 0;
            if (inset == _titleInset) return;
            _titleInset = inset;
            UpdatePagePadding();   // Editor.View.cs
        }

        /// <summary>The title spans the editor column, so it stops short of the note's scrollbar
        /// instead of drawing over the top of it.</summary>
        private void SyncTitleScrollbarGap()
        {
            double gap = 0;
            if (_titleInEditor && Editor.Template?.FindName("PART_ContentHost", Editor) is ScrollViewer viewer &&
                viewer.ComputedVerticalScrollBarVisibility == Visibility.Visible &&
                viewer.Template?.FindName("PART_VerticalScrollBar", viewer) is ScrollBar bar)
                gap = bar.ActualWidth;
            var margin = new Thickness(0, 0, gap, 0);
            if (TitleScrollHost.Margin != margin) TitleScrollHost.Margin = margin;
        }
    }
}
