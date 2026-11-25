using KillerNotes.Features.Security;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// Changing or removing the password, and the backup re-key that follows, first asks for the
    /// password in use, so someone at an unlocked session cannot strip the encryption.
    /// </summary>
    [Collection(NoteStoreCollection.Name)]
    public sealed class CurrentPasswordGateTests
    {
        [Fact]
        public void TheRightPasswordPasses()
        {
            using var store = new TempStore("correct horse");
            Assert.True(SecurityController.CurrentPasswordConfirmed(() => "correct horse"));
        }

        [Fact]
        public void AWrongPasswordIsRefused()
        {
            using var store = new TempStore("correct horse");
            Assert.False(SecurityController.CurrentPasswordConfirmed(() => "Correct horse"));
        }

        [Fact]
        public void ACancelledPromptIsRefused()
        {
            using var store = new TempStore("correct horse");
            Assert.False(SecurityController.CurrentPasswordConfirmed(() => null));
        }

        [Fact]
        public void AnUnencryptedStoreAsksNothing()
        {
            using var store = new TempStore();
            bool asked = false;
            Assert.True(SecurityController.CurrentPasswordConfirmed(() => { asked = true; return null; }));
            Assert.False(asked);
        }
    }
}
