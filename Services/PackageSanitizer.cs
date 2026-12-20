using System;
using System.IO;
using System.Xml.Linq;

namespace KillerNotes.Services
{
    /// <summary>
    /// The clipboard half of PackageCleaner (Engine/PackageCleaner.cs, which has the rule and the
    /// reason for it): the same outside references, taken out of what is about to be pasted.
    /// </summary>
    internal static class PackageSanitizer
    {
        public static byte[] WithoutOutsideReferences(byte[] blob) => PackageCleaner.WithoutOutsideReferences(blob);

        /// <summary>A copy of a pasted data object whose XamlPackage has had its outside references
        /// removed and whose plain Xaml is gone when it could name one, or null when neither needed it.
        /// A crafted page or app can put a XamlPackage on the clipboard as easily as in a .knote,
        /// and WPF's native paste would load it as-is.</summary>
        public static System.Windows.IDataObject? SanitizePaste(System.Windows.IDataObject data)
        {
            byte[]? clean = null;
            bool tooLarge = false;
            try { clean = CleanedPackage(data); }
            catch (PackageTooLargeException) { tooLarge = true; }   // the paste still has its text
            // A dirty package's plain Xaml twin can name the same outside picture, so it never
            // travels with a cleaned package; on its own it goes only when it names one itself.
            bool dropXaml = tooLarge || clean != null || XamlNamesOutsidePicture(data);
            if (clean == null && !dropXaml) return null;
            var copy = new System.Windows.DataObject();
            foreach (string format in data.GetFormats(false))
            {
                if (clean != null && format == System.Windows.DataFormats.XamlPackage) { copy.SetData(format, new MemoryStream(clean)); continue; }
                if (tooLarge && format == System.Windows.DataFormats.XamlPackage) continue;
                if (dropXaml && format == System.Windows.DataFormats.Xaml) continue;
                try { copy.SetData(format, data.GetData(format, false)); }
                catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or OutOfMemoryException) { }
            }
            return copy;
        }

        /// <summary>Cleans a paste that is under way. With nothing left to paste it is canceled, since WPF
        /// throws when it is given an object without any format.</summary>
        public static void SanitizePaste(System.Windows.DataObjectPastingEventArgs e)
        {
            if (SanitizePaste(e.DataObject) is not { } clean) return;
            if (clean.GetFormats(false).Length == 0) e.CancelCommand();
            else e.DataObject = clean;
        }

        // The pasted package with its outside references removed, or null when there is no
        // package, it cannot be read, or it was already clean.
        private static byte[]? CleanedPackage(System.Windows.IDataObject data)
        {
            byte[] blob;
            try
            {
                if (!data.GetDataPresent(System.Windows.DataFormats.XamlPackage)) return null;
                if (data.GetData(System.Windows.DataFormats.XamlPackage) is not Stream source) return null;
                var ms = new MemoryStream();
                if (source.CanSeek) source.Position = 0;
                source.CopyTo(ms);
                if (source.CanSeek) source.Position = 0;
                blob = ms.ToArray();
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or IOException or NotSupportedException)
            {
                return null;
            }
            byte[] clean = WithoutOutsideReferences(blob);
            return ReferenceEquals(clean, blob) ? null : clean;
        }

        // The plain Xaml format is read by WPF's paste just like a package, so it is held to the
        // same rule. Xaml this cannot read is treated as dirty: the paste still has its other formats.
        private static bool XamlNamesOutsidePicture(System.Windows.IDataObject data)
        {
            try
            {
                if (!data.GetDataPresent(System.Windows.DataFormats.Xaml)) return false;
                object? raw = data.GetData(System.Windows.DataFormats.Xaml);
                string? xaml = raw as string;
                if (xaml == null && raw is Stream s)
                {
                    if (s.CanSeek) s.Position = 0;
                    xaml = new StreamReader(s).ReadToEnd();
                    if (s.CanSeek) s.Position = 0;
                }
                if (string.IsNullOrWhiteSpace(xaml)) return false;
                return PackageCleaner.OutsideReferences(XDocument.Parse(xaml)).Count > 0;
            }
            catch (System.Xml.XmlException) { return true; }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or IOException or NotSupportedException)
            {
                return false;   // the clipboard would not hand the format over, so the paste cannot use it either
            }
        }
    }
}
