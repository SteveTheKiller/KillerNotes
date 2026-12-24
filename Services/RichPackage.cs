using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Documents;

namespace KillerNotes.Services
{
    /// <summary>
    /// A stored note into a document and back, for every place that saves what it loaded. The files of
    /// the pictures stay as they are (Engine/PictureBytes.cs); the caller holds them in between.
    /// </summary>
    internal static class RichPackage
    {
        /// <param name="pictures">Null for a document that is only read.</param>
        internal static void Load(FlowDocument document, byte[] package, Dictionary<string, byte[]>? pictures)
        {
            byte[] named = pictures == null ? package : PictureBytes.Named(package, pictures);
            try { Read(document, named); }
            catch when (!ReferenceEquals(named, package))
            {
                // The names must never be what keeps a note from opening.
                document.Blocks.Clear();
                Read(document, package);
            }
        }

        internal static byte[] Save(TextPointer start, TextPointer end, Dictionary<string, byte[]> pictures)
        {
            using var ms = new MemoryStream();
            new TextRange(start, end).Save(ms, DataFormats.XamlPackage);
            return PictureBytes.Restored(ms.ToArray(), pictures);
        }

        internal static byte[] Save(FlowDocument document, Dictionary<string, byte[]> pictures) =>
            Save(document.ContentStart, document.ContentEnd, pictures);

        private static void Read(FlowDocument document, byte[] package)
        {
            using var ms = new MemoryStream(package, writable: false);
            new TextRange(document.ContentStart, document.ContentEnd).Load(ms, DataFormats.XamlPackage);
        }
    }
}
