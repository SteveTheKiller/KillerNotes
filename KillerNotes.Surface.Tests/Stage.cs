using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Themes.Simple;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;

namespace KillerNotes.Surface.Tests
{
    public sealed class TestApp : Application
    {
        public override void Initialize() => Styles.Add(new SimpleTheme());

        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<TestApp>().UseSkia().WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }

    /// <summary>A note in a window that exists only in memory, driven by keys, mouse and text as the
    /// system would send them.</summary>
    internal sealed class Stage
    {
        private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(TestApp));

        internal NoteSurface Surface { get; }
        internal Window Window { get; }
        internal NoteEditor Editor => Surface.Editor;

        private Stage(NoteNode note, double width, double height)
        {
            Surface = new NoteSurface(note) { FontFamily = new FontFamily("fonts:Inter#Inter"), FontSize = 14 };
            Window = new Window { Width = width, Height = height, Content = new ScrollViewer { Content = Surface } };
            Window.Show();
            Surface.Focus();
            Draw();
        }

        internal static Task Run(string note, Action<Stage> test, double width = 500, double height = 400) =>
            Run(Notes.From(note), test, width, height);

        internal static Task Run(NoteNode note, Action<Stage> test, double width = 500, double height = 400) =>
            Session.Dispatch(() =>
            {
                var stage = new Stage(note, width, height);
                try { test(stage); }
                finally { stage.Window.Close(); }
            }, CancellationToken.None);

        /// <summary>For a test that has to let time pass, such as while a finger is held down.</summary>
        internal static Task Run(string note, Func<Stage, Task> test) =>
            Session.Dispatch(async () =>
            {
                var stage = new Stage(Notes.From(note), 500, 400);
                try { await test(stage); }
                finally { stage.Window.Close(); }
                return true;
            }, CancellationToken.None);

        internal Avalonia.Media.Imaging.WriteableBitmap? Draw() => Window.CaptureRenderedFrame();

        internal string Note => Notes.Show(Editor.Note);

        internal void Type(string text) => Window.KeyTextInput(text);

        internal void Press(Key key, RawInputModifiers with = RawInputModifiers.None)
        {
            Window.KeyPress(key, with, PhysicalKey.None, null);
            Window.KeyRelease(key, with, PhysicalKey.None, null);
        }

        /// <summary>The middle of the left edge of a position, in the window.</summary>
        internal Point At(int block, int offset)
        {
            var caret = Surface.CaretRect(new NotePosition(block, offset));
            return InWindow(new Point(caret.X + 0.5, caret.Center.Y));
        }

        internal Point InWindow(Point onSurface) => Surface.TranslatePoint(onSurface, Window)!.Value;

        internal void Click(Point at)
        {
            // Another button in between, so that two separate clicks never count as a double click.
            Window.MouseDown(at, MouseButton.Middle);
            Window.MouseUp(at, MouseButton.Middle);
            ClickAgain(at);
        }

        internal void ClickAgain(Point at)
        {
            Window.MouseDown(at, MouseButton.Left);
            Window.MouseUp(at, MouseButton.Left);
        }

        internal void Drag(Point from, Point to)
        {
            Window.MouseDown(from, MouseButton.Left);
            Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            Window.MouseUp(to, MouseButton.Left);
        }
    }
}
