using System.Security.Cryptography;
using System.Text;
using Android.App;
using Android.Content;
using Android.Hardware.Biometrics;
using Android.OS;
using Android.Security.Keystore;
using Java.Lang;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using KillerNotes.Screens;
using CipherMode = Javax.Crypto.CipherMode;
using Exception = System.Exception;

namespace KillerNotes.Phone
{
    /// <summary>
    /// Keeps the password of a database encrypted with a key that never leaves the phone's secure
    /// hardware. The hardware uses the key once for each fingerprint it has checked itself, and throws
    /// it away when another finger is registered on the phone.
    /// </summary>
    /// <param name="activity">The window that asks for the finger. To forget one, the app alone is enough.</param>
    internal sealed class Fingerprint(Context activity) : IFingerprint
    {
        private const string Store = "AndroidKeyStore", Way = "AES/GCM/NoPadding";
        private const int TagBits = 128;

        private readonly string _folder = Path.Combine(activity.NoBackupFilesDir!.AbsolutePath, "fingerprint");

        public bool IsReady
        {
            get
            {
                var manager = (BiometricManager?)activity.GetSystemService(Context.BiometricService);
                return (OperatingSystem.IsAndroidVersionAtLeast(30) ? manager?.CanAuthenticate((int)BiometricManagerAuthenticators.BiometricStrong) : manager?.CanAuthenticate()) == BiometricCode.Success;
            }
        }

        // A database can have any name, a key and a file cannot.
        private static string KeyOf(string name) => "database-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)));
        private string FileOf(string name) => Path.Combine(_folder, KeyOf(name));

        public bool Holds(string name) => File.Exists(FileOf(name));

        public void Forget(string name)
        {
            if (Holds(name)) File.Delete(FileOf(name));   // deleting throws when not even the folder is there
            Keys().DeleteEntry(KeyOf(name));
        }

        private static KeyStore Keys()
        {
            var keys = KeyStore.GetInstance(Store)!;
            keys.Load(null);
            return keys;
        }

        public async Task<bool> Keep(string name, string password, string title, string cancel)
        {
            Forget(name);
            try
            {
                var cipher = Cipher.GetInstance(Way)!;
                cipher.Init(CipherMode.EncryptMode, MakeKey(KeyOf(name)));
                if (await Ask(cipher, title, cancel) is not { } allowed) { Forget(name); return false; }
                byte[] plain = Encoding.UTF8.GetBytes(password), secret = allowed.DoFinal(plain)!, start = allowed.GetIV()!;
                CryptographicOperations.ZeroMemory(plain);
                Directory.CreateDirectory(_folder);
                await File.WriteAllBytesAsync(FileOf(name), [(byte)start.Length, .. start, .. secret]);
                return true;
            }
            catch
            {
                Forget(name);
                throw;
            }
        }

        public async Task<string?> Get(string name, string title, string cancel)
        {
            if (!Holds(name)) return null;
            try
            {
                byte[] kept = await File.ReadAllBytesAsync(FileOf(name));
                if (Keys().GetKey(KeyOf(name), null) is not { } key) { Forget(name); return null; }
                var cipher = Cipher.GetInstance(Way)!;
                cipher.Init(CipherMode.DecryptMode, key, new GCMParameterSpec(TagBits, kept, 1, kept[0]));
                if (await Ask(cipher, title, cancel) is not { } allowed) return null;
                byte[] plain = allowed.DoFinal(kept, 1 + kept[0], kept.Length - 1 - kept[0])!;
                string password = Encoding.UTF8.GetString(plain);
                CryptographicOperations.ZeroMemory(plain);
                return password;
            }
            catch (Exception ex) when (ex is KeyPermanentlyInvalidatedException or UnrecoverableKeyException or BadPaddingException or IndexOutOfRangeException)
            {
                // The fingerprints on the phone have changed, or the file is damaged.
                Forget(name);
                return null;
            }
            catch (Exception ex) when (ex is GeneralSecurityException or System.IO.IOException or ProviderException)
            {
                // Only not now. The password still works.
                Android.Util.Log.Error("KillerNotes", ex.ToString());
                return null;
            }
        }

        private static IKey MakeKey(string alias)
        {
            var how = new KeyGenParameterSpec.Builder(alias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
                .SetBlockModes(KeyProperties.BlockModeGcm)
                .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)
                .SetKeySize(256)
                .SetUserAuthenticationRequired(true)
                .SetInvalidatedByBiometricEnrollment(true);
            // Zero seconds: one fingerprint, one use. Before Android 11 that is what it does by itself.
            if (OperatingSystem.IsAndroidVersionAtLeast(30)) how.SetUserAuthenticationParameters(0, (int)KeyPropertiesAuthType.BiometricStrong);
            var maker = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, Store)!;
            maker.Init(how.Build());
            return maker.GenerateKey()!;
        }

        /// <summary>Android's own question for the finger. Returns the cipher it has let through, or null.</summary>
        private Task<Cipher?> Ask(Cipher cipher, string title, string cancel)
        {
            var done = new TaskCompletionSource<Cipher?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var ask = new BiometricPrompt.Builder(activity).SetTitle(title).SetNegativeButton(cancel, activity.MainExecutor!, new Pressed(() => done.TrySetResult(null)));
            ask.SetConfirmationRequired(false);
            if (OperatingSystem.IsAndroidVersionAtLeast(30)) ask.SetAllowedAuthenticators((int)BiometricManagerAuthenticators.BiometricStrong);
            ask.Build().Authenticate(new BiometricPrompt.CryptoObject(cipher), new CancellationSignal(), activity.MainExecutor!, new Answer(done));
            return done.Task;
        }

        private sealed class Pressed(Action pressed) : Java.Lang.Object, IDialogInterfaceOnClickListener
        {
            public void OnClick(IDialogInterface? dialog, int which) => pressed();
        }

        private sealed class Answer(TaskCompletionSource<Cipher?> done) : BiometricPrompt.AuthenticationCallback
        {
            public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult? result) => done.TrySetResult(result?.CryptoObject?.Cipher);

            // Also when the person goes back or leaves the app. A finger that is not known only counts as a try.
            public override void OnAuthenticationError(BiometricErrorCode errorCode, ICharSequence? errString) => done.TrySetResult(null);
        }
    }
}
