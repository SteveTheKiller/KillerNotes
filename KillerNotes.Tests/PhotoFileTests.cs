using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerNotes.Documents;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// A photo that the phone or Linux put in a note lost quality at every save on Windows, because WPF
    /// packs each picture again. These open, edit and save with the editor's own code.
    /// </summary>
    [Collection(NoteStoreCollection.Name)]
    public sealed class PhotoFileTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        [Fact]
        public void PhotosKeepTheirFilesThroughTenEditsWhileOneIsResized() => Sta.Run(() =>
        {
            byte[] first = Photo(1), second = Photo(2);
            byte[] note = Note(first, second);
            for (int i = 0; i < 10; i++)
            {
                var shell = Open(note);
                shell.Editor.Document.ContentEnd.InsertTextInRun("x");
                Sketch.Images(shell.Editor.Document.Blocks).First().Width = 100 + i;
                note = shell.SerializeRichDocument([]);
            }
            Assert.Equal([first, second], Files(note));
            Assert.Equal(109, Sketch.Images(Open(note).Editor.Document.Blocks).First().Width);
            Assert.DoesNotContain("kn-pic", string.Concat(PackageParts.ReadXaml(note)));
        });

        [Fact]
        public void APhotoThatWasDrawnOnKeepsTheDrawing() => Sta.Run(() =>
        {
            byte[] photo = Photo(1);
            var shell = Open(Note(photo, photo));
            Set(shell, "_sketchEditTarget", Sketch.Images(shell.Editor.Document.Blocks).First());
            Invoke(shell, "PutSketchInNote", new List<KillerNotes.Models.SketchObject>(), 80, 60);
            var files = Files(shell.SerializeRichDocument([]));
            Assert.NotEqual(photo, files[0]);
            Assert.Equal(photo, files[1]);
        });

        [Fact]
        public void ACopiedPhotoBringsItsFileIntoAnotherNote() => Sta.Run(() =>
        {
            byte[] mine = Photo(1), theirs = Photo(2);
            var from = Open(Note(theirs));
            from.Editor.SelectAll();
            var to = Open(Note(mine));
            to.Editor.CaretPosition = to.Editor.Document.ContentEnd;
            var paste = new DataObjectPastingEventArgs(from.BuildSelectionData(), false, DataFormats.XamlPackage);
            Invoke(to, "Editor_OnPaste", to.Editor, paste);
            var package = Assert.IsAssignableFrom<Stream>(paste.DataObject.GetData(DataFormats.XamlPackage));
            to.Editor.Selection.Load(package, DataFormats.XamlPackage);
            Assert.Equal([mine, theirs], Files(to.SerializeRichDocument([])));
        });

        [Fact]
        public void DeletedPhotosComeBackWithEveryUndo() => Sta.Run(() =>
        {
            byte[] first = Photo(1), second = Photo(2);
            var shell = Editing(Note(first, second));
            shell.Editor.SelectAll();
            shell.Editor.Selection.Text = "";
            Assert.Empty(Files(shell.SerializeRichDocument([])));
            for (int i = 0; i < 4; i++)
            {
                GC.Collect();
                shell.Editor.Undo();
                Assert.Equal([first, second], Files(shell.SerializeRichDocument([])));
                shell.Editor.Redo();
                Assert.Empty(Files(shell.SerializeRichDocument([])));
            }
        });

        [Fact]
        public void ADeletedDrawingComesBackAndCanStillBeEdited() => Sta.Run(() =>
        {
            var shell = Editing(Note(Photo(1), Photo(2)));
            var drawn = Sketch.Images(shell.Editor.Document.Blocks).First();
            byte[] strokes = [1, 2, 3];
            Sketch.SetData(drawn, strokes);
            Remove(shell, drawn);
            shell.Editor.Undo();
            var back = Sketch.Images(shell.Editor.Document.Blocks).ToList();
            Assert.Equal(2, back.Count);
            Assert.True(Sketch.TryGetData(back[0], out var kept));
            Assert.Equal(strokes, kept);
            Assert.False(Sketch.TryGetData(back[1], out _));
        });

        [Fact]
        public void APhotoUndoCannotBringBackLeavesTheStoredNoteInTheHistory() => Sta.Run(() =>
        {
            using var store = new TempStore();
            byte[] note = Note(Photo(1));
            long id = NoteStore.Create("n");
            NoteStore.SaveEditorState(id, "n", note, "", [], []);
            var shell = Editing(note);
            Set(shell, "_currentId", id);
            int versions = NoteStore.ListHistory(id).Count;

            // What WPF leaves in the note for an object it cannot read back.
            Remove(shell, Sketch.Images(shell.Editor.Document.Blocks).Single());
            shell.Editor.Document.Blocks.Add(new BlockUIContainer(new Grid()));
            Invoke(shell, "RestoreUndonePictures");

            var kept = NoteStore.ListHistory(id);
            Assert.Equal(versions + 1, kept.Count);
            Assert.NotEqual("", shell.StatusText.Text);

            shell.StatusText.Text = "";
            Invoke(shell, "RestoreUndonePictures");
            Assert.Equal("", shell.StatusText.Text);
        });

        private static void Remove(MainWindow shell, Image picture)
        {
            var container = Assert.IsType<InlineUIContainer>(picture.Parent);
            shell.Editor.BeginChange();
            container.SiblingInlines.Remove(container);
            shell.Editor.EndChange();
        }

        /// <summary>An open note whose edits, undo and redo go through the window's own handler.</summary>
        private static MainWindow Editing(byte[] note)
        {
            PictureUndo.Attach();
            var shell = Open(note);
            Set(shell, "_statusTimer", new DispatcherTimer { Interval = TimeSpan.FromDays(1) });
            // An editor outside a window keeps no undo. This one is a message window, which never shows.
            _ = new HwndSource(new HwndSourceParameters("KillerNotes test", 600, 400) { WindowStyle = 0, ParentWindow = new IntPtr(-3) })
                { RootVisual = shell.Editor };
            shell.Editor.IsUndoEnabled = false;
            Invoke(shell, "QueueSyntaxHighlighting");   // part of opening a note, before undo starts
            shell.Editor.IsUndoEnabled = true;
            shell.Editor.TextChanged += (sender, e) => Invoke(shell, "Editor_TextChanged", sender, e);
            return shell;
        }

        private static byte[] Note(params byte[][] photos) =>
            NotePackage.Write(NoteNode.Create(NodeKind.Section, [.. photos.Select(photo => NoteNode.Paragraph(
                NoteNode.Create(NodeKind.InlineUIContainer, NoteNode.Image(new NotePicture(photo, "jpeg")))))]));

        private static List<byte[]> Files(byte[] note)
        {
            var found = new List<byte[]>();
            void Walk(NoteNode node)
            {
                if (node.Picture is { } picture) found.Add(picture.Bytes);
                foreach (var child in node.Children) Walk(child);
            }
            Walk(NotePackage.Read(note));
            return found;
        }

        private static byte[] Photo(int seed)
        {
            var pixels = new byte[80 * 60 * 3];
            new Random(seed).NextBytes(pixels);
            var encoder = new JpegBitmapEncoder { QualityLevel = 90 };
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(80, 60, 96, 96, PixelFormats.Bgr24, null, pixels, 240)));
            using var file = new MemoryStream();
            encoder.Save(file);
            return file.ToArray();
        }

        private static MainWindow Open(byte[] note)
        {
            var shell = (MainWindow)FormatterServices.GetUninitializedObject(typeof(MainWindow));
            // The collections and the thread a window that was never constructed does not have.
            foreach (var field in typeof(MainWindow).GetFields(Members))
                if (field.GetValue(shell) == null && field.FieldType.IsGenericType && !field.FieldType.IsInterface &&
                    field.FieldType.Namespace == "System.Collections.Generic" && field.FieldType.GetConstructor(Type.EmptyTypes) != null &&
                    !field.Name.StartsWith("_recording", StringComparison.Ordinal) && !field.Name.StartsWith("_pasted", StringComparison.Ordinal))
                    field.SetValue(shell, Activator.CreateInstance(field.FieldType));
            (typeof(DispatcherObject).GetField("_dispatcher", Members) ?? throw new MissingFieldException("_dispatcher"))
                .SetValue(shell, Dispatcher.CurrentDispatcher);
            Set(shell, "Editor", new RichTextBox());
            Set(shell, "_saveTimer", new DispatcherTimer { Interval = TimeSpan.FromDays(1) });
            Set(shell, "_syntaxTimer", new DispatcherTimer { Interval = TimeSpan.FromDays(1) });
            Set(shell, "_currentId", 1L);
            Set(shell, "StatusText", new TextBlock());
            Invoke(shell, "LoadRich", note);
            return shell;
        }

        private static void Set(MainWindow shell, string name, object value) =>
            (typeof(MainWindow).GetField(name, Members) ?? throw new MissingFieldException(name)).SetValue(shell, value);

        private static void Invoke(MainWindow shell, string name, params object[] args) =>
            (typeof(MainWindow).GetMethod(name, Members) ?? throw new MissingMethodException(name)).Invoke(shell, args);
    }
}
