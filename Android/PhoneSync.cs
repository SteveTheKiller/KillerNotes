using Android.App;
using Android.App.Job;
using Android.Content;
using Android.Net;
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using KillerFamily.Sync;
using KillerNotes.Screens;
using KillerNotes.Services;
using CipherMode = Javax.Crypto.CipherMode;

namespace KillerNotes.Phone
{
    /// <summary>
    /// The way to the other devices, and what this phone needs for it. Nothing here connects by itself: a notepad that nobody has
    /// turned sync on for never asks for a way.
    /// </summary>
    internal static class PhoneSync
    {
        /// <summary>For the whole app, because a window and a check in the background must never sync twice at once.</summary>
        internal static SyncMeans Means(Context app)
        {
            string folder = Path.Combine(app.FilesDir!.AbsolutePath, "sync");
            var seal = new PhoneSeal();
            try { seal.ForgetIfKeyIsGone(folder); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Android.Util.Log.Error("KillerNotes", ex.ToString()); }
            return NoteSync.Means(folder, seal);
        }
    }

    /// <summary>
    /// Android wakes the app with this about every 15 minutes, as long as the phone is awake and has a network. It isn't an alarm,
    /// so it never wakes the phone itself.
    /// </summary>
    [Service(Name = "net.killernotes.SyncCheck", Permission = "android.permission.BIND_JOB_SERVICE", Exported = false)]
    public sealed class SyncCheck : JobService
    {
        private const int Id = 1;
        private CancellationTokenSource? _stop;

        internal static void Plan(Context app, bool on)
        {
            var jobs = (JobScheduler)app.GetSystemService(JobSchedulerService)!;
            if (!on) { jobs.Cancel(Id); return; }
            if (jobs.GetPendingJob(Id) != null) return;   // planning it again would start its 15 minutes anew
            jobs.Schedule(new JobInfo.Builder(Id, new ComponentName(app, Java.Lang.Class.FromType(typeof(SyncCheck))))
                .SetPeriodic((long)TimeSpan.FromMinutes(15).TotalMilliseconds)!.SetRequiredNetworkType(Android.App.Job.NetworkType.Any)!.SetPersisted(true)!.Build()!);
        }

        public override bool OnStartJob(JobParameters? parameters)
        {
            Run(parameters, _stop = new CancellationTokenSource());
            return true;
        }

        private async void Run(JobParameters? parameters, CancellationTokenSource stop)
        {
            try { await Checks.Run(new QuietHost(ApplicationContext!), stop.Token); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Android.Util.Log.Error("KillerNotes", ex.ToString()); }
            if (!stop.IsCancellationRequested) JobFinished(parameters, false);
        }

        // The network is gone, or it has taken too long. The next one goes on.
        public override bool OnStopJob(JobParameters? parameters)
        {
            _stop?.Cancel();
            return false;
        }
    }

    /// <summary>
    /// Tells whether the phone has a network, and whether it costs nothing by the amount. .NET can't: it takes one of Android's own
    /// pretend networks, which are always there, for a real one.
    /// </summary>
    internal sealed class NetworkWatch : ConnectivityManager.NetworkCallback
    {
        private readonly ConnectivityManager _manager;
        private readonly Action<bool, bool> _now;

        internal NetworkWatch(Context app, Action<bool, bool> now)
        {
            (_manager, _now) = ((ConnectivityManager)app.GetSystemService(Context.ConnectivityService)!, now);
            var active = _manager.ActiveNetwork;
            now(active != null, IsFree(_manager.GetNetworkCapabilities(active)));
            _manager.RegisterDefaultNetworkCallback(this);
        }

        // It also comes right after a new network, and when a Wi-Fi is marked as one that costs money.
        public override void OnCapabilitiesChanged(Network network, NetworkCapabilities capabilities) => _now(true, IsFree(capabilities));
        public override void OnLost(Network network) => _now(false, false);

        private static bool IsFree(NetworkCapabilities? network) => network?.HasCapability(NetCapability.NotMetered) == true;

        protected override void Dispose(bool disposing)
        {
            if (disposing) _manager.UnregisterNetworkCallback(this);
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Seals this device's keys with one that the phone's secure hardware keeps and never gives out. It needs no finger and no
    /// open screen, because a check in the background has nobody to ask. The notepad's own password is something else.
    /// </summary>
    internal sealed class PhoneSeal : ISyncSeal
    {
        private const string Store = "AndroidKeyStore", Way = "AES/GCM/NoPadding", Alias = "killernotes-sync", Probe = "killernotes-sync-probe";
        private const int TagBits = 128;

        public byte[] Seal(byte[] secret, byte[] what) => Try(() =>
        {
            var cipher = Cipher.GetInstance(Way)!;
            cipher.Init(CipherMode.EncryptMode, Keys().GetKey(Alias, null) ?? Make(Alias));
            cipher.UpdateAAD(what);
            byte[] closed = cipher.DoFinal(secret)!, start = cipher.GetIV()!;
            return (byte[])[(byte)start.Length, .. start, .. closed];
        });

        // A key that's missing is never made here. The new one couldn't open anything, and the next save would write over
        // what the old one can still open.
        public byte[] Open(byte[] bytes, byte[] what) => Try(() =>
        {
            if (bytes.Length < 1 || bytes.Length < 1 + bytes[0]) throw new SyncSecretsException("A file with this device's keys is damaged.");
            var key = Keys().GetKey(Alias, null) ?? throw new SyncSecretsException("The phone doesn't have the key for this device's keys.");
            var cipher = Cipher.GetInstance(Way)!;
            cipher.Init(CipherMode.DecryptMode, key, new GCMParameterSpec(TagBits, bytes, 1, bytes[0]));
            cipher.UpdateAAD(what);
            return cipher.DoFinal(bytes, 1 + bytes[0], bytes.Length - 1 - bytes[0])!;
        });

        /// <summary>
        /// The files can outlive the key. Uninstalling can keep the notes, and these files with them, and only Android 16 was seen
        /// to keep the key too. Without it this phone isn't one of the devices anymore, and the files only stand in the way of
        /// adding it again. Android says that a key isn't there also when it just can't look, so it counts only if a new one can
        /// be found.
        /// </summary>
        internal void ForgetIfKeyIsGone(string folder)
        {
            if (!Directory.Exists(folder) || Directory.GetFiles(folder, "*.key").Length == 0 || Keys().ContainsAlias(Alias)) return;
            Make(Probe);
            try { if (!Keys().ContainsAlias(Probe) || Keys().ContainsAlias(Alias)) return; }
            finally { Keys().DeleteEntry(Probe); }
            Directory.Delete(folder, recursive: true);
        }

        private static T Try<T>(Func<T> work)
        {
            try { return work(); }
            catch (Exception ex) when (ex is GeneralSecurityException or Java.IO.IOException or ProviderException or Java.Lang.IllegalStateException)
            {
                throw new SyncSecretsException("The phone doesn't give out this device's keys.", ex);
            }
        }

        private static KeyStore Keys()
        {
            var keys = KeyStore.GetInstance(Store)!;
            keys.Load(null);
            return keys;
        }

        private static IKey Make(string alias)
        {
            var maker = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, Store)!;
            maker.Init(new KeyGenParameterSpec.Builder(alias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
                .SetBlockModes(KeyProperties.BlockModeGcm)
                .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)
                .SetKeySize(256)
                .Build());
            return maker.GenerateKey()!;
        }
    }
}
