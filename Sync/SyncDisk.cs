using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.Sync
{
    /// <summary>A file or folder in a list.</summary>
    public readonly struct SyncListed
    {
        public SyncListed(string name, long length, bool isFolder) { Name = name; Length = length; IsFolder = isFolder; }
        public string Name { get; }
        public long Length { get; }
        public bool IsFolder { get; }
    }

    /// <summary>
    /// The few things <see cref="SyncFolder"/> does with files, so that a folder on a disk, one that Android's own window gave the app,
    /// and Google Drive can all hold the same files. Paths are relative, with a / between the names.
    ///
    /// What can't be done is a <see cref="SyncPlaceException"/>. A folder that isn't there as a whole is Unreachable and never empty.
    /// </summary>
    public interface ISyncFiles
    {
        /// <summary>Nothing if this folder doesn't exist inside the whole one.</summary>
        Task<IReadOnlyList<SyncListed>> List(string folder, CancellationToken stop);
        /// <summary>Null if there's no such file, and nothing in it if it's longer than <paramref name="most"/>. Somebody else may have put it there.</summary>
        Task<byte[]?> Read(string file, int most, CancellationToken stop);
        /// <summary>All of it is there afterwards, or nothing of it. Makes the folders it needs, but never the whole one.</summary>
        Task Write(string file, byte[] bytes, CancellationToken stop);
        /// <summary>Does nothing if it's gone already.</summary>
        Task Delete(string file, CancellationToken stop);
    }

    /// <summary>A folder on a disk, a NAS or a stick, also one that Syncthing, OneDrive or another program keeps the same on several computers.</summary>
    public sealed class SyncDisk : ISyncFiles
    {
        /// <summary>What a file is called until it's complete.</summary>
        internal const string Unfinished = "t";
        private readonly string _root;

        public SyncDisk(string folder) => _root = Path.GetFullPath(folder ?? throw new ArgumentNullException(nameof(folder)));

        /// <summary>Whether a file lies in this folder, at any depth. A sync program would carry it to the other devices while it's open.</summary>
        internal static bool Holds(string folder, string file)
        {
            string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return Path.GetFullPath(file).StartsWith(root, Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }

        public Task<IReadOnlyList<SyncListed>> List(string folder, CancellationToken stop) => Do<IReadOnlyList<SyncListed>>(() =>
        {
            var at = new DirectoryInfo(At(folder)); if (LeadsOut(at.FullName)) return Array.Empty<SyncListed>();
            if (!at.Exists) { IsMissing(() => Directory.Exists(at.FullName)); return Array.Empty<SyncListed>(); }
            return at.EnumerateFileSystemInfos().Where(f => !IsLink(f)).Select(f => f is FileInfo file ? new SyncListed(f.Name, file.Length, false) : new SyncListed(f.Name, 0, true)).ToArray();
        }, stop);

        public Task<byte[]?> Read(string file, int most, CancellationToken stop) => Do<byte[]?>(() =>
        {
            try
            {
                // A pipe or a device on Linux has no length, and nobody would ever get to the end of it. So neither is opened.
                string at = At(file); if (LeadsOut(at) || new FileInfo(at).Length is var length && (length <= 0 || length > most)) return Array.Empty<byte>();
                // Without getting in the way of a program that's just putting it there.
                using var stream = new FileStream(at, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var to = new MemoryStream((int)length); byte[] some = new byte[81920];
                for (int read; (read = stream.Read(some, 0, some.Length)) > 0; to.Write(some, 0, read))
                {
                    stop.ThrowIfCancellationRequested();
                    if (to.Length + read > most) return Array.Empty<byte>();   // it has grown since
                }
                return to.ToArray();
            }
            catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException) { IsMissing(() => File.Exists(At(file))); return null; }
        }, stop);

        // Everybody with access to the folder can put a link in it, and a sync program carries it to the other devices. What it leads to is
        // the person's own, so nothing goes through one. Only the chosen folder itself can be a link.
        private bool LeadsOut(string at)
        {
            for (string? one = at; one != null && one.Length > _root.Length; one = Path.GetDirectoryName(one)) if (IsLink(new FileInfo(one))) return true;
            return false;
        }
        // OneDrive's files have the same mark on Windows as a link has, and only the kind of it tells them apart.
        private static bool IsLink(FileSystemInfo at)
        {
            if ((at.Attributes & FileAttributes.ReparsePoint) == 0) return false;
#if NET
            return at.LinkTarget != null;
#else
            IntPtr found = FindFirstFileW(at.FullName, out var data); if (found == new IntPtr(-1)) return false;
            FindClose(found); return data.Kind is 0xA000000C or 0xA0000003;   // a symbolic link and a junction
#endif
        }
#if !NET
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
        private struct Found
        {
            public uint Attributes; public long Made, Used, Changed; public uint LengthHigh, LengthLow, Kind, Reserved;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Short;
        }
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern IntPtr FindFirstFileW(string path, out Found data);
        [DllImport("kernel32.dll")] private static extern bool FindClose(IntPtr found);
#endif

        public Task Write(string file, byte[] bytes, CancellationToken stop) => Do(() =>
        {
            string to = At(file), folder = Path.GetDirectoryName(to) ?? _root, half = Path.Combine(folder, Unfinished + Guid.NewGuid().ToString("N"));
            if (LeadsOut(to)) throw new IOException("A link that leads out of the folder.");
            Make(folder);
            try
            {
                using (var stream = new FileStream(half, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(to)) Swap(half, to); else File.Move(half, to);
            }
            catch
            {
                try { File.Delete(half); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }   // the folder is gone too, and the next one tidies up
                throw;
            }
            return true;
        }, stop);

        // One after the other inside the whole one. .NET makes the whole path. If somebody pulls the stick out right now, an empty folder
        // would then be in its place on the computer, and everything would go there from then on.
        private void Make(string folder)
        {
            if (folder.Length <= _root.Length || Directory.Exists(folder)) return;
            Make(Path.GetDirectoryName(folder) ?? _root);
            bool linux = Path.DirectorySeparatorChar == '/';
            if (linux ? mkdir(folder, 511) == 0 : CreateDirectoryW(folder.Length < 248 || folder.StartsWith(@"\\", StringComparison.Ordinal) ? folder : @"\\?\" + folder, IntPtr.Zero)) return;
            int code = Marshal.GetLastWin32Error();
            if (!Directory.Exists(folder)) throw new IOException("The folder can't be made.", linux ? code : unchecked((int)0x80070000) | code);
        }
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern bool CreateDirectoryW(string path, IntPtr security);
        [DllImport("libc", SetLastError = true)] private static extern int mkdir([MarshalAs(UnmanagedType.LPUTF8Str)] string path, uint rights);

        // Not every network folder can swap two files.
        private static void Swap(string half, string to)
        {
            try { File.Replace(half, to, null); }
            catch (Exception ex) when (ex is IOException || ex is PlatformNotSupportedException || ex is UnauthorizedAccessException)
            {
                if (!File.Exists(half)) throw;
                File.Delete(to);
                File.Move(half, to);
            }
        }

        public Task Delete(string file, CancellationToken stop) => Do(() =>
        {
            string at = At(file); if (!LeadsOut(at)) try { File.Delete(at); } catch (DirectoryNotFoundException) { }
            return true;
        }, stop);

        // Names can come from a file that somebody else has written. Whatever they say, nothing outside the folder is ever touched, so only
        // plain names count. Windows leaves out a period or a space at the end, and ".. " would be the folder above.
        private string At(string path)
        {
            if (path.Length == 0) return _root;
            string[] names = path.Split('/');
            if (names.Any(n => n.Length == 0 || n == "." || n == ".." || n.IndexOfAny(NotInNames) >= 0 || Path.DirectorySeparatorChar == '\\' && (n[n.Length - 1] is '.' or ' '))) throw new IOException("A name that leads out of the folder.");
            return names.Aggregate(_root, Path.Combine);
        }
        private static readonly char[] NotInNames = Path.GetInvalidFileNameChars();

        private void IsThere() { if (!Directory.Exists(_root)) throw new SyncPlaceException(SyncProblem.Unreachable); }
        // After something wasn't found. All of it can have gone in between, and it can be back already. So it's looked for once more,
        // or a stick that was away for a moment would look like one that somebody has emptied.
        private void IsMissing(Func<bool> isThereNow)
        {
            IsThere();
            if (isThereNow()) throw new SyncPlaceException(SyncProblem.Unreachable);
            IsThere();
        }

        // Away from the window, because a NAS that sleeps can take many seconds.
        private Task<T> Do<T>(Func<T> what, CancellationToken stop) => Task.Run(() =>
        {
            IsThere();
            try { return what(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException) { throw new SyncPlaceException(IsFull(ex) ? SyncProblem.Full : SyncProblem.Unreachable, ex); }
        }, stop);

        /// <summary>Windows' two errors for a full disk and its one for a used-up share, and Linux' for a disk and for a person's limit.</summary>
        internal static bool IsFull(Exception ex) => ex is IOException && (ex.HResult == unchecked((int)0x80070070) || ex.HResult == unchecked((int)0x80070027) || ex.HResult == unchecked((int)0x8007050F)
            || Path.DirectorySeparatorChar == '/' && (ex.HResult == 28 || ex.HResult == 122));
    }
}
