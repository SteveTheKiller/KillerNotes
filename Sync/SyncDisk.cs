using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        /// <summary>Null if there's no such file.</summary>
        Task<byte[]?> Read(string file, CancellationToken stop);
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

        public Task<IReadOnlyList<SyncListed>> List(string folder, CancellationToken stop) => Do<IReadOnlyList<SyncListed>>(() =>
        {
            var at = new DirectoryInfo(At(folder));
            return !at.Exists ? Array.Empty<SyncListed>()
                : at.EnumerateFileSystemInfos().Select(f => f is FileInfo file ? new SyncListed(f.Name, file.Length, false) : new SyncListed(f.Name, 0, true)).ToArray();
        }, stop);

        public Task<byte[]?> Read(string file, CancellationToken stop) => Do<byte[]?>(() =>
        {
            try
            {
                // Without getting in the way of a program that's just putting it there.
                using var stream = new FileStream(At(file), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var to = new MemoryStream(); stream.CopyTo(to);
                return to.ToArray();
            }
            catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException) { return null; }
        }, stop);

        public Task Write(string file, byte[] bytes, CancellationToken stop) => Do(() =>
        {
            string to = At(file), folder = Path.GetDirectoryName(to) ?? _root, half = Path.Combine(folder, Unfinished + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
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
            try { File.Delete(At(file)); } catch (DirectoryNotFoundException) { }
            return true;
        }, stop);

        private string At(string path) => path.Length == 0 ? _root : Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));

        // Away from the window, because a NAS that sleeps can take many seconds.
        private Task<T> Do<T>(Func<T> what, CancellationToken stop) => Task.Run(() =>
        {
            if (!Directory.Exists(_root)) throw new SyncPlaceException(SyncProblem.Unreachable);
            try { return what(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException) { throw new SyncPlaceException(IsFull(ex) ? SyncProblem.Full : SyncProblem.Unreachable, ex); }
        }, stop);

        /// <summary>Windows' two errors for a full disk and its one for a used-up share, and Linux' for a disk and for a person's limit.</summary>
        internal static bool IsFull(Exception ex) => ex is IOException && (ex.HResult == unchecked((int)0x80070070) || ex.HResult == unchecked((int)0x80070027) || ex.HResult == unchecked((int)0x8007050F)
            || Path.DirectorySeparatorChar == '/' && (ex.HResult == 28 || ex.HResult == 122));
    }
}
