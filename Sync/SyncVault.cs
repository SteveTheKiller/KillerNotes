using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace KillerFamily.Sync
{
    /// <summary>
    /// The system has this device's keys and doesn't give them out right now, because a key ring is locked, for example, or
    /// somebody said no. They're still there, so this never means that sync is off.
    /// </summary>
    public sealed class SyncSecretsException : Exception
    {
        public SyncSecretsException(string message, Exception? inner = null) : base(message, inner) { }
    }

    /// <summary>What a system has to keep a secret for the person who's signed in. Both throw a <see cref="SyncSecretsException"/> if it can't.</summary>
    public interface ISyncSeal
    {
        /// <param name="what">Goes along, and has to be the same for opening it. So nobody can put one file in the place of another.</param>
        /// <returns>Null if this system has nothing for that.</returns>
        byte[]? Seal(byte[] secret, byte[] what);
        byte[] Open(byte[] bytes, byte[] what);
    }

    /// <summary>
    /// Secrets in files of their own. The folder belongs to this computer and never lies where the calendars or notepads are,
    /// because a copy or a backup of those isn't this device.
    /// </summary>
    public sealed class SyncVault : ISyncSecrets
    {
        private const byte Sealed = 1, Plain = 2;
        private readonly string _folder; private readonly ISyncSeal _seal; private readonly object _one = new object();

        public SyncVault(string folder, ISyncSeal seal) { _folder = folder; _seal = seal; }

        /// <summary>
        /// This system has nothing to keep secrets in, as on a Linux desktop without a key ring. Then only the file's own rights
        /// protect them, and the app says so. Known once something was loaded or saved.
        /// </summary>
        public bool OnlyRights { get; private set; }

        public byte[]? Load(string name)
        {
            lock (_one)
            {
                byte[] bytes;
                try { bytes = File.ReadAllBytes(At(name)); }
                catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
                byte how = bytes.Length > 1 ? bytes[0] : (byte)0; byte[] rest = bytes.Skip(1).ToArray();
                byte[] secret = how == Sealed ? _seal.Open(rest, What(name)) : how == Plain ? rest : throw new SyncSecretsException("A file with this device's keys is damaged.");
                OnlyRights = how == Plain; return secret;
            }
        }

        public void Save(string name, byte[]? secret)
        {
            lock (_one)
            {
                string to = At(name), half = to + ".new";
                if (secret == null) { try { File.Delete(to); File.Delete(half); } catch (DirectoryNotFoundException) { } return; }
                byte[]? closed = _seal.Seal(secret, What(name)); byte[] bytes = new[] { closed == null ? Plain : Sealed }.Concat(closed ?? secret).ToArray();
                // The key ring was there before, so it comes back. Until then nothing that was sealed is left lying open.
                if (closed == null && IsSealed(to)) throw new SyncSecretsException("The key ring isn't there right now.");
                Make(_folder);
                // The old one stays until the new one is on the disk whole, also if the power goes.
                File.Delete(half); using (var file = Create(half)) { file.Write(bytes, 0, bytes.Length); file.Flush(true); }
#if NET
                File.Move(half, to, true);
#else
                if (File.Exists(to)) File.Replace(half, to, null); else File.Move(half, to);
#endif
                OnlyRights = closed == null;
            }
        }

        private static bool IsSealed(string file)
        {
            try { using var from = File.OpenRead(file); return from.ReadByte() == Sealed; }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return false; }
        }
        private static byte[] What(string name) => SyncBytes.Utf8.GetBytes("killer-sync 1 secret " + name);
        private string At(string name) => name.Length > 0 && name.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9') ? Path.Combine(_folder, name + ".key") : throw new ArgumentException("A name is made of small letters and numbers.");

        // Nobody else on this computer may look into it. On Windows, the person's own folder takes care of that.
        private static void Make(string folder)
        {
#if NET
            if (!OperatingSystem.IsWindows()) { Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); return; }
#endif
            Directory.CreateDirectory(folder);
        }
        private static FileStream Create(string file)
        {
#if NET
            if (!OperatingSystem.IsWindows()) return new FileStream(file, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite });
#endif
            return new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        }
    }

    /// <summary>Windows' own protection for the person who's signed in (DPAPI). Another person or another computer can't open it.</summary>
    public sealed class SyncWindowsSeal : ISyncSeal
    {
        [StructLayout(LayoutKind.Sequential)] private struct Blob { internal int Length; internal IntPtr Bytes; }
        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool CryptProtectData(ref Blob from, string? about, ref Blob with, IntPtr reserved, IntPtr prompt, int flags, out Blob to);
        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool CryptUnprotectData(ref Blob from, IntPtr about, ref Blob with, IntPtr reserved, IntPtr prompt, int flags, out Blob to);
        [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr bytes);
        /// <summary>Nothing may come up on the screen for it.</summary>
        private const int NoWindow = 1;

        public byte[]? Seal(byte[] secret, byte[] what) => Do(secret, what, true);
        public byte[] Open(byte[] bytes, byte[] what) => Do(bytes, what, false);

        private static byte[] Do(byte[] bytes, byte[] what, bool seal)
        {
            GCHandle from = GCHandle.Alloc(bytes, GCHandleType.Pinned), with = GCHandle.Alloc(what, GCHandleType.Pinned);
            try
            {
                var given = new Blob { Length = bytes.Length, Bytes = from.AddrOfPinnedObject() }; var also = new Blob { Length = what.Length, Bytes = with.AddrOfPinnedObject() };
                if (!(seal ? CryptProtectData(ref given, null, ref also, IntPtr.Zero, IntPtr.Zero, NoWindow, out var got) : CryptUnprotectData(ref given, IntPtr.Zero, ref also, IntPtr.Zero, IntPtr.Zero, NoWindow, out got)))
                    throw new SyncSecretsException("Windows doesn't " + (seal ? "protect" : "give out") + " this device's keys.", new Win32Exception(Marshal.GetLastWin32Error()));
                try { var all = new byte[got.Length]; Marshal.Copy(got.Bytes, all, 0, all.Length); return all; }
                finally { Marshal.Copy(new byte[got.Length], 0, got.Bytes, got.Length); LocalFree(got.Bytes); }
            }
            finally { from.Free(); with.Free(); }
        }
    }

    /// <summary>A key that a key ring holds, under a number that says nothing.</summary>
    public sealed class SyncRingKey
    {
        /// <param name="number">16 bytes, which lie beside whatever is sealed with the key.</param>
        /// <param name="key">32 bytes.</param>
        public SyncRingKey(byte[] number, byte[] key) { Number = number; Key = key; }
        public byte[] Number { get; }
        internal byte[] Key { get; }
        internal const int Size = 16;
    }

    /// <summary>For a system that keeps a key for the app, such as the key ring of a Linux desktop.</summary>
    public sealed class SyncKeySeal : ISyncSeal
    {
        private readonly Func<byte[]?, SyncRingKey?> _find;
        /// <param name="find">
        /// The key with this number, or null if it isn't there. Without a number it's the one for new files, which is made if
        /// there's none, or null if this system has no key ring. One that's locked is a <see cref="SyncSecretsException"/>. It's
        /// asked every time, so it should remember what it found.
        /// </param>
        public SyncKeySeal(Func<byte[]?, SyncRingKey?> find) => _find = find;

        public byte[]? Seal(byte[] secret, byte[] what) => _find(null) is { } key ? SyncCrypto.Lock(For(key.Key), what, key.Number, secret) : null;
        public byte[] Open(byte[] bytes, byte[] what)
        {
            if (bytes.Length < SyncRingKey.Size) throw new SyncSecretsException("A file with this device's keys is damaged.");
            var key = _find(SyncBytes.Cut(bytes, 0, SyncRingKey.Size)) ?? throw new SyncSecretsException("The key ring doesn't have the key for this device's keys.");
            return SyncCrypto.Unlock(For(key.Key), what, SyncRingKey.Size, bytes) ?? throw new SyncSecretsException("A file with this device's keys is damaged.");
        }
        private static byte[] For(byte[] key) => SyncCrypto.Hkdf(key, Array.Empty<byte>(), SyncBytes.Utf8.GetBytes("killer-sync 1 secrets"), 64);
    }
}
