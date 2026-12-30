using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.Sync
{
    /// <summary>
    /// What a folder has to remember on this device and can't trust the folder with, and what needs a key. A folder is open to
    /// anybody who can write to it, so the truth about this device's own files is in the app's store, and what lies there is signed.
    /// </summary>
    internal interface ISyncRecord
    {
        /// <summary>In one transaction of the app.</summary>
        Task<T> In<T>(Func<SyncPages, T> work, CancellationToken stop);
    }

    /// <summary>For one transaction.</summary>
    internal sealed class SyncPages
    {
        private readonly ISyncStore _store;
        private readonly SyncList _list;
        private readonly SyncKeys _keys;
        private readonly DeviceKeys _me;
        internal SyncPages(ISyncStore store, SyncList list, SyncKeys keys, DeviceKeys me) { _store = store; _list = list; _keys = keys; _me = me; Hash = SyncCrypto.Sha256(list.ToBytes()); }

        internal byte[]? Get(SyncWay way, string page) => _store.GetNote(NameOf(way, page));
        internal void Put(SyncWay way, string page, byte[]? value) => _store.PutNote(NameOf(way, page), value);
        private static string NameOf(SyncWay way, string page) => "loop:folder:" + (int)way + ":" + page;

        /// <summary>The newest device list that this device knows.</summary>
        internal int Number => _list.Number;
        internal byte[] Hash { get; }

        /// <summary>Signed by this device, and for the devices on the list only. Beside it stands which list that is.</summary>
        internal byte[] Seal(string page, string device, byte[] bytes)
        {
            byte[] inside = _keys.SealPage(page, device, bytes, _me); var claim = new MemoryStream(); claim.Number(Number); claim.Raw(Hash); claim.Raw(SyncCrypto.Sha256(inside));
            var to = new MemoryStream(); to.Bytes(_keys.SealClaim(page, device, claim.ToArray(), _me)); to.Raw(inside); return to.ToArray();
        }
        /// <param name="device">Whose folder it lies in. Nobody else can have signed it.</param>
        /// <param name="last">What came out the last time. Most of the time nothing has changed since, and checking signatures takes a while.</param>
        /// <param name="list">What that device says about its device list. Checked, and also there if the rest can't be read, because its key isn't here yet. Null if nothing of it is right.</param>
        /// <returns>Whether the page can be read too.</returns>
        internal bool Open(string page, string device, byte[] sealedPage, ref Opened? last, out Claim? list, out byte[] bytes)
        {
            if (last == null || SyncBytes.Compare(last.List, Hash) != 0 || SyncBytes.Compare(last.Sealed, sealedPage) != 0) last = Open(page, device, sealedPage);
            list = last.Says == null ? null : Judge(last.Number, last.Says); bytes = last.Page ?? Array.Empty<byte>(); return last.Page != null;
        }
        internal sealed class Opened
        {
            internal Opened(byte[] list, byte[] sealedPage) { List = list; Sealed = sealedPage; }
            /// <summary>This device's list then, which says whose signature counts, and what was opened.</summary>
            internal readonly byte[] List, Sealed; internal long Number; internal byte[]? Says, Page;
        }
        private Claim Judge(long number, byte[] hash)
        {
            // One on a side that doesn't count here is nothing to wait for. An older one that this device has never had means that there are two sides.
            bool? lost = SyncBook.IsLost(_store, hash); byte[]? had = number == Number ? Hash : number < Number ? SyncBook.HashOf(_store, (int)number) : null;
            return new Claim(lost == null && number > Number && !SyncBook.IsEarly(_store, hash),lost == null && had != null && SyncBytes.Compare(hash, had) != 0, lost == true);
        }
        private Opened Open(string page, string device, byte[] sealedPage)
        {
            var opened = new Opened(Hash, sealedPage); byte[] read = Array.Empty<byte>(); DevicePublic? Who(SyncId d) => d.Equals(_me.Id) ? _me.Public : _list.Find(d);
            try
            {
                var from = new SyncReader(sealedPage); byte[] claim = from.Bytes(), inside = from.Raw(from.Left);
                if (_keys.OpenClaim(page, device, claim, Who, b => { read = b; return true; }, out var author) != SyncRefusal.None || FolderOf(author) != device) return opened;
                var says = new SyncReader(read); long number = says.Number(); byte[] hash = says.Raw(32), of = says.Raw(32); if (SyncBytes.Compare(of, SyncCrypto.Sha256(inside)) != 0) return opened;
                opened.Number = number; opened.Says = hash;
                if (_keys.OpenPage(page, device, inside, Who, b => { read = b; return true; }, out author) == SyncRefusal.None && FolderOf(author) == device) opened.Page = read;
            }
            catch (SyncFormatException) { }
            return opened;
        }
        internal sealed class Claim
        {
            internal Claim(bool isNewer, bool isAnother, bool isRefused) { IsNewer = isNewer; IsAnother = isAnother; IsRefused = isRefused; }
            /// <summary>A list that isn't here yet, or another one with the same number.</summary>
            internal bool IsNewer { get; } internal bool IsAnother { get; }
            /// <summary>One that a person here has decided against. What that device sends under its newest key can't be read here.</summary>
            internal bool IsRefused { get; }
        }

        /// <summary>Null for one that isn't known. Its step may still be on the way.</summary>
        internal bool? Belongs(string device) =>
            _members.Contains(device) ? true : _removed.Contains(device) ? false : (bool?)null;
        private HashSet<string> _members => _on ??= new HashSet<string>(_list.Members.Select(m => FolderOf(m.Id)), StringComparer.Ordinal);
        private HashSet<string> _removed => _off ??= new HashSet<string>(_list.Removed.Select(m => FolderOf(m.Id)), StringComparer.Ordinal);
        private HashSet<string>? _on, _off;
        private string FolderOf(SyncId device) => SyncFolder.Short(_keys.NumberOfDevice(device));
    }

    /// <summary>For a store that nobody has to wait for.</summary>
    internal sealed class SyncRecordOf : ISyncRecord
    {
        private readonly Func<SyncPages> _pages;
        internal SyncRecordOf(ISyncStore store, Func<SyncBook> book, DeviceKeys me) => _pages = () => new SyncPages(store, book().List, book().Keys, me);
        public Task<T> In<T>(Func<SyncPages, T> work, CancellationToken stop) => Task.FromResult(work(_pages()));
    }
}
