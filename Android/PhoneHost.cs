using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.Graphics;
using Android.Media;
using Android.Util;
using AndroidX.Core.Content;
using KillerNotes.Screens;
using KillerNotes.Services;

namespace KillerNotes.Phone
{
    /// <summary>What the app asks of Android while there is no window.</summary>
    internal class QuietHost(Context app) : Host
    {
        internal override string DataFolder { get; } = app.FilesDir!.AbsolutePath;
        internal override string CacheFolder { get; } = app.CacheDir!.AbsolutePath;
        internal override TimeSpan SinceStart => TimeSpan.FromMilliseconds(Android.OS.SystemClock.ElapsedRealtime());
        internal override IDisposable WatchNetwork(Action<bool, bool> now) => new NetworkWatch(app, now);
        internal override void CheckInBackground(bool on) => SyncCheck.Plan(app, on);
        internal override IFingerprint? Fingerprint => new Fingerprint(app);   // enough to forget, while asking needs the window
        internal override void Log(Exception problem) => Android.Util.Log.Error("KillerNotes", problem.ToString());
    }

    /// <summary>What the screens ask of Android.</summary>
    internal sealed class PhoneHost(Activity activity) : QuietHost(activity.ApplicationContext!)
    {
        private const int LongestSide = 2000;

        internal override string Version { get; } = activity.PackageManager!.GetPackageInfo(activity.PackageName!, 0)!.VersionName ?? "";
        internal override string DeviceName =>
            Android.Provider.Settings.Global.GetString(activity.ContentResolver, Android.Provider.Settings.Global.DeviceName) is { Length: > 0 } name ? name : Android.OS.Build.Model ?? "Android";

        internal override Task CopySecret(Avalonia.Input.Platform.IClipboard clipboard, string text)
        {
            if (activity.GetSystemService(Context.ClipboardService) is not ClipboardManager board || ClipData.NewPlainText("", text) is not { Description: { } about } clip) return base.CopySecret(clipboard, text);
            var secret = new Android.OS.PersistableBundle();
            secret.PutBoolean("android.content.extra.IS_SENSITIVE", true);   // Android 13 shows what was copied, and dots for this
            about.Extras = secret;
            board.PrimaryClip = clip;
            return Task.CompletedTask;
        }

#if !GOOGLE_PLAY   // Google makes the files it installs, so their SHA-256 would match no published one
        internal override string? AppFile => activity.ApplicationInfo?.SourceDir;
#endif

        internal override (string Publisher, string Thumbprint)? Signature
        {
            get
            {
                var signers = activity.PackageManager!.GetPackageInfo(activity.PackageName!, PackageInfoFlags.SigningCertificates)?.SigningInfo?.GetApkContentsSigners();
                if (signers is not { Length: > 0 } || signers[0].ToByteArray() is not { } bytes) return null;
                using var certificate = X509CertificateLoader.LoadCertificate(bytes);
                return (certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false), Convert.ToHexString(SHA256.HashData(bytes)));
            }
        }

        internal override IFingerprint? Fingerprint { get; } = new Fingerprint(activity);
        internal override Action<string, string>? Share => Send;
        internal override ISound? Sound => Microphone;
        internal Sound Microphone { get; } = new(activity);

        private readonly Lazy<SpeechLibrary?> _speech = new(() =>
        {
            var found = SpeechLibrary.Find(out string? problem);
            if (problem != null) Android.Util.Log.Warn("KillerNotes", problem);
            return found;
        });
        internal override ISpeech? Speech => _speech.Value;

        // Android before 11 takes no Back swipe while an app hides the navigation bar.
        internal override bool CanHideNavigation => OperatingSystem.IsAndroidVersionAtLeast(30) || !SwipesBack;

        /// <summary>The phone is set to swipes instead of navigation buttons. Xiaomi had them before Android did.</summary>
        private bool SwipesBack => Android.Provider.Settings.Secure.GetInt(activity.ContentResolver, "navigation_mode", 0) == 2
            || Android.Provider.Settings.Global.GetInt(activity.ContentResolver, "force_fsg_nav_bar", 0) == 1;

        internal override void FullScreenSet(bool on)
        {
            if (activity.Window is not { } window) return;
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                // Avalonia asks for bars that a swipe brings back for a moment. Android then takes no Back swipe.
                // 1 is BEHAVIOR_DEFAULT, a name that Android only has from 12 on. In 11 it is BEHAVIOR_SHOW_BARS_BY_SWIPE.
                if (on && window.InsetsController is { } bars) bars.SystemBarsBehavior = 1;
            }
            else if (on && SwipesBack) window.AddFlags(Android.Views.WindowManagerFlags.Fullscreen);
            else window.ClearFlags(Android.Views.WindowManagerFlags.Fullscreen);
        }

        internal override Avalonia.Thickness? FullScreenEdges(double scale)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(30)) return null;
            var insets = activity.Window?.DecorView.RootWindowInsets;
            double shown = CanHideNavigation ? 0 : insets?.StableInsetBottom ?? 0;
            return insets?.DisplayCutout is { } cut
                ? new(cut.SafeInsetLeft / scale, cut.SafeInsetTop / scale, cut.SafeInsetRight / scale, Math.Max(shown, cut.SafeInsetBottom) / scale) : new(0, 0, 0, shown / scale);
        }

        internal override Avalonia.Rect? CameraHole(double scale) =>
            OperatingSystem.IsAndroidVersionAtLeast(29) ? Place(Cutout?.BoundingRectTop, scale) : null;

        internal override Avalonia.Rect? SideCamera(double scale, bool right) =>
            OperatingSystem.IsAndroidVersionAtLeast(29) ? Place(right ? Cutout?.BoundingRectRight : Cutout?.BoundingRectLeft, scale) : null;

        private Android.Views.DisplayCutout? Cutout => activity.Window?.DecorView.RootWindowInsets?.DisplayCutout;

        private static Avalonia.Rect? Place(Android.Graphics.Rect? hole, double scale) => hole is { IsEmpty: false }
            ? new(hole.Left / scale, hole.Top / scale, hole.Width() / scale, hole.Height() / scale) : null;

        internal override bool HasKeyboard =>
            activity.Resources?.Configuration is { Keyboard: KeyboardType.Qwerty, HardKeyboardHidden: HardKeyboardHidden.No };

        internal override void StayAwake(bool on)
        {
            if (on) activity.Window?.AddFlags(Android.Views.WindowManagerFlags.KeepScreenOn);
            else activity.Window?.ClearFlags(Android.Views.WindowManagerFlags.KeepScreenOn);
        }

        internal override void HideFromSwitcher(bool hide)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(33)) activity.SetRecentsScreenshotEnabled(!hide);
        }

        private void Send(string path, string mime)
        {
            var file = FileProvider.GetUriForFile(activity, activity.PackageName + ".files", new Java.IO.File(path));
            var send = new Intent(Intent.ActionSend);
            send.SetType(mime);
            send.PutExtra(Intent.ExtraStream, file);
            send.AddFlags(ActivityFlags.GrantReadUriPermission);
            send.ClipData = ClipData.NewRawUri("", file);   // the permission goes to whichever app is picked
            activity.StartActivity(Intent.CreateChooser(send, (string?)null));
        }

        internal override (byte[] Bytes, string Extension) PreparePicture(byte[] bytes)
        {
            var size = new BitmapFactory.Options { InJustDecodeBounds = true };
            BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, size);
            bool isJpeg = bytes is [0xFF, 0xD8, ..];
            bool isKnown = isJpeg || bytes is [0x89, 0x50, ..] or [0x47, 0x49, ..] or [0x42, 0x4D, ..];
            // A photo can also say where it was taken, and that has no business in a note that is shared.
            if (isKnown && Math.Max(size.OutWidth, size.OutHeight) <= LongestSide && !(isJpeg && SaysMore(bytes))) return base.PreparePicture(bytes);

            // This turns a photo the way it was taken. The note gets a plain picture, without the rest.
            using var source = ImageDecoder.CreateSource(Java.Nio.ByteBuffer.Wrap(bytes)!);
            using var picture = ImageDecoder.DecodeBitmap(source, new Smaller());
            bool seeThrough = picture.HasAlpha;
            using var made = new MemoryStream();
            picture.Compress(seeThrough ? Bitmap.CompressFormat.Png! : Bitmap.CompressFormat.Jpeg!, 88, made);
            return (made.ToArray(), seeThrough ? "png" : "jpeg");
        }

        private static bool SaysMore(byte[] jpeg)
        {
            using var stream = new MemoryStream(jpeg);
            using var said = new ExifInterface(stream);
            return said.GetAttributeInt(ExifInterface.TagOrientation, 1) > 1 || said.GetAttribute(ExifInterface.TagGpsLatitude) != null;
        }

        private sealed class Smaller : Java.Lang.Object, ImageDecoder.IOnHeaderDecodedListener
        {
            public void OnHeaderDecoded(ImageDecoder decoder, ImageDecoder.ImageInfo info, ImageDecoder.Source source)
            {
                decoder.Allocator = ImageDecoderAllocator.Software;   // one that can be written to a file
                double by = (double)LongestSide / Math.Max(info.Size.Width, info.Size.Height);
                if (by < 1) decoder.SetTargetSize(Math.Max(1, (int)(info.Size.Width * by)), Math.Max(1, (int)(info.Size.Height * by)));
            }
        }
    }
}
