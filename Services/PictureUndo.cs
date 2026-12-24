using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace KillerNotes.Services
{
    /// <summary>
    /// Undo and redo of pictures in the editor. For a deleted picture WPF keeps its XAML, and undo reads
    /// that back with a reader that refuses the address of a picture in a note. The picture came back as
    /// an empty Grid, and the next save stored the note without it. Here the XAML has a name in place of
    /// the address, and after an undo or redo the picture with that name gives its bitmap and its drawing.
    /// WPF holds the deleted picture for as long as it can be undone, so only a weak reference is kept here.
    /// </summary>
    internal static class PictureUndo
    {
        private const string Prefix = "kn-undo:";

        /// <summary>On a picture that could not be brought back and was reported.</summary>
        private const string Reported = "kn-undo-lost";

        private static readonly object Gate = new();
        private static readonly Dictionary<string, WeakReference<Image>> Named = new(StringComparer.Ordinal);
        private static readonly ConditionalWeakTable<Image, string> Names = new();
        private static long _last;
        private static bool _attached;

        /// <summary>Called before a note is shown. Only the first call does anything.</summary>
        public static void Attach()
        {
            lock (Gate)
            {
                if (_attached) return;
                _attached = true;
                TypeDescriptor.AddProvider(new Provider(TypeDescriptor.GetProvider(typeof(Image))), typeof(Image));
            }
        }

        /// <summary>Gives the pictures that an undo or redo just put back their bitmaps and drawings.
        /// Returns how many could not be brought back, counting each once.</summary>
        public static int Restore(IEnumerable<UIElement> embedded)
        {
            int lost = 0;
            foreach (var element in embedded.ToList())
            {
                if (element is Image { Source: null } image)
                {
                    if (Original(image.Tag) is { Source: { } source } original)
                    {
                        image.Source = source;
                        image.ClearValue(FrameworkElement.TagProperty);
                        if (Sketch.TryGetData(original, out var drawing)) Sketch.SetData(image, drawing);
                    }
                    else if (!Reported.Equals(image.Tag)) { image.Tag = Reported; lost++; }
                }
                // What WPF puts in for an object it could not read back. A note has no other bare Grid.
                else if (element is Grid { Children.Count: 0, Tag: null } grid) { grid.Tag = Reported; lost++; }
            }
            return lost;
        }

        private static Image? Original(object? tag)
        {
            if (tag is not string name) return null;
            lock (Gate) return Named.TryGetValue(name, out var held) && held.TryGetTarget(out var image) ? image : null;
        }

        private static string NameOf(Image image)
        {
            lock (Gate)
            {
                if (Names.TryGetValue(image, out string known)) return known;
                foreach (string gone in Named.Where(n => !n.Value.TryGetTarget(out _)).Select(n => n.Key).ToList()) Named.Remove(gone);
                string name = Prefix + (++_last).ToString(CultureInfo.InvariantCulture);
                Names.Add(image, name);
                Named[name] = new WeakReference<Image>(image);
                return name;
            }
        }

        /// <summary>What XamlWriter sees of a picture in a note: everything but its bitmap, and its name.</summary>
        private sealed class Provider(TypeDescriptionProvider parent) : TypeDescriptionProvider(parent)
        {
            public override ICustomTypeDescriptor? GetTypeDescriptor(Type objectType, object? instance)
            {
                var descriptor = base.GetTypeDescriptor(objectType, instance);
                return instance is Image { Source: not null, Parent: InlineUIContainer or BlockUIContainer } image
                    ? new NamedPicture(descriptor, image) : descriptor;
            }
        }

        private sealed class NamedPicture(ICustomTypeDescriptor? parent, Image image) : CustomTypeDescriptor(parent)
        {
            public override PropertyDescriptorCollection GetProperties() => WithName(base.GetProperties());
            public override PropertyDescriptorCollection GetProperties(Attribute[]? attributes) => WithName(base.GetProperties(attributes));

            private PropertyDescriptorCollection WithName(PropertyDescriptorCollection all) => new(
                [.. all.Cast<PropertyDescriptor>().Where(p => p.Name is not (nameof(Image.Source) or nameof(Image.Tag))), new NameProperty(NameOf(image))]);
        }

        private sealed class NameProperty(string name) : PropertyDescriptor(nameof(Image.Tag), null)
        {
            public override Type ComponentType => typeof(Image);
            public override Type PropertyType => typeof(string);
            public override bool IsReadOnly => false;
            public override object GetValue(object? component) => name;
            public override bool ShouldSerializeValue(object component) => true;
            public override bool CanResetValue(object component) => false;
            public override void ResetValue(object component) { }
            public override void SetValue(object? component, object? value) { }
        }
    }
}
