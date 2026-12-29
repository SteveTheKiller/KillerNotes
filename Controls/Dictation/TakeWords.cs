namespace KillerNotes.Controls.Dictation
{
    /// <summary>Which words belong to which take. The window's text box adds the words of one take after those of
    /// another, and a take can be cut after it was transcribed.</summary>
    internal sealed class TakeWords
    {
        private byte[]? _take;
        private string _heard = "";
        private bool _isBoxItsOwn;

        internal void Heard(byte[] take, string text, bool boxWasEmpty) => (_take, _heard, _isBoxItsOwn) = (take, text, boxWasEmpty);

        /// <summary>What the take says, with the corrections made in the box if nothing else is in there. Null for
        /// a take that wasn't transcribed.</summary>
        internal string? Of(byte[]? take, string box)
        {
            if (take == null || !ReferenceEquals(take, _take)) return null;
            string corrected = _isBoxItsOwn ? box.Trim() : "";
            return corrected.Length > 0 ? corrected : _heard;
        }
    }
}
