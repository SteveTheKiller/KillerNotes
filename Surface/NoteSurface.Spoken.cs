using System.Text;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using KillerNotes.Documents;

namespace KillerNotes.Surface
{
    // What a screen reader is told. The surface draws its letters itself, so nothing else would tell it.
    internal sealed partial class NoteSurface
    {
        /// <summary>The word for something in a line that is not text. Without it a screen reader passes over it.</summary>
        internal Func<NoteNode, string>? NameOf { get; set; }

        /// <summary>The note as text, with a line for each paragraph.</summary>
        internal string Spoken()
        {
            var text = new StringBuilder();
            for (int b = 0; b < Editor.Blocks.Count; b++)
            {
                if (b > 0) text.Append('\n');
                var block = Editor.Blocks[b];
                if (!block.IsParagraph) { Name(Editor.PictureAt(new(b, 0)) ?? block.Node); continue; }
                string line = NoteInlines.Text(block.Node);
                for (int i = 0; i < line.Length; i++)
                {
                    if (line[i] != NoteInlines.Object) text.Append(line[i]);
                    else if (Editor.PictureAt(new(b, i)) is { } picture) Name(picture);
                }
            }
            return text.ToString();

            void Name(NoteNode node) { if (NameOf?.Invoke(node) is { Length: > 0 } name) text.Append('[').Append(name).Append(']'); }
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer : ControlAutomationPeer, IValueProvider
        {
            private readonly NoteSurface _note;
            private NoteNode? _of;
            private string _text = "";

            internal Peer(NoteSurface note) : base(note)
            {
                _note = note;
                note.Editor.Changed += () =>
                {
                    if (ReferenceEquals(_of, _note.Editor.Note)) return;   // only the caret moved
                    string was = _text;
                    RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, was, Value);
                };
            }

            public string? Value
            {
                get
                {
                    if (!ReferenceEquals(_of, _note.Editor.Note)) (_of, _text) = (_note.Editor.Note, _note.Spoken());
                    return _text;
                }
            }

            public bool IsReadOnly => _note.IsReadOnly;

            // Plain text in place of the whole note would lose its pictures and formatting, so this does nothing.
            public void SetValue(string? value) { }

            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Edit;
        }
    }
}
