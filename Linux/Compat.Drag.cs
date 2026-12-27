// WPF's drag and drop and its data objects, over Avalonia's. The sidebar's reorder, the group manager's moves and files
// dropped from outside all come through here.
global using DataFormats = System.Windows.DataFormats;
global using DataObject = System.Windows.DataObject;
global using IDataObject = System.Windows.IDataObject;
using Avalonia.Platform.Storage;

namespace System.Windows
{
    public static class DataFormats
    {
        public const string FileDrop = "FileDrop", UnicodeText = "UnicodeText", Text = "Text", Bitmap = "Bitmap";
    }

    public interface IDataObject
    {
        object? GetData(string format);
        object? GetData(string format, bool autoConvert);
        object? GetData(Type format);
        bool GetDataPresent(string format);
        bool GetDataPresent(string format, bool autoConvert);
        bool GetDataPresent(Type format);
        string[] GetFormats();
        string[] GetFormats(bool autoConvert);
        void SetData(object data);
        void SetData(string format, object data);
        void SetData(string format, object data, bool autoConvert);
        void SetData(Type format, object data);
    }

    /// <summary>One value under one name, for a drag that stays inside the app.</summary>
    public sealed class DataObject(string name, object value) : IDataObject
    {
        public object? GetData(string format) => format == name ? value : null;
        public object? GetData(string format, bool autoConvert) => GetData(format);
        public object? GetData(Type format) => format.IsInstanceOfType(value) ? value : null;
        public bool GetDataPresent(string format) => format == name;
        public bool GetDataPresent(string format, bool autoConvert) => GetDataPresent(format);
        public bool GetDataPresent(Type format) => format.IsInstanceOfType(value);
        public string[] GetFormats() => [name];
        public string[] GetFormats(bool autoConvert) => GetFormats();
        public void SetData(object data) => throw new NotSupportedException();
        public void SetData(string format, object data) => throw new NotSupportedException();
        public void SetData(string format, object data, bool autoConvert) => throw new NotSupportedException();
        public void SetData(Type format, object data) => throw new NotSupportedException();
    }
}

namespace KillerNotes
{
    /// <summary>What a drop carries: the app's own object when the drag started here, else the files or text of another program.</summary>
    public sealed class DroppedData(IDataTransfer data)
    {
        public object? GetData(string format)
        {
            if (DragData.Of(data) is { } own) return own.GetData(format);
            return format switch
            {
                DataFormats.FileDrop when data.TryGetFiles() is { } files && files.Select(f => f.TryGetLocalPath()).OfType<string>().ToArray() is { Length: > 0 } paths => paths,
                DataFormats.UnicodeText or DataFormats.Text => data.TryGetText(),
                DataFormats.Bitmap => data.TryGetBitmap(),
                _ => null,
            };
        }
        public bool GetDataPresent(string format)
        {
            if (DragData.Of(data) is { } own) return own.GetDataPresent(format);
            return format switch
            {
                DataFormats.FileDrop => data.Contains(DataFormat.File),
                DataFormats.UnicodeText or DataFormats.Text => data.Contains(DataFormat.Text),
                DataFormats.Bitmap => data.Contains(DataFormat.Bitmap),
                _ => false,
            };
        }
    }

    internal static class DragData
    {
        private static readonly DataFormat<string> Mark = DataFormat.CreateStringApplicationFormat("killernotes-drag");
        private static readonly DataFormat<string> UriList = DataFormat.CreateStringPlatformFormat("text/uri-list");
        private static readonly DataFormat<string> CopiedFiles = DataFormat.CreateStringPlatformFormat("x-special/gnome-copied-files");
        private static (string Mark, IDataObject Data)? _current;

        /// <summary>The object behind a drag this process started. Another copy of the app has its own mark, so it is read as any other program.</summary>
        internal static IDataObject? Of(IDataTransfer data) => _current is { } own && data.TryGetValue(Mark) == own.Mark ? own.Data : null;

        private static string Uris(object? files) => string.Concat((files as IEnumerable<string> ?? []).Select(f => new Uri(f).AbsoluteUri + "\r\n"));

        /// <summary>Runs a drag to its end, as WPF's call does. A file is asked for only when the other side takes it, so it is written only then.</summary>
        internal static DragDropEffects Run(IDataObject data, DragDropEffects allowed)
        {
            var own = (Mark: Guid.NewGuid().ToString("N"), Data: data);
            var item = DataTransferItem.Create(Mark, own.Mark);
            if (data.GetDataPresent(DataFormats.FileDrop)) item.Set(UriList, () => Uris(data.GetData(DataFormats.FileDrop)));
            var parcel = new DataTransfer();
            parcel.Add(item);
            if (PointerCapture.DragFromLastPress(parcel, allowed) is not { } drag) return DragDropEffects.None;
            _current = own;
            try
            {
                if (!drag.IsCompleted)
                {
                    var frame = new Avalonia.Threading.DispatcherFrame();
                    _ = drag.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
                    WaylandInput.KeepRunning();   // this waits inside a mouse move
                    Avalonia.Threading.Dispatcher.UIThread.PushFrame(frame);
                }
                return drag.GetAwaiter().GetResult();
            }
            finally { _current = null; }
        }

        /// <summary>Files on the clipboard, in the form file managers paste from.</summary>
        internal static DataTransfer Files(IEnumerable<string> paths)
        {
            string uris = Uris(paths);
            var item = DataTransferItem.Create(UriList, uris);
            item.Set(CopiedFiles, "copy\n" + uris.Replace("\r\n", "\n").TrimEnd('\n'));
            var parcel = new DataTransfer();
            parcel.Add(item);
            return parcel;
        }
    }

    public static class DragExtensions
    {
        extension(DragDrop)
        {
            public static DragDropEffects DoDragDrop(Avalonia.Controls.Control from, IDataObject data, DragDropEffects allowed) => DragData.Run(data, allowed);
        }
        extension(Avalonia.Input.DragEventArgs e)
        {
            public DroppedData Data => new(e.DataTransfer);
            public DragDropEffects Effects { get => e.DragEffects; set => e.DragEffects = value; }
        }
        // Inside a window the bare name is the window's own clipboard, so it takes the calls WPF has on its static one.
        // A window without one fails like a busy clipboard on Windows, which every caller handles.
        extension(Avalonia.Input.Platform.IClipboard? board)
        {
            public void SetText(string text) => _ = Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(There(board), text);
            public void SetImage(Avalonia.Media.Imaging.Bitmap picture) => _ = Avalonia.Input.Platform.ClipboardExtensions.SetBitmapAsync(There(board), picture);
            public void SetFileDropList(System.Collections.Specialized.StringCollection files) => _ = There(board).SetDataAsync(DragData.Files(files.OfType<string>()));
        }
        private static Avalonia.Input.Platform.IClipboard There(Avalonia.Input.Platform.IClipboard? board) =>
            board ?? throw new InvalidOperationException("This window has no clipboard.");
    }
}
