using System.Windows;
using System.Windows.Input;

namespace KillerNotes.Services
{
    /// <summary>
    /// Left and Right for a handler that moves something across the layout, such as the sidebar to a
    /// side. In a right-to-left interface the layout is mirrored, so the arrow that points left on
    /// screen means what Right means in code. WPF's own keyboard navigation and the editor's caret do
    /// the same swap; a handler of our own has to ask for it. Keys named by time (back and forward)
    /// keep their meaning and do not come through here.
    /// </summary>
    internal static class MirroredKeys
    {
        internal static Key Logical(Key key, FlowDirection flow) =>
            flow != FlowDirection.RightToLeft ? key : key switch
            {
                Key.Left => Key.Right,
                Key.Right => Key.Left,
                _ => key,
            };
    }
}
