using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using KillerFamily.Shell;
using KillerNotes.Controls;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using KillerNotes.Shell;
using KillerNotes.Surface;
using Xunit;
using CompatWindow = KillerFamily.Compat.Window;

namespace KillerNotes.Linux.Tests
{
    /// <summary>The main window's parts, in windows that exist only in memory.</summary>
    [Collection("Headless")]   // one at a time: they share the app's statics
    public sealed class WindowTests
    {
        private static async Task Run(Action test)
        {
            using var session = HeadlessUnitTestSession.StartNew(typeof(TestApp));
            await session.Dispatch(test, CancellationToken.None);
        }

        private static void Settle() => Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        // ---- The note ----

        [Fact]
        public Task PicturesMoveInEveryNoteNotOnlyTheFirst() => Run(() =>
        {
            var view = new NoteView();
            var (grab, held) = (new Cursor(StandardCursorType.Help), new Cursor(StandardCursorType.No));
            view.Surface.MovesPictures = true;
            (view.Surface.GrabCursor, view.Surface.HeldCursor) = (grab, held);
            view.Open(Notes.From("<P>another</P>"));
            Assert.True(view.Surface.MovesPictures);
            Assert.Same(grab, view.Surface.GrabCursor);
            Assert.Same(held, view.Surface.HeldCursor);

            var preview = new NoteView();
            preview.Open(Notes.From("<P>preview</P>"));
            Assert.False(preview.Surface.MovesPictures);
        });

        private static Func<int, List<(int Start, string Text, string? Language)>> Fences(IReadOnlyList<string> lines)
        {
            var reader = new MarkdownFence();
            var parts = lines.Select(reader.ReadParagraph).ToList();
            return i => parts[i];
        }

        [Fact]
        public Task ALongMarkdownNoteGetsItsColorsToTheEnd() => Run(() =>
        {
            string[] text = [.. Enumerable.Range(0, 5000).Select(i => "# Heading " + i)];
            NoteNode[] lines = [.. text.Select(t => NoteNode.Paragraph(NoteNode.Run(t)))];
            var colors = new MainWindow.LineColors();
            var tints = new List<(NoteNode Line, NoteTint[] Tints)>();
            int passes = 0, at = 0;
            while (at < lines.Length && passes++ < 100)
            {
                int left = 100;
                at = colors.Read(lines, Fences(text), MainWindow.CodeLanguage.Markdown, _ => left-- == 0, tints);
            }
            Assert.Equal((5000, 50), (at, passes));
            Assert.Equal(5000, tints.Count);   // none of them twice
            Assert.Same(lines[^1], tints[^1].Line);
            Assert.NotEmpty(tints[^1].Tints);
        });

        [Fact]
        public Task AnotherFenceGivesTheLinesUnderItNewColors() => Run(() =>
        {
            string[] text = ["```sql", "SELECT name FROM users", "```", "# Heading"];
            NoteNode[] lines = [.. text.Select(t => NoteNode.Paragraph(NoteNode.Run(t)))];
            var colors = new MainWindow.LineColors();
            List<(NoteNode Line, NoteTint[] Tints)> first = [], second = [], third = [];
            colors.Read(lines, Fences(text), MainWindow.CodeLanguage.Markdown, _ => false, first);
            text[0] = "```text";
            lines[0] = NoteNode.Paragraph(NoteNode.Run(text[0]));
            colors.Read(lines, Fences(text), MainWindow.CodeLanguage.Markdown, _ => false, second);
            Assert.Contains(second, t => ReferenceEquals(t.Line, lines[1]) && t.Tints.Length < first[1].Tints.Length);
            colors.Read(lines, Fences(text), MainWindow.CodeLanguage.Markdown, _ => false, third);
            Assert.Empty(third);
        });

        [Fact]
        public Task OnlyASketchWithSomethingInItOpensAsOne() => Run(() =>
        {
            byte[] json = SketchModel.Serialize([new SketchObject { Kind = SketchKind.Text, Text = "label" }]);
            static Attachment Held(byte[] payload) => new(AttachmentKind.Sketch, payload);
            Assert.Equal("label", Assert.Single(MainWindow.SketchIn(Held(json))!).Text);
            Assert.Null(MainWindow.SketchIn(Held([1, 2, 3, 4])));
            Assert.Null(MainWindow.SketchIn(Held(json[..(json.Length / 2)])));
            Assert.Null(MainWindow.SketchIn(null));
        });

        // ---- Tab titles ----

        [Theory]
        [InlineData("Visual notebook - Killer Tools", 300, FlowDirection.RightToLeft, true)]
        [InlineData("Visual notebook - Killer Tools", 300, FlowDirection.LeftToRight, true)]
        [InlineData("\u05E8\u05E9\u05D9\u05DE\u05EA \u05E7\u05E0\u05D9\u05D5\u05EA", 300, FlowDirection.RightToLeft, false)]
        [InlineData("\u05E8\u05E9\u05D9\u05DE\u05EA \u05E7\u05E0\u05D9\u05D5\u05EA", 300, FlowDirection.LeftToRight, false)]
        [InlineData("Plan", 40, FlowDirection.RightToLeft, false)]   // it fits, so it stays on the window's side
        [InlineData("20261219143022", 300, FlowDirection.RightToLeft, true)]   // no letter to go by, and digits run left to right
        [InlineData("2026-12-19 14-30-22", 300, FlowDirection.RightToLeft, true)]
        [InlineData("\u0662\u0660\u0662\u0666-\u0661\u0662-\u0661\u0669", 300, FlowDirection.LeftToRight, false)]   // Arabic digits with dashes start at the right
        [InlineData("---", 300, FlowDirection.RightToLeft, false)]
        public Task ATabTitleTooLongForItsTabShowsItsBeginning(string text, double length, FlowDirection window, bool keepsItsLeft) => Run(() =>
        {
            var title = new TextBlock { Text = text, Width = length };
            var clip = new Border { Width = 100, ClipToBounds = true, Child = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { title } } };
            TabTitleScroll.SetHoverSource(clip, clip);
            var shown = new Window { Width = 400, Height = 100, FlowDirection = window, Content = clip };
            shown.Show();
            Settle();
            Rect At(Visual part) => new Rect(part.Bounds.Size).TransformToAABB(part.TransformToVisual(shown)!.Value);
            Assert.Equal(length, title.Bounds.Width);
            if (keepsItsLeft) Assert.Equal(At(clip).Left, At(title).Left, 1);
            else Assert.Equal(At(clip).Right, At(title).Right, 1);
            shown.Close();
        });

        [Fact]
        public Task ATabTitleThatGrowsTooLongShowsItsBeginning() => Run(() =>
        {
            var title = new TextBlock { Text = "Plan", Width = 40 };
            var clip = new Border { Width = 100, ClipToBounds = true, Child = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { title } } };
            TabTitleScroll.SetHoverSource(clip, clip);
            var shown = new Window { Width = 400, Height = 100, FlowDirection = FlowDirection.RightToLeft, Content = clip };
            shown.Show();
            Settle();
            Assert.Equal(FlowDirection.RightToLeft, clip.FlowDirection);
            (title.Text, title.Width) = ("Plan for the summer", 300);
            Settle();
            Assert.Equal(FlowDirection.LeftToRight, clip.FlowDirection);
            (title.Text, title.Width) = ("Plan", 40);
            Settle();
            Assert.Equal(FlowDirection.RightToLeft, clip.FlowDirection);
            shown.Close();
        });

        // ---- Shortcuts ----

        [Fact]
        public Task TheShortcutListHasSpellCheck() => Run(() =>
        {
            var table = (Array)typeof(MainWindow).GetField("KsTable", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.GetValue(null)!;
            string[] labels = [.. table.Cast<object>().Select(row => (string)row.GetType().GetProperty("Label")!.GetValue(row)!)];
            Assert.Contains("Str_KS_Spell", labels);
        });

        // ---- Size and place ----

        [Theory]
        [InlineData(WindowState.Maximized)]
        [InlineData(WindowState.FullScreen)]
        public Task AMaximizedWindowRemembersItsNormalSize(WindowState state) => Run(() =>
        {
            var window = new CompatWindow { Width = 1000, Height = 700 };
            window.Show();
            Settle();
            window.WindowState = state;
            (window.Width, window.Height) = (1920, 1080);   // as the platform's resize leaves them
            Settle();
            string saved = "";
            WindowPlacement.Save(window, (_, value) => saved = value);
            Assert.Contains(",1000,700,", saved);

            window.WindowState = WindowState.Normal;
            (window.Width, window.Height) = (900, 600);
            Settle();
            Assert.Equal(new Size(900, 600), window.RestoreBounds.Size);
            window.Close();
        });

        // ---- Leaving ----

        private static CancelEventArgs Closing(WindowCloseReason reason) => (CancelEventArgs)Activator.CreateInstance(typeof(WindowClosingEventArgs),
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public, null, [reason, false], null)!;

        [Theory]
        [InlineData(WindowCloseReason.WindowClosing, true)]
        [InlineData(WindowCloseReason.Undefined, true)]
        [InlineData(WindowCloseReason.ApplicationShutdown, false)]
        [InlineData(WindowCloseReason.OSShutdown, false)]
        public Task LoggingOutDoesNotWaitForTheFade(WindowCloseReason reason, bool fades) => Run(() => Assert.Equal(fades, MainWindow.MayFade(Closing(reason))));

        [Fact]
        public Task OneTrayIconLastsUntilTheWindowIsClosedForGood() => Run(() =>
        {
            var window = new CompatWindow { Width = 200, Height = 100 };
            var tray = CloseToTray.Attach(window, "KillerNotes", key => key, () => true);
            window.Show();
            Assert.True(TrayIcon.GetIcons(Application.Current!) is null or { Count: 0 });
            TrayIcon? only = null;
            for (int i = 0; i < 5; i++)
            {
                Assert.True(tray.KeepRunning(new CancelEventArgs()));
                var icon = Assert.Single(TrayIcon.GetIcons(Application.Current!)!);
                only ??= icon;
                Assert.Same(only, icon);
                tray.ShowWindow();
                Assert.Same(only, Assert.Single(TrayIcon.GetIcons(Application.Current!)!));
            }
            window.Close();
            Assert.True(TrayIcon.GetIcons(Application.Current!) is null or { Count: 0 });
        });

        // Wayland has no request for an app to bring back its own minimized window, and GNOME raises none that asks without
        // the desktop's activation token, so the tray's Open left a minimized window minimized. A window shown afresh comes
        // up, so there it is put away and shown again. An X11 desktop restores it in place, with its size, when it is
        // activated. Told "normal" first, it would drop the size and the maximizing. The desktop here restores nothing, so
        // the app does it after a moment.
        [Theory]
        [InlineData(true, WindowState.Normal, 1)]
        [InlineData(false, WindowState.Normal, 0)]
        [InlineData(true, WindowState.Maximized, 1)]
        [InlineData(false, WindowState.Maximized, 0)]
        public Task TheTrayBringsBackAMinimizedWindowAsItWas(bool wayland, WindowState was, int shownAgain) => Run(() =>
        {
            var window = new CompatWindow { Width = 200, Height = 100 };
            var tray = CloseToTray.Attach(window, "KillerNotes", key => key, () => true);
            window.Show();
            window.WindowState = was;
            window.WindowState = WindowState.Minimized;
            int opened = 0;
            window.Opened += (_, _) => opened++;
            tray.ShowWindow(wayland);
            if (!wayland) Assert.Equal(WindowState.Minimized, window.WindowState);   // the desktop's turn
            var frame = new Avalonia.Threading.DispatcherFrame();
            Avalonia.Threading.DispatcherTimer.RunOnce(() => frame.Continue = false, TimeSpan.FromSeconds(1));
            Avalonia.Threading.Dispatcher.UIThread.PushFrame(frame);
            Assert.Equal(was, window.WindowState);
            Assert.True(window.IsVisible);
            Assert.Equal(shownAgain, opened);
            window.Close();
        });

        // Closed to the tray from the taskbar while it was minimized, it comes back as it was before that.
        [Fact]
        public Task AMaximizedWindowClosedToTheTrayWhileMinimizedComesBackMaximized() => Run(() =>
        {
            var window = new CompatWindow { Width = 200, Height = 100 };
            var tray = CloseToTray.Attach(window, "KillerNotes", key => key, () => true);
            window.Show();
            window.WindowState = WindowState.Maximized;
            window.WindowState = WindowState.Minimized;
            Assert.True(tray.KeepRunning(new CancelEventArgs()));
            tray.ShowWindow(wayland: false);
            Assert.Equal((true, WindowState.Maximized), (window.IsVisible, window.WindowState));
            window.Close();
        });

        // A window in which nothing was ever focused took the keyboard from the whole app as it closed, so a text box in
        // another window lost its selection and what was typed next.
        [Fact]
        public Task AClosingWindowLeavesTheKeyboardWhereItIs() => Run(() =>
        {
            var words = new Avalonia.Controls.TextBox { Text = "some words" };
            var window = new CompatWindow { Width = 200, Height = 100, Content = words };
            window.Show();
            Settle();
            var other = new CompatWindow { Width = 200, Height = 100, Content = new Avalonia.Controls.Button { Content = "A button" } };
            other.Show();
            Settle();
            window.Activate();
            Settle();
            words.Focus();
            words.SelectAll();
            Assert.Equal("some words", words.SelectedText);
            other.Close();
            Settle();
            Assert.True(words.IsFocused);
            Assert.Equal("some words", words.SelectedText);
            window.Close();
        });

        // Wayland never tells an app its window was minimized: there it still reads Normal and is only no longer active.
        // A window in front already is left where it is, so bringing it back doesn't flicker.
        [Theory]
        [InlineData(false, 1)]
        [InlineData(true, 0)]
        public Task OnWaylandTheTrayBringsBackAWindowThatIsNotActive(bool active, int shownAgain) => Run(() =>
        {
            var window = new CompatWindow { Width = 200, Height = 100, ShowActivated = active };
            var tray = CloseToTray.Attach(window, "KillerNotes", key => key, () => true);
            window.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Equal(active, window.IsActive);
            int opened = 0;
            window.Opened += (_, _) => opened++;
            tray.ShowWindow(wayland: true);
            Assert.Equal(shownAgain, opened);
            Assert.True(window.IsVisible);
            window.Close();
        });

        // A dialog waiting for an answer would lose the window it belongs to if that window were put away and shown again,
        // so then the window is left in place and the dialog is brought forward.
        [Fact]
        public Task OnWaylandAWindowWithADialogOpenIsNotShownAgain() => Run(() =>
        {
            var window = new CompatWindow { Width = 200, Height = 100, ShowActivated = false };
            var tray = CloseToTray.Attach(window, "KillerNotes", key => key, () => true);
            window.Show();
            var dialog = new CompatWindow { Width = 100, Height = 50, ShowActivated = false };
            dialog.Show(window);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            int opened = 0;
            window.Opened += (_, _) => opened++;
            tray.ShowWindow(wayland: true);
            Assert.Equal(0, opened);
            Assert.True(dialog.IsVisible);
            dialog.Close();
            window.Close();
        });

        // A window that started minimized and was maximized when last closed comes back maximized, on Wayland too, and
        // its first showing again doesn't put it away a second time.
        [Fact]
        public Task AWindowStartedMinimizedComesBackMaximizedOnWayland() => Run(() =>
        {
            var window = new CompatWindow { Width = 200, Height = 100, WindowState = WindowState.Maximized };
            var tray = CloseToTray.Attach(window, "KillerNotes", key => key, () => true);
            KillerFamily.Windowing.MinimizedStart.StartMinimized(window, App.OnWayland);
            window.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Equal(WindowState.Minimized, window.WindowState);
            tray.ShowWindow(wayland: true);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Equal(WindowState.Maximized, window.WindowState);
            Assert.True(window.IsVisible);
            window.Close();
        });

        // ---- Dictation ----

        private sealed class StallingMicrophone(int parts) : IMicrophone
        {
            internal ManualResetEventSlim Stalls { get; } = new();
            internal ManualResetEventSlim GoOn { get; } = new();
            private int _left = parts;
            public double DelayMs => 0;
            public void Dispose() { }
            public string? Read(byte[] data)
            {
                if (_left-- > 0) { Array.Fill(data, (byte)7); return null; }
                Stalls.Set();
                GoOn.Wait();
                return "gone";
            }
        }

        [Fact]
        public void WhatWasSaidIsKeptWhenTheSoundServerStopsAnswering()
        {
            var microphone = new StallingMicrophone(20);
            var before = DictationRecorder.OpenMicrophone;
            DictationRecorder.OpenMicrophone = () => (microphone, null);
            try
            {
                Assert.True(DictationRecorder.Start());
                Assert.True(microphone.Stalls.Wait(5000));
                byte[]? wav = DictationRecorder.Stop();
                Assert.NotNull(wav);
                Assert.InRange(wav.Length, WavEdit.SampleRate * 2, WavEdit.SampleRate * 2 + 200);
                Assert.NotNull(DictationRecorder.LastError);
            }
            finally
            {
                microphone.GoOn.Set();
                DictationRecorder.OpenMicrophone = before;
            }
        }
    }
}
