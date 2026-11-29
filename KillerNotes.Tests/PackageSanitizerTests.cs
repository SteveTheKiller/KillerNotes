using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// A crafted rich note must not name a picture outside its own package, however the XAML
    /// spells it. The import and the clipboard paste both go through PackageSanitizer.
    /// </summary>
    public class PackageSanitizerTests
    {
        private const string Probe = @"\\127.0.0.1\kn-sec001\probe.png";

        [Fact]
        public void TheEscapedMarkupExtensionFormIsRemoved() => Sta.Run(() =>
        {
            byte[] blob = PictureBlob(x => Regex.Replace(x, "UriSource=\"[^\"]*\"", "UriSource=\"{}" + Probe + "\""));
            Assert.DoesNotContain("kn-sec001", Xaml(PackageSanitizer.WithoutOutsideReferences(blob)));
        });

        [Fact]
        public void ThePropertyElementFormIsRemoved() => Sta.Run(() =>
        {
            byte[] blob = PictureBlob(x => Regex.Replace(x, "UriSource=\"[^\"]*\"([^>]*)/>",
                "$1><BitmapImage.UriSource>" + Probe + "</BitmapImage.UriSource></BitmapImage>"));
            Assert.Contains("kn-sec001", Xaml(blob));
            Assert.DoesNotContain("kn-sec001", Xaml(PackageSanitizer.WithoutOutsideReferences(blob)));
        });

        [Fact]
        public void APartNameThatIsNotAPackageImageIsRemoved() => Sta.Run(() =>
        {
            byte[] blob = PictureBlob(x => Regex.Replace(x, "UriSource=\"[^\"]*\"", "UriSource=\"kn-sec001.png\""));
            Assert.DoesNotContain("kn-sec001", Xaml(PackageSanitizer.WithoutOutsideReferences(blob)));
        });

        [Fact]
        public void AnOrdinaryPictureNoteIsLeftAlone() => Sta.Run(() =>
        {
            byte[] blob = PictureBlob(x => x);
            Assert.Same(blob, PackageSanitizer.WithoutOutsideReferences(blob));
        });

        [Fact]
        public void AClipboardPackageIsSanitizedBeforeThePaste() => Sta.Run(() =>
        {
            byte[] blob = PictureBlob(x => Regex.Replace(x, "UriSource=\"[^\"]*\"", "UriSource=\"" + Probe + "\""));
            var data = new DataObject();
            data.SetData(DataFormats.XamlPackage, new MemoryStream(blob));
            data.SetData(DataFormats.UnicodeText, "lure");

            IDataObject? clean = PackageSanitizer.SanitizePaste(data);

            Assert.NotNull(clean);
            var stream = Assert.IsAssignableFrom<Stream>(clean!.GetData(DataFormats.XamlPackage));
            var ms = new MemoryStream();
            stream.CopyTo(ms);
            Assert.DoesNotContain("kn-sec001", Xaml(ms.ToArray()));
            Assert.Equal("lure", clean.GetData(DataFormats.UnicodeText));
        });

        [Fact]
        public void TheEditorPastesTheSanitizedPackage() => Sta.Run(() =>
        {
            var (shell, editor) = EditorShell.Make();
            // The paste schedules its theme pass on the window's dispatcher, which a never-built
            // window does not have yet.
            typeof(System.Windows.Threading.DispatcherObject)
                .GetField("_dispatcher", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .SetValue(shell, System.Windows.Threading.Dispatcher.CurrentDispatcher);
            editor.Document = new FlowDocument(new Paragraph(new Run("")));
            byte[] blob = PictureBlob(x => Regex.Replace(x, "UriSource=\"[^\"]*\"", "UriSource=\"{}" + Probe + "\""));
            var data = new DataObject();
            data.SetData(DataFormats.XamlPackage, new MemoryStream(blob));
            var args = new DataObjectPastingEventArgs(data, false, DataFormats.XamlPackage);

            EditorShell.Invoke(shell, "Editor_OnPaste", editor, args);

            var stream = Assert.IsAssignableFrom<Stream>(args.DataObject.GetData(DataFormats.XamlPackage));
            var ms = new MemoryStream();
            stream.CopyTo(ms);
            Assert.DoesNotContain("kn-sec001", Xaml(ms.ToArray()));
        });

        [Fact]
        public void ACleanClipboardPackageNeedsNoReplacement() => Sta.Run(() =>
        {
            var data = new DataObject();
            data.SetData(DataFormats.XamlPackage, new MemoryStream(PictureBlob(x => x)));
            Assert.Null(PackageSanitizer.SanitizePaste(data));
        });

        private const string ProbeXaml =
            "<Section xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><Paragraph><Run>lure</Run>" +
            "<InlineUIContainer><Image><Image.Source><BitmapImage UriSource=\"" + Probe + "\"/></Image.Source></Image></InlineUIContainer>" +
            "</Paragraph></Section>";

        [Fact]
        public void AXamlOnlyPasteThatNamesAnOutsidePictureLosesItsXaml() => Sta.Run(() =>
        {
            var data = new DataObject();
            data.SetData(DataFormats.Xaml, ProbeXaml);
            data.SetData(DataFormats.UnicodeText, "lure");

            IDataObject? clean = PackageSanitizer.SanitizePaste(data);

            Assert.NotNull(clean);
            Assert.False(clean!.GetDataPresent(DataFormats.Xaml));
            Assert.Equal("lure", clean.GetData(DataFormats.UnicodeText));
        });

        [Fact]
        public void ACleanPackageDoesNotCarryADirtyXamlFormatAlong() => Sta.Run(() =>
        {
            var data = new DataObject();
            data.SetData(DataFormats.XamlPackage, new MemoryStream(PictureBlob(x => x)));
            data.SetData(DataFormats.Xaml, ProbeXaml);

            IDataObject? clean = PackageSanitizer.SanitizePaste(data);

            Assert.NotNull(clean);
            Assert.False(clean!.GetDataPresent(DataFormats.Xaml));
            Assert.True(clean.GetDataPresent(DataFormats.XamlPackage));
        });

        [Fact]
        public void APlainXamlPasteWithoutPicturesNeedsNoReplacement() => Sta.Run(() =>
        {
            var data = new DataObject();
            data.SetData(DataFormats.Xaml,
                "<Section xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><Paragraph><Run>plain</Run></Paragraph></Section>");
            Assert.Null(PackageSanitizer.SanitizePaste(data));
        });

        private static byte[] PictureBlob(Func<string, string> edit)
        {
            var bmp = System.Windows.Media.Imaging.BitmapSource.Create(1, 1, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, new byte[4], 4);
            var doc = new FlowDocument(new Paragraph(new Run("lure")));
            doc.Blocks.Add(new BlockUIContainer(new System.Windows.Controls.Image { Source = bmp }));
            var ms = new MemoryStream();
            new TextRange(doc.ContentStart, doc.ContentEnd).Save(ms, DataFormats.XamlPackage);
            using (var pkg = System.IO.Packaging.Package.Open(ms, FileMode.Open, FileAccess.ReadWrite))
            {
                var part = pkg.GetParts().First(p => p.Uri.OriginalString.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase));
                string xaml;
                using (var reader = new StreamReader(part.GetStream())) xaml = reader.ReadToEnd();
                xaml = edit(xaml);
                using var w = new StreamWriter(part.GetStream(FileMode.Create));
                w.Write(xaml);
            }
            return ms.ToArray();
        }

        private static string Xaml(byte[] blob)
        {
            using var pkg = System.IO.Packaging.Package.Open(new MemoryStream(blob), FileMode.Open, FileAccess.Read);
            var part = pkg.GetParts().First(p => p.Uri.OriginalString.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase));
            using var reader = new StreamReader(part.GetStream());
            return reader.ReadToEnd();
        }
    }
}
