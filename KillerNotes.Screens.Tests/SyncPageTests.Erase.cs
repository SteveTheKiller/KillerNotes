using System.Reflection;
using System.Text;
using System.Text.Json;
using Avalonia.Threading;
using KillerFamily.Sync;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    // The PC takes the phone out of sync, as somebody does who has lost it. Then nothing of the notepad may be left on the phone,
    // whatever the phone was doing just then. And nothing else may ever erase it.
    public sealed partial class SyncPageTests
    {
        private const string Deleted = "This notepad was deleted here.";
        private string Shared => Path.Combine(Folder, "cache", "shared");
        private string Database => Path.Combine(Folder, "notes.db");

        /// <summary>The files in which this text is, or which have it in their name.</summary>
        private string[] Left(string text)
        {
            return [.. Directory.GetFiles(Folder, "*", SearchOption.AllDirectories).Where(f => Path.GetFileName(f).Contains(text, StringComparison.Ordinal) || Bytes(f).AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)) >= 0)];
            static byte[] Bytes(string path)
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                byte[] all = new byte[file.Length];
                file.ReadExactly(all);
                return all;
            }
        }

        private void NothingIsLeft()
        {
            Assert.Empty(Left("Rack"));
            Assert.False(File.Exists(Database));
            Assert.False(Directory.Exists(Path.Combine(Folder, "sync-backups")));
            Assert.False(Directory.Exists(Shared));
        }

        /// <summary>The phone and the PC are in sync, and the phone has a backup of sync's own and a copy that went to another app.</summary>
        private async Task Synced(Phone phone, SecondDevice second)
        {
            await TurnOn(phone);
            await LetIn(phone, second);
            await SaveCode(phone);
            await Settled(phone, second);
            SyncBackup.Make(NoteStore.CaptureBackupSource() ?? throw new InvalidOperationException("No database is open."), "notes.db", DateTime.Now);
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Shared).FullName, "note.txt"), "Rack");
        }

        private static async Task Remove(SecondDevice second)
        {
            second.Desk.Remove(second.Desk.Status!.Devices.Single(d => !d.IsMe));
            await second.Desk.Remove();
        }

        // The page about sync says the same, and it can still be open while the phone is at it.
        private static Task IsTold(Phone phone) => phone.Until(() => phone.App.Front is Dialog && phone.Texts().Any(t => t.StartsWith(Pc + " removed this device from sync on ", StringComparison.Ordinal) && t.EndsWith(Deleted, StringComparison.Ordinal)), BySelf);

        [Fact]
        public Task APhoneThatIsTakenOutDeletesItsCopy()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                await Synced(phone, second);
                Assert.True(Left("Rack").Length >= 3);
                await Remove(second);
                await IsTold(phone);
                phone.Picture("sync-erased");
                NothingIsLeft();
                Assert.Equal(["Rack: one"], second.Notes);   // the PC keeps everything
                phone.Tap("OK");
                Assert.IsType<WelcomePage>(phone.App.Front);
                Assert.Empty(Left(Pc));
                Assert.False(NoteStore.IsOpen);
            });
        }

        /// <summary>The phone can't read who was removed before it has the password. Until then nobody else can read anything there either.</summary>
        [Fact]
        public Task ALockedCopyGoesWhenItIsUnlocked()
        {
            Add("Rack", "one");
            NoteStore.SetPassword("kitchen sink");
            return Run(async (phone, second) =>
            {
                Assert.Null(await phone.App.Unlock("kitchen sink"));
                await phone.Until(() => phone.App.Sync.Host is { IsOpen: true, IsOff: true }, BySelf);
                await Synced(phone, second);
                phone.App.Lock();
                Assert.IsType<UnlockPage>(phone.App.Front);
                await Remove(second);
                await Task.Delay(1000);
                phone.Settle();
                Assert.IsType<UnlockPage>(phone.App.Front);
                Assert.True(File.Exists(Database));
                Assert.False(File.Exists(Path.Combine(Folder, "removed.json")));
                phone.Host.Finger = new TestFinger { Kept = { ["notes.db"] = "kitchen sink", ["other.db"] = "another" } };   // not before, or it unlocks by itself
                Assert.Null(await phone.App.Unlock("kitchen sink"));
                await IsTold(phone);
                NothingIsLeft();
                Assert.Equal(["other.db"], phone.Host.Finger.Kept.Keys);
            });
        }

        [Fact]
        public Task NothingGoesInTheMiddleOfSomethingElse()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                await Synced(phone, second);
                using var ends = new ManualResetEventSlim();
                var work = phone.App.Work(() => ends.Wait(), () => { }, _ => { });
                await Remove(second);
                await Task.Delay(1000);
                phone.Settle();
                Assert.True(NoteStore.IsOpen);   // something still uses it
                ends.Set();
                await work;
                await IsTold(phone);
                NothingIsLeft();
            });
        }

        /// <summary>The phone can end the app at any moment, and the next start goes on. Another database was never in sync, and stays.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task TheNextStartGoesOnWithDeleting(bool isHalf)
        {
            Add("Rack", "one");
            SyncBackup.Make(NoteStore.CaptureBackupSource() ?? throw new InvalidOperationException("No database is open."), "notes.db", DateTime.Now);
            NoteStore.Close();
            if (isHalf) File.Delete(Database);
            File.Copy(Sample(), Path.Combine(Folder, "work.db"));
            File.WriteAllText(Path.Combine(Folder, "removed.json"), JsonSerializer.Serialize(new RemovedDatabase("notes.db", Pc, new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc))));
            await Phone.Run(Folder, async phone =>
            {
                await IsTold(phone);
                NothingIsLeft();
                phone.Tap("OK");
                Assert.Equal("work.db", NoteStore.ActiveDbFile);
                Assert.Equal(["Meeting: at nine"], Everything());
                Assert.Empty(phone.Host.Problems);
            });
            await Phone.Run(Folder, async phone =>
            {
                await phone.Until(() => NoteStore.IsOpen);
                Assert.False(phone.Shows(Deleted));   // somebody has read it
            });
        }

        /// <summary>A database with one note, from another folder.</summary>
        private string Sample()
        {
            string from = Directory.CreateDirectory(Path.Combine(Folder, "cache", "sample")).FullName;
            NoteStore.DbDirOverride = from;
            NoteStore.Open();
            Add("Meeting", "at nine");
            string path = NoteStore.DbPath;
            NoteStore.Close();
            NoteStore.DbDirOverride = Folder;
            return path;
        }

        /// <summary>Anybody who gets hold of the server could give these answers.</summary>
        [Fact]
        public Task WhatAServerSaysDeletesNothing()
        {
            Add("Rack", "one");
            return Run(async (phone, second) =>
            {
                SyncProblem? refuses = null;
                second.Around = Refusing.Around(() => refuses);
                await Synced(phone, second);
                foreach (var (problem, state) in new[] { (SyncProblem.LockedOut, SyncState.LockedOut), (SyncProblem.Gone, SyncState.Gone), (SyncProblem.Damaged, SyncState.Damaged) })
                {
                    refuses = problem;
                    phone.App.Sync.Hurry();
                    await phone.Until(() => phone.App.Sync.Loop?.Status is { Ways: [var way] } && way.State == state, BySelf);
                    Assert.Equal(["Rack: one"], Everything());
                    Assert.False(File.Exists(Path.Combine(Folder, "removed.json")));
                }
                refuses = null;
                phone.App.Sync.Hurry();
                await phone.Until(() => phone.App.Sync.Loop?.Status is { Ways: [{ State: SyncState.UpToDate }] }, BySelf);
                Assert.Equal(["Rack: one"], Everything());
            });
        }

        /// <summary>A way that can answer everything with a problem.</summary>
        public class Refusing : DispatchProxy
        {
            private ISyncPlace _place = null!;
            private Func<SyncProblem?> _why = null!;

            internal static Func<ISyncPlace, ISyncPlace> Around(Func<SyncProblem?> why) => place =>
            {
                var one = Create<ISyncPlace, Refusing>();
                (((Refusing)one)._place, ((Refusing)one)._why) = (place, why);
                return one;
            };

            protected override object? Invoke(MethodInfo? call, object?[]? with) =>
                call!.ReturnType.IsAssignableTo(typeof(Task)) && _why() is { } problem ? throw new SyncPlaceException(problem) : call.Invoke(_place, with);
        }
    }
}
