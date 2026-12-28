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

        /// <summary>WPF opens whatever part the package's entry relationship points at, so the file
        /// extension says nothing about which part is the note.</summary>
        [Fact]
        public void TheMainPartIsCleanedWhateverItIsCalled() => Sta.Run(() =>
        {
            var doc = new FlowDocument();
            using (var ms = new MemoryStream(WithMainPartNamed("/Xaml/Document.dat", PictureBlob(x => x))))
                new TextRange(doc.ContentStart, doc.ContentEnd).Load(ms, DataFormats.XamlPackage);
            Assert.Contains("lure", new TextRange(doc.ContentStart, doc.ContentEnd).Text);

            byte[] blob = WithMainPartNamed("/Xaml/Document.dat",
                PictureBlob(x => Regex.Replace(x, "UriSource=\"[^\"]*\"", "UriSource=\"" + Probe + "\"")));
            Assert.Contains("kn-sec001", Xaml(blob, ".dat"));
            Assert.DoesNotContain("kn-sec001", Xaml(PackageSanitizer.WithoutOutsideReferences(blob), ".dat"));
        });

        /// <summary>A part that is not XML cannot be read, and must not excuse the ones that are.</summary>
        [Fact]
        public void ABrokenPartBesideTheNoteDoesNotStopTheCleaning() => Sta.Run(() =>
        {
            var ms = new MemoryStream();
            byte[] blob = PictureBlob(x => Regex.Replace(x, "UriSource=\"[^\"]*\"", "UriSource=\"" + Probe + "\""));
            ms.Write(blob, 0, blob.Length);
            using (var pkg = System.IO.Packaging.Package.Open(ms, FileMode.Open, FileAccess.ReadWrite))
            using (var w = new StreamWriter(pkg.CreatePart(new Uri("/A.xaml", UriKind.Relative), "application/vnd.ms-wpf.xaml+xml").GetStream()))
                w.Write("<not closed");
            using (var pkg = System.IO.Packaging.Package.Open(new MemoryStream(PackageSanitizer.WithoutOutsideReferences(ms.ToArray()))))
            using (var r = new StreamReader(pkg.GetParts().Single(p => p.Uri.OriginalString.EndsWith("Document.xaml")).GetStream()))
                Assert.DoesNotContain("kn-sec001", r.ReadToEnd());
        });

        /// <summary>The same for a part whose data will not unpack. The editor never opens it, so it
        /// loads the note all the same.</summary>
        [Fact]
        public void ADamagedPartBesideTheNoteDoesNotStopTheCleaning() => Sta.Run(() =>
        {
            var doc = new FlowDocument();
            using (var ms = new MemoryStream(WithDamagedPart(PictureBlob(x => x))))
                new TextRange(doc.ContentStart, doc.ContentEnd).Load(ms, DataFormats.XamlPackage);
            Assert.Contains("lure", new TextRange(doc.ContentStart, doc.ContentEnd).Text);

            byte[] blob = WithDamagedPart(PictureBlob(x => Regex.Replace(x, "UriSource=\"[^\"]*\"", "UriSource=\"" + Probe + "\"")));
            Assert.DoesNotContain("kn-sec001", Xaml(PackageSanitizer.WithoutOutsideReferences(blob)));
        });

        /// <summary>A few hundred kilobytes can unpack to gigabytes. The paste keeps its text.</summary>
        [Fact]
        public void APackageThatUnpacksToFarTooMuchIsNotPasted() => Sta.Run(() =>
        {
            var data = new DataObject();
            data.SetData(DataFormats.XamlPackage, new MemoryStream(PictureBlob(x => x)));
            data.SetData(DataFormats.UnicodeText, "lure");
            long before = PackageParts.LargestPackage;
            PackageParts.LargestPackage = 100;
            IDataObject? clean;
            try { clean = PackageSanitizer.SanitizePaste(data); }
            finally { PackageParts.LargestPackage = before; }

            Assert.NotNull(clean);
            Assert.False(clean!.GetDataPresent(DataFormats.XamlPackage));
            Assert.False(clean.GetDataPresent(DataFormats.Xaml));
            Assert.Equal("lure", clean.GetData(DataFormats.UnicodeText));
        });

        /// <summary>WPF opens a note of 300 levels, so one that is too deep to look through is never handed to it.</summary>
        [Fact]
        public void APackageThatIsTooDeepToLookThroughIsNotPasted() => Sta.Run(() =>
        {
            byte[] deep = PictureBlob(x => Regex.Replace(x, "^(<Section[^>]*>)(.*)(</Section>)$", m => m.Groups[1].Value +
                string.Concat(Enumerable.Repeat("<Section>", 300)) + m.Groups[2].Value + string.Concat(Enumerable.Repeat("</Section>", 300)) + m.Groups[3].Value,
                RegexOptions.Singleline));
            var doc = new FlowDocument();
            new TextRange(doc.ContentStart, doc.ContentEnd).Load(new MemoryStream(deep), DataFormats.XamlPackage);
            Assert.Contains("lure", new TextRange(doc.ContentStart, doc.ContentEnd).Text);

            var data = new DataObject();
            data.SetData(DataFormats.XamlPackage, new MemoryStream(deep));
            data.SetData(DataFormats.Xaml, Xaml(deep));
            data.SetData(DataFormats.UnicodeText, "lure");
            IDataObject? clean = PackageSanitizer.SanitizePaste(data);

            Assert.NotNull(clean);
            Assert.False(clean!.GetDataPresent(DataFormats.XamlPackage));
            Assert.False(clean.GetDataPresent(DataFormats.Xaml));
            Assert.Equal("lure", clean.GetData(DataFormats.UnicodeText));
        });

        /// <summary>WPF throws when a paste is given an object with nothing in it.</summary>
        [Fact]
        public void APackageThatIsTooLargeAndAloneCancelsThePaste() => Sta.Run(() =>
        {
            var data = new DataObject();
            data.SetData(DataFormats.XamlPackage, new MemoryStream(PictureBlob(x => x)));
            long before = PackageParts.LargestPackage;
            PackageParts.LargestPackage = 100;
            var paste = new DataObjectPastingEventArgs(data, false, DataFormats.XamlPackage);
            try { PackageSanitizer.SanitizePaste(paste); }
            finally { PackageParts.LargestPackage = before; }
            Assert.True(paste.CommandCancelled);
        });

        /// <summary>A zip whose list of content types is cut off. No editor can read it either.</summary>
        [Fact]
        public void APackageWithABrokenTypeListDoesNotEndTheApp() => Sta.Run(() =>
        {
            var ms = new MemoryStream();
            using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
                foreach (string name in new[] { "[Content_Types].xml", "Xaml/Document.xaml" })
                    using (var w = new StreamWriter(zip.CreateEntry(name).Open())) w.Write("<Types");
            byte[] blob = ms.ToArray();
            Assert.Same(blob, PackageSanitizer.WithoutOutsideReferences(blob));
            Assert.Throws<InvalidDataException>(() => PackageParts.ReadXaml(blob));
            var data = new DataObject();
            data.SetData(DataFormats.XamlPackage, new MemoryStream(blob));
            Assert.Null(PackageSanitizer.SanitizePaste(data));
        });

        private static byte[] WithDamagedPart(byte[] blob)
        {
            var ms = new MemoryStream();
            ms.Write(blob, 0, blob.Length);
            using (var pkg = System.IO.Packaging.Package.Open(ms, FileMode.Open, FileAccess.ReadWrite))
            using (var w = new StreamWriter(pkg.CreatePart(new Uri("/damaged.bin", UriKind.Relative), "application/octet-stream",
                       System.IO.Packaging.CompressionOption.Normal).GetStream()))
                for (int i = 0; i < 500; i++) w.Write("line " + i);
            byte[] zip = ms.ToArray();
            // The first copy of the name is the part's own header: 30 bytes, name, extra field, data.
            int name = System.Text.Encoding.ASCII.GetString(zip).IndexOf("damaged.bin", StringComparison.Ordinal);
            int data = name + "damaged.bin".Length + BitConverter.ToUInt16(zip, name - 2);
            for (int i = 0; i < 40; i++) zip[data + i] = 0xFF;
            return zip;
        }

        private static byte[] WithMainPartNamed(string name, byte[] blob)
        {
            var ms = new MemoryStream();
            ms.Write(blob, 0, blob.Length);
            using (var pkg = System.IO.Packaging.Package.Open(ms, FileMode.Open, FileAccess.ReadWrite))
            {
                var entry = pkg.GetRelationshipsByType("http://schemas.microsoft.com/wpf/2005/10/xaml/entry").Single();
                var old = pkg.GetPart(System.IO.Packaging.PackUriHelper.ResolvePartUri(new Uri("/", UriKind.Relative), entry.TargetUri));
                var part = pkg.CreatePart(new Uri(name, UriKind.Relative), old.ContentType);
                using (var from = old.GetStream(FileMode.Open, FileAccess.Read))
                using (var to = part.GetStream(FileMode.Create))
                    from.CopyTo(to);
                foreach (var r in old.GetRelationships()) part.CreateRelationship(r.TargetUri, r.TargetMode, r.RelationshipType, r.Id);
                pkg.DeleteRelationship(entry.Id);
                pkg.DeletePart(old.Uri);
                pkg.CreateRelationship(part.Uri, entry.TargetMode, entry.RelationshipType, entry.Id);
            }
            return ms.ToArray();
        }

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

        private static string Xaml(byte[] blob, string extension = ".xaml")
        {
            using var pkg = System.IO.Packaging.Package.Open(new MemoryStream(blob), FileMode.Open, FileAccess.Read);
            var part = pkg.GetParts().First(p => p.Uri.OriginalString.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
            using var reader = new StreamReader(part.GetStream());
            return reader.ReadToEnd();
        }
    }
}
