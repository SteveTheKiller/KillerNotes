using Avalonia.Input.Platform;

namespace KillerNotes.Screens
{
    /// <summary>What only the system the app runs on can do. What Avalonia offers itself, such as
    /// picking files, the keyboard and the status bar, is not here.</summary>
    internal class Host
    {
        /// <summary>Where the databases and the settings are kept.</summary>
        internal virtual string DataFolder => throw new NotSupportedException();

        /// <summary>A folder whose files may disappear between two runs.</summary>
        internal virtual string CacheFolder => Path.GetTempPath();

        internal virtual string Version => "";

        /// <summary>What its owner calls this device, for the list of those that sync.</summary>
        internal virtual string DeviceName => "";

        /// <summary>Copies something that no keyboard or preview should show.</summary>
        internal virtual Task CopySecret(IClipboard clipboard, string text) => clipboard.SetTextAsync(text);

        /// <summary>Tells from any thread whether there is a network, and whether it is one that costs nothing, such as Wi-Fi. Once
        /// right away and then after every change, until the result is disposed. Null where .NET can tell by itself.</summary>
        internal virtual IDisposable? WatchNetwork(Action<bool, bool> now) => null;

        /// <summary>Has the system wake the app now and then for <see cref="Checks.Run"/>, also after a restart, or no longer.</summary>
        internal virtual void CheckInBackground(bool on) { }

        /// <summary>The time since the phone was started, with the time it slept. Unlike its clock, nobody can set it.</summary>
        internal virtual TimeSpan SinceStart => TimeSpan.FromMilliseconds(Environment.TickCount64);

        /// <summary>The folder somebody picked for the backups. Null when it is not there any more.</summary>
        internal virtual async Task<IBackupFolder?> BackupFolder(Avalonia.Platform.Storage.IStorageProvider files, string bookmark) =>
            await files.OpenFolderBookmarkAsync(bookmark) is { } folder ? new PickedFolder(folder) : null;

        /// <summary>Asks where a new file shall go, and gives what to write it into. Null when nobody picked a place.</summary>
        internal virtual async Task<Stream?> NewFile(Avalonia.Platform.Storage.IStorageProvider files, Avalonia.Platform.Storage.FilePickerSaveOptions options) =>
            await files.SaveFilePickerAsync(options) is { } file ? await file.OpenWriteAsync() : null;

        /// <summary>Who signed the app, and the SHA-256 of the certificate. The system has checked the
        /// signature before it installed the app. Null when there is none.</summary>
        internal virtual (string Publisher, string Thumbprint)? Signature => null;

        /// <summary>The file the app was installed from. About shows its SHA-256, and no such line when this is null.</summary>
        internal virtual string? AppFile => null;

        /// <summary>Hands a file to the system's share menu. Null where there is none.</summary>
        internal virtual Action<string, string>? Share => null;

        internal virtual IFingerprint? Fingerprint => null;

        /// <summary>The microphone and the speaker. Null where there are none.</summary>
        internal virtual ISound? Sound => null;

        /// <summary>What turns recordings into text. Null where that does not work.</summary>
        internal virtual Services.ISpeech? Speech => null;

        /// <summary>A file from the internet, as far as it has arrived, and how long it will be. Only speech
        /// models come this way.</summary>
        internal virtual async Task<(Stream Body, long? Length)> Fetch(string address, CancellationToken stop)
        {
            var answer = await Web.Value.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false);
            try
            {
                answer.EnsureSuccessStatusCode();
                // Closing the stream closes the connection.
                return (await answer.Content.ReadAsStreamAsync(stop).ConfigureAwait(false), answer.Content.Headers.ContentLength);
            }
            catch { answer.Dispose(); throw; }
        }

        private static readonly Lazy<HttpClient> Web = new(() =>
        {
            var web = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };   // until it answers, not for the whole file
            web.DefaultRequestHeaders.UserAgent.ParseAdd("KillerNotes");
            return web;
        });

        /// <summary>True while a real keyboard is attached.</summary>
        internal virtual bool HasKeyboard => false;

        /// <summary>False where a swipe from the edge would stop going back if the navigation bar were hidden.
        /// Full screen then hides only the status bar, which the host does itself.</summary>
        internal virtual bool CanHideNavigation => true;

        /// <summary>Full screen was switched on or off, or has to be set again.</summary>
        internal virtual void FullScreenSet(bool on) { }

        /// <summary>What the camera takes of the screen while the system's bars are hidden. Only where the
        /// system goes on counting a hidden bar as covered, which Android did before 11. Otherwise null.</summary>
        internal virtual Avalonia.Thickness? FullScreenEdges(double scale) => null;

        /// <summary>Where the camera is in the top edge of the screen. Null where there is none.</summary>
        internal virtual Avalonia.Rect? CameraHole(double scale) => null;

        /// <summary>The camera in the left or the right edge, where a phone on its side has it, measured from the
        /// top left. Null where there is none.</summary>
        internal virtual Avalonia.Rect? SideCamera(double scale, bool right) => null;

        /// <summary>Keeps the screen on while something is worked out that a locked phone would break off.</summary>
        internal virtual void StayAwake(bool on) { }

        /// <summary>Keeps the picture of the app in the list of open apps empty.</summary>
        internal virtual void HideFromSwitcher(bool hide) { }

        /// <summary>A picked picture as it goes into a note. A phone's photos are turned upright and made
        /// smaller here, because neither this app nor the Windows one reads which way up they were taken.</summary>
        internal virtual (byte[] Bytes, string Extension) PreparePicture(byte[] bytes) =>
            (bytes, bytes is [0x89, 0x50, ..] ? "png" : bytes is [0x47, 0x49, ..] ? "gif" : bytes is [0x42, 0x4D, ..] ? "bmp" : "jpeg");

        internal virtual void Log(Exception problem) => System.Diagnostics.Trace.WriteLine(problem);
    }

    /// <summary>Passwords that only a registered fingerprint gets out again. Each is kept under the name
    /// of its database.</summary>
    internal interface IFingerprint
    {
        /// <summary>The phone has a reader and somebody's finger is registered on it.</summary>
        bool IsReady { get; }

        bool Holds(string name);

        /// <summary>Asks for the finger, then keeps the password. False when the person called it off.</summary>
        Task<bool> Keep(string name, string password, string title, string cancel);

        /// <summary>Asks for the finger and returns the password. Null when the person called it off or
        /// the system no longer gives it out, such as after a new finger was registered. Holds tells
        /// the two apart.</summary>
        Task<string?> Get(string name, string title, string cancel);

        void Forget(string name);
    }
}
