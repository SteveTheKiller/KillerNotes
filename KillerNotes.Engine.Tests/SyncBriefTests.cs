using System.Globalization;
using KillerFamily.Sync;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>What the small sign beside the notepad's name says. The key stands for the text here, with what goes into it behind it.</summary>
    public sealed class SyncBriefTests
    {
        private static readonly DateTime Now = new(2026, 12, 24, 17, 5, 0, DateTimeKind.Utc);

        private static string Text(string key) => key switch
        {
            "Str_Sync_OfflineWaits" or "Str_Sync_CodeWaits" => key + " {0}",
            "Str_Sync_Space" or "Str_Sync_Vanished" => key + " {0} {1}",
            "Str_Sync_SpaceGrows" => key + " {0} {1} {2}",
            _ => key,
        };

        private static SyncStatus Status(SyncState state, int toSend = 0) =>
            new([new SyncWayStatus(SyncWay.Server, state, Now, 0)], toSend, 0, [], null, []);
        private static SyncBrief Brief(SyncStatus? status, bool online = true) => SyncBrief.Of(SyncSentences.About(status, false, online, Now), Text);

        [Fact]
        public void NoSyncNoSign()
        {
            Assert.Null(SyncBrief.Of((NoteSync?)null, Text));
            Assert.Null(SyncBrief.Locked(null, Text));
        }

        [Fact]
        public void ItSaysTheOneSentenceAndNotTheWholePage()
        {
            Assert.Equal(new SyncBrief("Str_Sync_UpToDate", SyncTone.Fine), Brief(Status(SyncState.UpToDate)));
            Assert.Equal(new SyncBrief("Str_Sync_OfflineWaits 3", SyncTone.Waits), Brief(Status(SyncState.Unreachable, toSend: 3), online: false));
            Assert.Equal(new SyncBrief("Str_Sync_Gone", SyncTone.Asks), Brief(Status(SyncState.Gone)));
        }

        /// <summary>A pass comes after every save. The sign would blink all day.</summary>
        [Fact]
        public void APassIsNothingToLookAt()
        {
            Assert.Equal(new SyncBrief("Str_Sync_Working", SyncTone.Fine), Brief(Status(SyncState.Working, toSend: 1)));
        }

        [Fact]
        public void WhatSomebodyHasToDoIsBehindIt()
        {
            var status = Status(SyncState.UpToDate);
            status.Code = SyncCodeState.NotSaved;
            Assert.Equal(new SyncBrief("Str_Sync_UpToDate\nStr_Sync_CodeNotSaved", SyncTone.Asks), Brief(status));
        }

        [Fact]
        public void DatesAndSizesAreInTheAppsLanguage()
        {
            var before = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                var status = Status(SyncState.UpToDate);
                (status.Code, status.CodeChanges, status.Space, status.SpaceGrows) = (SyncCodeState.NewOneWaits, new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc), (1_500_000, 100_000_000), 2_000_000_000);
                var says = SyncSentences.About(status, false, true, Now);
                Assert.Equal("Str_Sync_UpToDate\nStr_Sync_CodeWaits 27.12.2026", SyncBrief.Of(says, Text).Text);
                Assert.Equal("Str_Sync_SpaceGrows 1,5 MB 100 MB 2 GB", says.More.Single(l => l.Key == "Str_Sync_SpaceGrows").Say(SyncBrief.Writer(Text)));
            }
            finally { CultureInfo.CurrentCulture = before; }
        }
    }
}
