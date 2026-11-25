using System.IO;
using System.Windows;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// Text copied out of an encrypted notepad stays out of Windows clipboard history and the cloud
    /// clipboard, and locking clears the clipboard while it still holds this app's copy.
    /// </summary>
    [Collection(NoteStoreCollection.Name)]
    public sealed class ClipboardPrivacyTests
    {
        [Fact]
        public void AnEncryptedNotepadsCopyIsKeptOutOfHistory() => Sta.Run(() =>
        {
            using var store = new TempStore("key");
            var data = new DataObject(DataFormats.UnicodeText, "secret");
            ClipboardPrivacy.Mark(data);

            Assert.True(data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing"));
            Assert.Equal(new byte[4], Bytes(data, "CanIncludeInClipboardHistory"));
            Assert.Equal(new byte[4], Bytes(data, "CanUploadToCloudClipboard"));
            Assert.True(ClipboardPrivacy.Owns(data));
        });

        [Fact]
        public void AnOpenNotepadsCopyStillReachesHistory() => Sta.Run(() =>
        {
            using var store = new TempStore();
            var data = new DataObject(DataFormats.UnicodeText, "grocery list");
            ClipboardPrivacy.Mark(data);

            Assert.False(data.GetDataPresent("CanIncludeInClipboardHistory"));
            Assert.False(data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing"));
            Assert.True(ClipboardPrivacy.Owns(data));
        });

        [Fact]
        public void SomeoneElsesCopyIsNotOurs() => Sta.Run(() =>
        {
            Assert.False(ClipboardPrivacy.Owns(new DataObject(DataFormats.UnicodeText, "from Word")));
            Assert.False(ClipboardPrivacy.Owns(null));
        });

        private static byte[] Bytes(IDataObject data, string format)
        {
            var stream = Assert.IsAssignableFrom<Stream>(data.GetData(format));
            var ms = new MemoryStream();
            stream.CopyTo(ms);
            return ms.ToArray();
        }
    }
}
