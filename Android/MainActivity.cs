using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Avalonia;
using Avalonia.Android;
using Avalonia.Themes.Simple;
using KillerNotes.Screens;

namespace KillerNotes.Phone
{
    [Android.App.Application]
    public sealed class PhoneApplication(nint handle, JniHandleOwnership transfer) : AvaloniaAndroidApplication<PhoneApp>(handle, transfer);

    public sealed class PhoneApp : Avalonia.Application
    {
        public override void Initialize() => Styles.Add(new SimpleTheme());
    }

    /// <summary>The app's only window. Turning the phone or changing its settings leaves it as it is.</summary>
    [Activity(Name = "net.killernotes.Main", Label = "KillerNotes", MainLauncher = true, Exported = true, Theme = "@style/App", LaunchMode = LaunchMode.SingleTask,
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.UiMode
            | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.Density | ConfigChanges.FontScale | ConfigChanges.Locale | ConfigChanges.LayoutDirection)]
    public sealed class MainActivity : AvaloniaMainActivity
    {
        private AppView? _app;
        private ScreenOff? _screen;
        private PhoneHost? _host;

        public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
        {
            base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
            _host?.Microphone.Answered(requestCode, grantResults);
        }

        // Avalonia reads the Back key as Escape, and then Android reports Back as well: one press would close
        // two things, or close the calculator and leave the app. Only Android's report is let through.
        public override bool DispatchKeyEvent(KeyEvent? e) =>
            e is { KeyCode: Keycode.Back } ? e.Dispatch(this, Window?.DecorView.KeyDispatcherState, this) : base.DispatchKeyEvent(e);

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            Begin();
        }

        private bool _isInSight, _isOver;

        // The window before this one may still be changing the password. Until it is done, this one shows
        // nothing of the notes and has nothing that could lock or close them.
        private async void Begin()
        {
            bool waits = !AppView.LastOne.IsCompleted;
            await AppView.LastOne;
            if (_isOver) return;
            _host = new PhoneHost(this);
            _app = new AppView(_host);
#if PHONE_DEMO
            var app = _app;
            app.BeforeStart = () => DemoNotepad.Make(app);
#endif
            Content = _app;
            _screen = new ScreenOff(_app.ScreenLocked);
            RegisterReceiver(_screen, new IntentFilter(Intent.ActionScreenOff));
            if (waits && !_isInSight) _app.Left();
        }

        // Android before 11 brings the bars back for a question such as the one about the microphone, and
        // then leaves them there, over the app.
        public override void OnWindowFocusChanged(bool hasFocus)
        {
            base.OnWindowFocusChanged(hasFocus);
            if (hasFocus && _app?.Settings.Is("FullScreen") == true) _app.ApplyFullScreen();
        }

        protected override void OnStart()
        {
            base.OnStart();
            _isInSight = true;
            _app?.Returned();
        }

        protected override void OnStop()
        {
            _isInSight = false;
            _app?.Left();
            base.OnStop();
        }

        protected override void OnDestroy()
        {
            _isOver = true;
            if (_screen != null) UnregisterReceiver(_screen);
            // Android can keep the process, and the next window starts from the beginning.
            _app?.Ended();
            (_screen, _app, _host) = (null, null, null);
            base.OnDestroy();
        }

        private sealed class ScreenOff(Action off) : BroadcastReceiver
        {
            public override void OnReceive(Context? context, Intent? intent) => off();
        }
    }
}
