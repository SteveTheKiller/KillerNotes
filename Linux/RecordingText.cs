using KillerNotes.Documents;

namespace KillerNotes.Services;

/// <summary>A page or a Rich Text file can't play a recording, so an export leaves the chip's word and the recording's
/// length where it stood ("[Recording 0:12]"), the way Windows writes it (HtmlExport.AppendRecording), rather than the
/// picture of the chip a note stores.</summary>
internal static class RecordingText
{
    /// <param name="lengthOf">A recording's length in milliseconds from its payload's hash, or null when it isn't held.</param>
    /// <param name="label">The chip's word in the app's language.</param>
    internal static NoteNode Of(NoteNode node, Func<string, int?> lengthOf, string label)
    {
        if (node.Kind is NodeKind.BlockUIContainer or NodeKind.InlineUIContainer or NodeKind.Image
            && TextLook.PictureIn(node) is { } picture
            && Attachments.TryParseMarker(picture["ToolTip"], out var kind, out var hash) && kind == AttachmentKind.Recording)
        {
            var text = NoteNode.Run("[" + label + " " + DurationText.Format(lengthOf(hash) ?? 0) + "]");
            return node.Kind == NodeKind.BlockUIContainer ? NoteNode.Paragraph(text) : text;
        }
        if (node.Children.Count == 0) return node;
        var children = node.Children.Select(child => Of(child, lengthOf, label)).ToList();
        return children.SequenceEqual(node.Children) ? node : node.WithChildren(children);
    }
}
