using System.IO.Compression;

namespace KillerNotes.Engine.Tests
{
    /// <summary>Rich note bodies the way WPF packs them, made and read back as plain zip files.</summary>
    internal static class Packages
    {
        private const string Main = "Xaml/Document.xaml";   // the name WPF uses; a package may use any
        private const string Types = "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
            "<Default Extension=\"xaml\" ContentType=\"application/vnd.ms-wpf.xaml+xml\"/>" +
            "<Default Extension=\"dat\" ContentType=\"application/vnd.ms-wpf.xaml+xml\"/>" +
            "<Default Extension=\"png\" ContentType=\"image/png\"/>" +   // Windows passes over a part without a type
            "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/></Types>";

        internal static byte[] With(string xaml, string mainPart = Main)
        {
            var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                Put(zip, "[Content_Types].xml", Types);
                Put(zip, "_rels/.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    $"<Relationship Id=\"R1\" Type=\"http://schemas.microsoft.com/wpf/2005/10/xaml/entry\" Target=\"/{mainPart}\"/></Relationships>");
                Put(zip, mainPart, xaml);
            }
            return ms.ToArray();
        }

        /// <summary>The same with one more part, such as a picture.</summary>
        internal static byte[] With(string xaml, (string Name, byte[] Bytes) part)
        {
            var ms = new MemoryStream();
            byte[] package = With(xaml);
            ms.Write(package, 0, package.Length);
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Update, leaveOpen: true))
            using (var entry = zip.CreateEntry(part.Name).Open()) entry.Write(part.Bytes, 0, part.Bytes.Length);
            return ms.ToArray();
        }

        internal static string Text(byte[] package, string mainPart = Main)
        {
            using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
            using var reader = new StreamReader(zip.GetEntry(mainPart)!.Open());
            return reader.ReadToEnd();
        }

        /// <summary>The package plus a part whose packed data is nonsense.</summary>
        internal static byte[] WithDamagedPart(byte[] package)
        {
            var ms = new MemoryStream();
            ms.Write(package, 0, package.Length);
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Update, leaveOpen: true))
                Put(zip, "damaged.dat", string.Concat(Enumerable.Range(0, 500).Select(i => "line " + i)));
            byte[] bytes = ms.ToArray();
            // The first copy of the name is the part's own header: 30 bytes, name, extra field, data.
            int name = System.Text.Encoding.ASCII.GetString(bytes).IndexOf("damaged.dat", StringComparison.Ordinal);
            int data = name + "damaged.dat".Length + BitConverter.ToUInt16(bytes, name - 2);
            for (int i = 0; i < 40; i++) bytes[data + i] = 0xFF;
            return bytes;
        }

        private static void Put(ZipArchive zip, string name, string text)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(text);
        }
    }
}
