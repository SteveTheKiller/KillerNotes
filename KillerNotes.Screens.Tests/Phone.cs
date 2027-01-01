using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Themes.Simple;
using Avalonia.Threading;
using Avalonia.VisualTree;
using KillerNotes.Services;

namespace KillerNotes.Screens.Tests
{
    public sealed class TestApp : Application
    {
        public override void Initialize() => Styles.Add(new SimpleTheme());

        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<TestApp>().UseSkia().WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }

    internal sealed class TestHost(string folder) : Host
    {
        internal override string DataFolder => folder;
        internal override string CacheFolder => Directory.CreateDirectory(Path.Combine(folder, "cache")).FullName;
        internal override string DeviceName => "Pixel 8a";
        internal List<string> Copied { get; } = [];
        internal override Task CopySecret(Avalonia.Input.Platform.IClipboard clipboard, string text) { Copied.Add(text); return Task.CompletedTask; }
        /// <summary>The phone says whether there is a network, and whether it costs nothing.</summary>
        internal Action<bool, bool>? Network { get; private set; }
        internal override IDisposable WatchNetwork(Action<bool, bool> now)
        {
            (Network = now)(true, true);
            return new MemoryStream();
        }
        /// <summary>Whether the phone wakes the app for sync.</summary>
        internal bool IsChecked { get; private set; }
        internal override void CheckInBackground(bool on) { IsChecked = on; Planned(on); }
        internal Action<bool> Planned { get; set; } = _ => { };
        internal TimeSpan Running { get; set; } = TimeSpan.FromDays(3);
        internal override TimeSpan SinceStart => Running;
        internal IBackupFolder? Backups { get; set; }
        internal override Task<IBackupFolder?> BackupFolder(Avalonia.Platform.Storage.IStorageProvider files, string bookmark) => Task.FromResult(Backups);
        /// <summary>Where a new file goes, by the name that is suggested for it.</summary>
        internal Func<string, Stream?> Picks { get; set; } = _ => null;
        internal override Task<Stream?> NewFile(Avalonia.Platform.Storage.IStorageProvider files, Avalonia.Platform.Storage.FilePickerSaveOptions options) => Task.FromResult(Picks(options.SuggestedFileName + "." + options.DefaultExtension));
        internal override string Version => "2.1.0";
        internal (string Publisher, string Thumbprint)? Signed { get; set; }
        internal override (string Publisher, string Thumbprint)? Signature => Signed;
        internal string? App { get; set; }
        internal override string? AppFile => App;
        internal override bool HasKeyboard => true;   // no on-screen keyboard exists here
        internal override IFingerprint? Fingerprint => Finger;
        internal override Action<string, string>? Share => (path, _) => Shared.Add(path);
        internal TestSound Ears { get; } = new();
        internal override ISound? Sound => Ears;

        internal TestSpeech? Listener { get; set; } = new();
        internal override ISpeech? Speech => Listener;
        internal bool IsAwake { get; private set; }
        internal override void StayAwake(bool on) => IsAwake = on;

        /// <summary>What the internet answers.</summary>
        internal Func<string, (Stream, long?)> Web { get; set; } = _ => throw new HttpRequestException("The test is offline");
        internal List<string> Asked { get; } = [];
        internal override Task<(Stream Body, long? Length)> Fetch(string address, CancellationToken stop) { Asked.Add(address); return Task.FromResult<(Stream, long?)>(Web(address)); }

        internal Thickness? Edges { get; set; }
        internal override Thickness? FullScreenEdges(double scale) => Edges;
        internal Rect? Hole { get; set; }
        internal override Rect? CameraHole(double scale) => Hole;
        /// <summary>The camera at the side of a phone on its side.</summary>
        internal Rect? SideHole { get; set; }
        internal override Rect? SideCamera(double scale, bool right) => SideHole is { } hole && hole.X > 0 == right ? hole : null;

        internal TestFinger? Finger { get; set; }
        internal List<string> Shared { get; } = [];
        internal bool Hidden { get; private set; }
        internal List<Exception> Problems { get; } = [];

        internal override void HideFromSwitcher(bool hide) => Hidden = hide;
        internal override void Log(Exception problem) => Problems.Add(problem);
    }

    /// <summary>A microphone that hears what the test says, and a speaker that says where it is.</summary>
    internal sealed class TestSound : ISound
    {
        private Action<byte[]>? _heard;

        internal bool IsAllowed { get; set; } = true;
        internal bool IsThere { get; set; } = true;
        internal Speaker? Plays { get; private set; }
        internal byte[]? Decoded { get; set; }

        public Task<bool> MayRecord() => Task.FromResult(IsAllowed);
        public bool IsRecording => _heard != null;
        public bool Record(Action<byte[]> heard) { if (IsThere) _heard = heard; return IsThere; }
        public void StopRecording() => _heard = null;
        internal void Vanish() => _heard = null;
        internal ManualResetEventSlim? Reads { get; set; }   // it takes until this is set
        public byte[]? ToWav(byte[] flac) { Reads?.Wait(20_000); return Decoded; }

        /// <summary>A tone of this strength for this long.</summary>
        internal void Say(int ms, double loud) => _heard!(Tone(ms, loud));

        internal static byte[] Tone(int ms, double loud)
        {
            var pcm = new byte[ms * 32];
            for (int i = 0; i < pcm.Length / 2; i++)
                BitConverter.TryWriteBytes(pcm.AsSpan(i * 2), (short)(Math.Sin(i / 6.0) * loud * 32000));
            return pcm;
        }

        public IPlaying? Play(byte[] wav, int fromMs) => Plays = new Speaker(wav) { PositionMs = fromMs };

        internal sealed class Speaker(byte[] wav) : IPlaying
        {
            internal byte[] Wav => wav;
            public int PositionMs { get; set; }
            public bool IsDone { get; set; }
            internal bool IsStopped { get; private set; }
            public void Stop() => IsStopped = true;
        }
    }

    /// <summary>A speech engine that hears what the test says, in seconds and language.</summary>
    internal sealed class TestSpeech : ISpeech
    {
        private int _open;

        /// <summary>What is heard in this many seconds of this language. The step is the engine's own.</summary>
        internal Func<double, string, Func<int, bool>, string?> Hears { get; set; } = (_, _, _) => " Buy milk and strings.";
        internal List<string> Models { get; } = [];
        internal int Open => Volatile.Read(ref _open);
        internal bool Overlapped { get; private set; }

        IListener ISpeech.Open(string model)
        {
            lock (Models) Models.Add(Path.GetFileName(model));
            if (Interlocked.Increment(ref _open) > 1) Overlapped = true;
            return new Ear(this);
        }

        private sealed class Ear(TestSpeech speech) : IListener
        {
            public string? Hear(float[] samples, string language, Func<int, bool> step) => speech.Hears(samples.Length / 16000.0, language, step);
            public void Dispose() => Interlocked.Decrement(ref speech._open);
        }
    }

    internal sealed class TestFinger : IFingerprint
    {
        internal Dictionary<string, string> Kept { get; } = [];
        public bool IsReady => true;
        public bool Holds(string name) => Kept.ContainsKey(name);
        public Task<bool> Keep(string name, string password, string title, string cancel) { Kept[name] = password; return Task.FromResult(true); }
        internal bool Refuses { get; init; }
        internal bool Drops { get; init; }   // as a phone does after another finger was registered
        internal int Asked { get; private set; }
        public Task<string?> Get(string name, string title, string cancel) { Asked++; if (Drops) Forget(name); return Task.FromResult(Refuses ? null : Kept.GetValueOrDefault(name)); }
        public void Forget(string name) => Kept.Remove(name);
    }

    /// <summary>The whole app in a window that exists only in memory, the size of a phone, and a finger.</summary>
    internal sealed class Phone
    {
        private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(TestApp));

        internal TestHost Host { get; }
        internal AppView App { get; private set; }
        internal Window Window { get; private set; }
        internal DateTimeOffset Now { get; set; } = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

        private Phone(string folder, double width, double height, TestFinger? finger)
        {
            Host = new TestHost(folder) { Finger = finger };
            AppView.Moves = false;
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            Start(width, height);
        }

        [MemberNotNull(nameof(App), nameof(Window))]
        private void Start(double width, double height)
        {
            App = new AppView(Host, () => Now);
            Window = new Window { Width = width, Height = height, Content = App };
            Window.Show();
            Settle();
        }

        /// <summary>The window goes for good, while the app's process stays.</summary>
        internal void Gone()
        {
            App.Ended();
            Window.Close();
        }

        internal void Back() => Start(Window.Width, Window.Height);

        internal static Task Run(string folder, Func<Phone, Task> test, double width = 412, double height = 892, TestFinger? finger = null) =>
            Session.Dispatch(async () =>
            {
                var phone = new Phone(folder, width, height, finger);
                try { await test(phone); }
                finally { phone.App.Note.Clear(); phone.Window.Close(); }
                return true;
            }, CancellationToken.None);

        internal static Task Run(string folder, Action<Phone> test, double width = 412, double height = 892, TestFinger? finger = null) =>
            Run(folder, phone => { test(phone); return Task.CompletedTask; }, width, height, finger);

        internal void Settle()
        {
            for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); Window.UpdateLayout(); }
        }

        /// <summary>Lets work on another thread come back, such as opening a database.</summary>
        internal async Task Until(Func<bool> done, int seconds = 20)
        {
            for (var end = DateTime.UtcNow.AddSeconds(seconds); !done() && DateTime.UtcNow < end;) { await Task.Delay(20); Settle(); }
            Settle();
            if (!done()) throw new TimeoutException("It never happened. On the screen: " + string.Join(" | ", Texts()) + string.Concat(Host.Problems.Select(p => "\nLogged: " + p)));
        }

        /// <summary>Whether the theme's artwork is on the screen. True for a theme that has none.</summary>
        internal bool HasArtwork => !App.Kit.HasInk || new[] { "PaneBrush", "BackgroundBrush", "MenuBackgroundBrush" }
            .All(name => App.Kit.Ground(name) is Avalonia.Media.ImageBrush { Stretch: Avalonia.Media.Stretch.None });

        /// <summary>A picture of the screen, when KN_SCREENS_PNG_DIR says where to.</summary>
        internal void Picture(string name)
        {
            Settle();
            // Trash Polka's ink and Exposure's film are drawn on another thread, over the plain color that is there until then.
            for (var end = DateTime.UtcNow.AddSeconds(20); !HasArtwork; Settle())
            {
                if (DateTime.UtcNow > end) throw new TimeoutException("The theme's artwork never came." + string.Concat(Host.Problems.Select(p => "\nLogged: " + p)));
                Thread.Sleep(20);
            }
            var frame = Window.CaptureRenderedFrame();
            if (Environment.GetEnvironmentVariable("KN_SCREENS_PNG_DIR") is { Length: > 0 } folder && frame != null)
            {
                Directory.CreateDirectory(folder);
                frame.Save(Path.Combine(folder, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            }
        }

        /// <summary>How many different colors are in a part of the screen.</summary>
        internal int ColorsIn(PixelRect part)
        {
            Settle();
            using var frame = Window.CaptureRenderedFrame()!;
            var pixels = new uint[part.Width * part.Height];
            var pinned = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try { frame.CopyPixels(part, pinned.AddrOfPinnedObject(), pixels.Length * 4, part.Width * 4); }
            finally { pinned.Free(); }
            return pixels.Distinct().Count();
        }

        internal IEnumerable<string> Texts() => App.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text?.Length > 0).Select(t => t.Text!);
        internal bool Shows(string text) => Texts().Any(t => t.Contains(text, StringComparison.Ordinal));

        /// <summary>The button a screen reader would find under this name, in front of everything else.</summary>
        internal Control Find(string name)
        {
            var all = App.GetVisualDescendants().OfType<Control>().Where(c => c is Button or TextBox && c.IsEffectivelyVisible && AutomationProperties.GetName(c) == name).ToList();
            return all.Count > 0 ? all[^1] : throw new InvalidOperationException($"No \"{name}\". On the screen: " + string.Join(" | ", Texts()));
        }

        /// <summary>A Killer icon, or one of the lines that marks and all of 98SE have.</summary>
        internal static bool IsIcon(Visual one) => one is KillerIcon or Avalonia.Controls.Shapes.Path;

        /// <summary>Where the icon of a button is drawn, which is less than its box.</summary>
        internal Rect Drawn(Control button)
        {
            var icon = button.GetVisualDescendants().Single(IsIcon);
            if (icon is Avalonia.Controls.Shapes.Path line) return line.Data!.Bounds.Inflate(line.StrokeThickness / 2).TransformToAABB(line.TransformToVisual(Window)!.Value);
            // Its shapes are fitted to the screen's pixels, which they are measured in.
            string name = (string)typeof(KillerIcon).GetField("_name", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(icon)!;
            var fitted = KillerFamily.Controls.KillerIconFit.For(name, (int)Math.Round(icon.Bounds.Width * Window.RenderScaling));
            var parts = new[] { fitted.Shape.Body, fitted.Shape.Over }.Where(path => path.Length > 0).Select(path => Avalonia.Media.StreamGeometry.Parse("F1 " + path).Bounds);
            return (parts.Aggregate((a, b) => a.Union(b)).Inflate(fitted.Outline) * (1 / Window.RenderScaling)).TransformToAABB(icon.TransformToVisual(Window)!.Value);
        }

        internal Point Middle(Control control) => control.TranslatePoint(new(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)!.Value;

        /// <summary>Taps where the thing is, so something in front of it gets the tap, as on a phone.</summary>
        internal void Tap(string name) => Tap(Reach(Find(name)));

        // A person scrolls to it first.
        internal Point Reach(Control target)
        {
            target.BringIntoView();
            Settle();
            return Middle(target);
        }

        internal void Tap(Point at)
        {
            Window.TouchEnd(Window.TouchBegin(at), at);
            Settle();
        }

        internal void Keys(string text)
        {
            Window.KeyTextInput(text);
            Settle();
        }

        internal async Task Hold(string name)
        {
            await Task.Delay(600);   // or it is the second half of a double tap on what was touched last
            var at = Reach(Find(name));
            var finger = Window.TouchBegin(at);
            await Task.Delay(900);
            Settle();
            Window.TouchEnd(finger, at);
            Settle();
        }

        internal void Swipe(Point from, Point to)
        {
            var finger = Window.TouchBegin(from);
            for (int i = 1; i <= 10; i++) Window.TouchMove(finger, new(from.X + (to.X - from.X) * i / 10, from.Y + (to.Y - from.Y) * i / 10));
            Window.TouchEnd(finger, to);
            Settle();
        }

        internal void Type(string into, string text)
        {
            var box = App.GetVisualDescendants().OfType<TextBox>().Last(b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == into);
            box.Focus();
            box.Text = text;
            Settle();
        }
    }
}
