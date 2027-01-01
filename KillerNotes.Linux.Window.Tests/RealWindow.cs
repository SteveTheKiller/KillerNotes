using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using KillerNotes.Engine.Tests;
using KillerNotes.Shell;
using KillerNotes.Surface;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The app itself, started as --demo starts it.</summary>
    internal sealed class RealApp : App
    {
        // The settings and notepads of the tests, so that none of them can reach the ones of whoever runs them.
        private static readonly string Home = Path.Combine(Path.GetTempPath(), "kn-window-" + Guid.NewGuid().ToString("N"));

        [ModuleInitializer]
        internal static void LeaveTheRealFilesAlone()
        {
            // Windows gives every program the user's own folder, whatever these variables say. The app would start on the real
            // settings there and end in the real crash log, because it needs X11.
            if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("These tests start the Linux app, so they run on Linux only, for example in WSL.");
            foreach (string name in new[] { "CONFIG", "DATA", "CACHE", "STATE" })
                Environment.SetEnvironmentVariable($"XDG_{name}_HOME", Directory.CreateDirectory(Path.Combine(Home, name)).FullName);
            AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(Home, true); } catch (IOException) { } };
        }

        public static AppBuilder BuildAvaloniaApp()
        {
            if (!UriParser.IsKnownScheme("pack")) UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);
            Args = ["--demo"];
            Startup.Defaults();
            var builder = AppBuilder.Configure<RealApp>().UseSkia().With(Startup.Fonts(SkiaSharp.SKFontManager.Default.GetFontFamilies())).UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
            // The test session sets the app up itself and leaves it without a lifetime, which is what holds the main window.
            typeof(AppBuilder).GetField("_lifetime", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .SetValue(builder, new ClassicDesktopStyleApplicationLifetime());
            return builder;
        }
    }

    /// <summary>The main window on the demo notepad, driven by keys, mouse and text as the desktop would send them. All tests
    /// share it, so each starts with a note of its own.</summary>
    internal sealed class RealWindow
    {
        private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(RealApp), AvaloniaTestIsolationLevel.PerAssembly);
        private static RealWindow? _shared;

        private static IClassicDesktopStyleApplicationLifetime Desktop =>
            Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime ?? throw new InvalidOperationException("The app doesn't run as on a desktop.");

        internal MainWindow Window { get; } = (MainWindow)Desktop.MainWindow!;

        /// <summary>The app's open windows, its dialogs too.</summary>
        internal static IReadOnlyList<Avalonia.Controls.Window> Windows => Desktop.Windows;

        internal static Task Run(Action<RealWindow> test) => Run(real => { test(real); return Task.CompletedTask; });

        internal static Task Run(Func<RealWindow, Task> test) => Session.Dispatch(async () =>
        {
            if (_shared is not { } real)
            {
                Control.LoadedEvent.AddClassHandler<TopLevel>((top, _) => { if (!Tops.Contains(top)) Tops.Add(top); });
                real = new RealWindow();
                (real.Window.Width, real.Window.Height) = (1200, 800);
                real.Window.Show();
                await real.Until(() => real.NoteId > 0, "the demo notes");
                _shared = real;
            }
            real.PutListBack();
            await test(real);
            return true;
        }, CancellationToken.None);

        // A test that dragged the note list wider leaves the next one less room for its tabs.
        private void PutListBack()
        {
            var width = typeof(MainWindow).GetField("_sidebarBaseWidth", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            _listWidth ??= width.GetValue(Window);
            if (Equals(width.GetValue(Window), _listWidth)) return;
            width.SetValue(Window, _listWidth);
            ((MainWindow)Window).RefreshSidebarWidth();
            Settle();
        }
        private object? _listWidth;

        // Menus, cards and dialogs are in windows of their own.
        private static readonly List<TopLevel> Tops = [];

        /// <summary>What can be seen in any of the app's windows.</summary>
        // A closed window keeps its controls, and they still say they're effectively visible, so only open windows count.
        internal static IEnumerable<T> Shown<T>() where T : Control => Tops.Where(top => top.IsVisible).SelectMany(top => top.GetVisualDescendants().OfType<T>()).Where(c => c.IsEffectivelyVisible);

        /// <summary>Opens a dialog, which has the window until it is closed, and does something in it meanwhile.</summary>
        internal async Task InDialog<T>(Action open, Func<T, Task> what) where T : TopLevel
        {
            Exception? wrong = null;
            bool done = false;
            Dispatcher.UIThread.Post(async () =>
            {
                T? box = null;
                try
                {
                    // Not Until: it runs the window's queued work itself, and work that opens a dialog later, once the one
                    // before has faded out, would keep it from ever coming back.
                    for (int i = 0; i < 500 && (box = Tops.OfType<T>().LastOrDefault(t => t.IsVisible)) == null; i++) await Task.Delay(20);
                    await what(box ?? throw new TimeoutException($"No {typeof(T).Name} opened."));
                }
                catch (Exception ex) { wrong = ex; }
                (box as Avalonia.Controls.Window)?.Close();
                done = true;
            });
            open();
            await Until(() => done && !Tops.OfType<T>().Any(t => t.IsVisible), typeof(T).Name + " to close", 120);
            if (wrong != null) throw new InvalidOperationException(wrong.Message, wrong);
        }

        /// <summary>Clicks a tile, button or row by the text on it, once it is there.</summary>
        internal async Task Choose(string text)
        {
            TextBlock? found = null;
            await Until(() => (found = Shown<TextBlock>().LastOrDefault(t => t.Text == text)) != null, $"\"{text}\"");
            Click(found!);
        }

        internal NoteView Editor => Named<NoteView>(null, v => v.IsEffectivelyVisible);
        internal NoteSurface Surface => Editor.Surface;
        internal string Note => Notes.Show(Editor.Engine.Note);
        internal string Status => Named<TextBlock>("StatusText").Text ?? "";

        internal long NoteId => (long)typeof(MainWindow).GetField("_currentId", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(Window)!;

        internal IEnumerable<T> Find<T>() where T : Visual => Window.GetVisualDescendants().OfType<T>();

        internal T Named<T>(string? name, Func<T, bool>? wanted = null) where T : Control => Find<T>().First(c => (name == null || c.Name == name) && wanted?.Invoke(c) != false);

        /// <summary>Lets the window work until something is so.</summary>
        internal async Task Until(Func<bool> so, string what, int seconds = 5)
        {
            for (int i = 0; i < seconds * 50; i++)
            {
                Settle();
                if (so()) return;
                await Task.Delay(20);
            }
            throw new TimeoutException($"Waited {seconds} seconds for {what}. The status says: {Status}");
        }

        internal void Settle()
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }

        internal WriteableBitmap Picture()
        {
            Settle();
            return Window.CaptureRenderedFrame()!;
        }

        /// <summary>Saves what the window shows, to look at, when KN_WINDOW_SHOTS names a folder.</summary>
        internal void Shoot(string name)
        {
            if (Environment.GetEnvironmentVariable("KN_WINDOW_SHOTS") is { Length: > 0 } folder) Picture().Save(Path.Combine(folder, name + ".png"), PngBitmapEncoderOptions.Default);
        }

        internal static void Shoot(string name, TopLevel window)
        {
            if (Environment.GetEnvironmentVariable("KN_WINDOW_SHOTS") is { Length: > 0 } folder) window.CaptureRenderedFrame()?.Save(Path.Combine(folder, name + ".png"), PngBitmapEncoderOptions.Default);
        }

        internal void Press(Key key, RawInputModifiers with = RawInputModifiers.None)
        {
            Window.KeyPress(key, with, PhysicalKey.None, null);
            Window.KeyRelease(key, with, PhysicalKey.None, null);
            Settle();
        }

        internal void Type(string text)
        {
            Window.KeyTextInput(text);
            Settle();
        }

        internal void Click(Visual on, MouseButton button = MouseButton.Left) => Click(on, new Rect(on.Bounds.Size).Center, button);

        /// <summary>A click on a place in something, in the window that it is in: a menu has one of its own.</summary>
        internal void Click(Visual on, Point place, MouseButton button = MouseButton.Left)
        {
            var top = TopLevel.GetTopLevel(on)!;
            var at = on.TranslatePoint(place, top)!.Value;
            // A real mouse leaves one window for the next. Here each window has its own, which has to be moved out of it.
            if (top is Avalonia.Controls.Window)
                foreach (var other in Windows.Where(w => w != top && w.IsVisible && w.IsPointerOver).ToList()) other.MouseMove(new Point(-10, -10));
            top.MouseMove(at);
            top.MouseDown(at, button);
            top.MouseUp(at, button);
            Settle();
        }

        /// <summary>A new note with some text typed into it. The caret stays at its end.</summary>
        internal void WriteNote(string text)
        {
            long was = NoteId;
            Press(Key.N, RawInputModifiers.Control);
            Assert.NotEqual(was, NoteId);
            Surface.Focus();
            Type(text);
        }
    }
}
