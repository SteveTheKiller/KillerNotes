using System.Text;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>
    /// Notes that arrive damaged or were made to do harm. The reader has to say no with the one
    /// exception its callers look for, because they then leave the stored note as it is.
    /// KillerNotes.Tests compares ordinary notes with WPF.
    /// </summary>
    public class NotePackageTests
    {
        private const string Open = "<Section xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xml:space=\"preserve\">";

        private static string Picture(string source) =>
            Open + $"<Paragraph><InlineUIContainer><Image><Image.Source><BitmapImage UriSource=\"{source}\" CacheOption=\"OnLoad\" /></Image.Source></Image></InlineUIContainer></Paragraph></Section>";

        [Theory]
        [InlineData("\\\\server\\share\\a.png")]
        [InlineData("https://example.com/a.png")]
        [InlineData("file:///C:/a.png")]
        [InlineData("./../a.png")]
        [InlineData("./Image1.png")]   // the right kind of name, but the package has no such part
        public void APictureThatIsNotInTheNoteIsRefused(string source) => Refused(Packages.With(Picture(source)));

        [Fact]
        public void BytesThatAreNotANoteAreRefused()
        {
            byte[] good = Packages.With(Open + "<Paragraph><Run>text</Run></Paragraph></Section>");
            Assert.Equal("<P>text</P>", Notes.Show(NotePackage.Read(good)));
            Refused([]);
            Refused(Encoding.UTF8.GetBytes("plain text"));
            Refused([.. good.Take(good.Length / 2)]);
            Refused(Packages.With("<Section"));
            Refused(Packages.With("<FlowDocument xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" />"));
            Refused(Packages.With("<!DOCTYPE a [<!ENTITY b \"c\">]>" + Open + "<Paragraph><Run>&b;</Run></Paragraph></Section>"));
        }

        [Fact]
        public void ANoteNestedToExhaustTheStackIsRefused()
        {
            const int deep = 50000;
            Refused(Packages.With(Open + string.Concat(Enumerable.Repeat("<Section>", deep)) + string.Concat(Enumerable.Repeat("</Section>", deep)) + "</Section>"));
        }

        [Fact]
        public void WhatTheEditorDoesNotKnowSurvivesAnEditAroundIt()
        {
            const string unknown = "<Paragraph><Run>a</Run><Figure Width=\"50\"><Paragraph><Run>aside</Run></Paragraph></Figure><Run>b</Run></Paragraph>";
            var e = new NoteEditor(NotePackage.Read(Packages.With(Open + unknown + "</Section>")));
            e.MoveTo(new(0, 3));
            e.Insert("!");
            string xaml = Packages.Text(NotePackage.Write(e.Note));
            Assert.Contains("<Figure Width=\"50\"><Paragraph><Run>aside</Run></Paragraph></Figure><Run>b!</Run>", xaml);
            e.MoveTo(new(0, 2));
            e.Backspace();
            Assert.DoesNotContain("Figure", Packages.Text(NotePackage.Write(e.Note)));
        }

        [Fact]
        public void APictureUsedTwiceIsStoredOnceAndReadsBackTheSame()
        {
            var image = NoteNode.Create(NodeKind.InlineUIContainer, NoteNode.Image(new NotePicture([1, 2, 3], "png")));
            var e = new NoteEditor(Notes.From("<P>ab</P>"));
            e.MoveTo(new(0, 1));
            e.InsertInline(image);
            e.InsertInline(image);
            byte[] written = NotePackage.Write(e.Note);
            using (var zip = new System.IO.Compression.ZipArchive(new MemoryStream(written)))
                Assert.Equal(["Xaml/Image1.png"], zip.Entries.Select(x => x.FullName).Where(n => n.EndsWith(".png", StringComparison.Ordinal)));
            var read = NotePackage.Read(written);
            Assert.Equal("<P>a<X/><X/>b</P>", Notes.Show(read));
            Assert.All(read.Descendants().Where(n => n.Picture != null), n => Assert.Equal([1, 2, 3], n.Picture!.Bytes));
        }

        [Fact]
        public void CharactersXmlCannotHoldDoNotMakeANoteUnreadable()
        {
            var e = new NoteEditor(Notes.From("<P></P>"));
            e.Insert("a\u0001b\uD83Dc\U0001F525");
            Assert.Equal("<P>a\uFFFDb\uFFFDc\U0001F525</P>", Notes.Show(NotePackage.Read(NotePackage.Write(e.Note))));
        }

        private static void Refused(byte[] package) => Assert.Throws<InvalidDataException>(() => { NotePackage.Read(package); });
    }
}
