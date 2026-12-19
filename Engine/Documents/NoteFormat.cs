namespace KillerNotes.Documents
{
    /// <summary>Character formatting: what a run shows once the elements around it are counted, and
    /// changing it. Values are spelled as XAML spells them ("Bold", "#FFDD504B", "13").</summary>
    internal static class NoteFormat
    {
        internal const string Decorations = "TextDecorations";

        /// <summary>What an element sets itself, including the elements that are nothing but a format.</summary>
        internal static string? Own(NoteNode node, string property) => node[property] ?? (node.Kind, property) switch
        {
            (NodeKind.Bold, "FontWeight") => "Bold",
            (NodeKind.Italic, "FontStyle") => "Italic",
            (NodeKind.Underline, Decorations) => "Underline",
            _ => null,
        };

        /// <summary>Background and the two below belong to the element that sets them; the rest pass
        /// down to what is inside.</summary>
        internal static bool Inherits(string property) => property is not ("Background" or "BaselineAlignment" or Decorations);

        // ---- Decorations, which a run can have several of ----

        internal static List<string> DecorationsOf(NoteNode node)
        {
            if (Own(node, Decorations) is { } plain)
                return [.. plain.Split(',').Select(d => d.Trim()).Where(d => d.Length > 0 && d != "None")];
            return node.Property(Decorations) is { } raw
                ? [.. raw.Element.Descendants().Where(e => e.Name.LocalName == "TextDecoration").Select(e => (string?)e.Attribute("Location") ?? "Underline")]
                : [];
        }

        private static NoteNode WithDecorations(NoteNode run, IEnumerable<string> decorations)
        {
            string all = string.Join(", ", decorations.Distinct());
            return run.With(Decorations, all.Length == 0 ? null : all);
        }

        // ---- Changing a row of inlines ----

        /// <summary>Sets a property on every run, or clears it with null. A value the run would show
        /// anyway is not stored on it.</summary>
        internal static List<NoteNode> Set(IReadOnlyList<NoteNode> nodes, string property, string? value, string? around) =>
            [.. nodes.Select(node =>
            {
                if (node.Kind == NodeKind.Run)
                    return node.With(property, Inherits(property) && value == (around ?? Plain(property)) ? null : value);
                if (!NoteInlines.IsSpan(node.Kind)) return node;
                // With nothing to set, what a span sets has to go as well.
                var span = value == null ? Cleared(node, property) : node;
                return span.WithChildren(Set(node.Children, property, value, Own(span, property) ?? around));
            })];

        /// <summary>What text shows when nothing sets the property, for those that XAML has a word for.</summary>
        internal static string? Plain(string property) => property is "FontWeight" or "FontStyle" ? "Normal" : null;

        private static NoteNode Cleared(NoteNode span, string property) =>
            (span.Kind, property) is (NodeKind.Bold, "FontWeight") or (NodeKind.Italic, "FontStyle")
                ? span.WithKind(NodeKind.Span).With(property, null) : span.With(property, null);

        /// <summary>Adds or removes one decoration and leaves the others, so underlining text that is
        /// struck through keeps the strike. A span draws its own across everything inside, so those
        /// move onto the runs first. A link keeps its underline.</summary>
        internal static List<NoteNode> SetDecoration(IReadOnlyList<NoteNode> nodes, string decoration, bool on, IReadOnlyList<string>? around = null) =>
            [.. nodes.Select(node =>
            {
                if (node.Kind == NodeKind.Run)
                {
                    var all = (around ?? []).Concat(DecorationsOf(node)).Where(d => d != decoration);
                    return WithDecorations(node, on ? all.Concat([decoration]) : all);
                }
                if (!NoteInlines.IsSpan(node.Kind)) return node;
                if (node.Kind == NodeKind.Hyperlink) return node.WithChildren(SetDecoration(node.Children, decoration, on, around));
                var inside = (around ?? []).Concat(DecorationsOf(node)).ToList();
                var span = node.Kind == NodeKind.Underline ? node.WithKind(NodeKind.Span) : node;
                return span.With(Decorations, null).WithChildren(SetDecoration(node.Children, decoration, on, inside));
            })];
    }
}
