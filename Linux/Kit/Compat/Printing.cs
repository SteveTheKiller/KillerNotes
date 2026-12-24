// The part of System.Printing a print preview window uses, answered by CUPS through its own commands: lpstat lists the
// printers, lpoptions says what one can do, and lp takes the job. A system without CUPS simply has no printers.
// The app draws each sheet itself, at the printer's resolution, and PagePdf wraps it in a page the paper's size;
// call LocalPrintServer.Warm() at startup so the window never waits for CUPS.
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace System.Printing
{
    public enum OutputColor { Color, Grayscale, Monochrome, Unknown }
    public enum PageOrientation { Portrait, Landscape, ReverseLandscape, Unknown }
    public enum EnumeratedPrintQueueTypes { Local, Connections }

    /// <summary>A paper's name as Windows spells it, or nothing when its size says it all.</summary>
    public sealed record PageMediaSizeName(string Name) { public override string ToString() => Name; }

    /// <summary>A paper, its size in 1/96 inch, and the name CUPS knows it by.</summary>
    public sealed partial record PageMediaSize(string Choice, PageMediaSizeName PageMediaSizeName, double? Width, double? Height)
    {
        private static readonly Dictionary<string, (string Name, double Width, double Height)> Inches = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Letter"] = ("NorthAmericaLetter", 8.5, 11), ["Legal"] = ("NorthAmericaLegal", 8.5, 14), ["Tabloid"] = ("NorthAmericaTabloid", 11, 17), ["Ledger"] = ("NorthAmericaLedger", 17, 11),
            ["Executive"] = ("NorthAmericaExecutive", 7.25, 10.5), ["Statement"] = ("NorthAmericaStatement", 5.5, 8.5), ["Env10"] = ("NorthAmericaNumber10Envelope", 4.125, 9.5),
            ["EnvMonarch"] = ("NorthAmericaMonarchEnvelope", 3.875, 7.5), ["4x6"] = ("NorthAmerica 4x6", 4, 6), ["5x7"] = ("NorthAmerica 5x7", 5, 7), ["8x10"] = ("NorthAmerica 8x10", 8, 10),
            ["AnsiA"] = ("NorthAmericaLetter", 8.5, 11), ["AnsiB"] = ("NorthAmericaTabloid", 11, 17), ["SuperB"] = ("NorthAmericaSuperB", 13, 19),
        };
        private static readonly Dictionary<string, (string Name, double Width, double Height)> Millimeters = new(StringComparer.OrdinalIgnoreCase)
        {
            ["A3"] = ("ISOA3", 297, 420), ["A4"] = ("ISOA4", 210, 297), ["A5"] = ("ISOA5", 148, 210), ["A6"] = ("ISOA6", 105, 148),
            ["B4"] = ("JISB4", 257, 364), ["B5"] = ("JISB5", 182, 257), ["ISOB4"] = ("ISOB4", 250, 353), ["ISOB5"] = ("ISOB5", 176, 250),
            ["EnvDL"] = ("ISODLEnvelope", 110, 220), ["EnvC5"] = ("ISOC5Envelope", 162, 229), ["EnvC6"] = ("ISOC6Envelope", 114, 162), ["Postcard"] = ("JapanHagakiPostcard", 100, 148),
        };

        /// <summary>The paper a printer's choice stands for, or null when its size cannot be told from its name.</summary>
        internal static PageMediaSize? From(string choice)
        {
            // "A4.Borderless" is A4 with its own name. "3.5x5.Borderless" has a dot of its own, so only the last one counts.
            int dot = choice.LastIndexOf('.');
            string kind = dot > 0 && choice[(dot + 1)..] is { Length: > 0 } last && last.All(char.IsLetter) ? " " + last : "", plain = kind.Length > 0 ? choice[..dot] : choice;
            if (Inches.TryGetValue(plain, out var inches)) return new(choice, new(inches.Name + kind), inches.Width * 96, inches.Height * 96);
            if (Millimeters.TryGetValue(plain, out var metric)) return new(choice, new(metric.Name + kind), metric.Width / 25.4 * 96, metric.Height / 25.4 * 96);
            if (Points().Match(plain) is { Success: true } points) return Sized(points, 96 / 72.0);
            if (Dimensions().Match(plain) is { Success: true } size) return Sized(size, size.Groups[3].Value switch { "mm" => 96 / 25.4, "cm" => 96 / 2.54, _ => 96 });
            return null;

            PageMediaSize? Sized(Match match, double unit)
            {
                double width = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * unit, height = double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) * unit;
                if (width <= 0 || height <= 0 || width > Largest || height > Largest) return null;
                // A size that is a paper we know gets its name: w288h432 is 4x6. Any other size in inches is called by them.
                string? name = Inches.Values.FirstOrDefault(p => Same(p.Width * 96, width) && Same(p.Height * 96, height)).Name
                    ?? Millimeters.Values.FirstOrDefault(p => Same(p.Width / 25.4 * 96, width) && Same(p.Height / 25.4 * 96, height)).Name
                    ?? (unit == 96 ? "NorthAmerica " + match.Groups[1].Value + "x" + match.Groups[2].Value : null);
                // A size with no name of its own keeps the printer's whole word, so two of them never merge into one.
                return new(choice, new(name == null ? choice : name + kind), width, height);
            }
        }
        private static bool Same(double a, double b) => Math.Abs(a - b) < 2;   // half a millimeter
        /// <summary>100 inches. A printer that names a bigger paper is not believed, since the page is drawn in memory.</summary>
        private const double Largest = 9600;
        /// <summary>w288h432, in points.</summary>
        [GeneratedRegex(@"^w(\d{1,6})h(\d{1,6})$")] private static partial Regex Points();
        /// <summary>4x6, 100x150mm, and the standard's own iso_a4_210x297mm.</summary>
        [GeneratedRegex(@"(?:^|_)(\d{1,6}(?:\.\d{1,6})?)x(\d{1,6}(?:\.\d{1,6})?)(mm|cm|in)?$")] private static partial Regex Dimensions();
    }

    /// <summary>What one job asks of the printer.</summary>
    public sealed class PrintTicket
    {
        public PageMediaSize? PageMediaSize { get; set; }
        public OutputColor? OutputColor { get; set; }
        public int? CopyCount { get; set; }
        /// <summary>Kept for the window. The page is drawn already turned, so the job never sends it.</summary>
        public PageOrientation? PageOrientation { get; set; }
        public PrintTicket Clone() => (PrintTicket)MemberwiseClone();
    }

    /// <summary>The part of the page a printer can reach. CUPS does not say, so the window keeps its own margin.</summary>
    public sealed class PageImageableArea
    {
        public double OriginWidth { get; init; }
        public double OriginHeight { get; init; }
        public double ExtentWidth { get; init; }
        public double ExtentHeight { get; init; }
    }

    public sealed class PrintCapabilities
    {
        public List<PageMediaSize> PageMediaSizeCapability { get; } = [];
        public PageImageableArea? PageImageableArea => null;
        /// <summary>The paper the printer uses when a job names none.</summary>
        internal PageMediaSize? Paper { get; private set; }

        /// <summary>Reads the lines of lpoptions -l: "PageSize/Media Size: Letter *A4 Legal", the star on the one in use.</summary>
        internal static PrintCapabilities Read(string text)
        {
            var made = new PrintCapabilities();
            foreach (string line in text.Split('\n'))
            {
                int slash = line.IndexOf('/'), colon = line.IndexOf(": ", StringComparison.Ordinal);
                if (slash <= 0 || colon < slash || line[..slash].Trim() != "PageSize") continue;
                // A plain paper comes before its borderless twin, so the plain one is listed.
                foreach (string choice in line[(colon + 2)..].Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).OrderBy(c => c.Contains('.')))
                {
                    if (PageMediaSize.From(choice.TrimStart('*')) is not { } paper) continue;
                    if (made.PageMediaSizeCapability.Find(p => p.PageMediaSizeName == paper.PageMediaSizeName) is { } listed) paper = listed;
                    else made.PageMediaSizeCapability.Add(paper);
                    if (choice[0] == '*') made.Paper = paper;
                }
            }
            return made;
        }
    }

    public sealed class PrintQueue(string name)
    {
        private readonly Lazy<PrintCapabilities> _capabilities = new(() => PrintCapabilities.Read(Cups.Ask("lpoptions", ["-p", name, "-l"]) ?? ""));
        public string FullName => name;
        /// <summary>Asked once and kept. A network printer can take a moment to answer.</summary>
        public PrintCapabilities GetPrintCapabilities() => _capabilities.Value;
        public PrintCapabilities GetPrintCapabilities(PrintTicket ticket) => _capabilities.Value;
        public PrintTicket DefaultPrintTicket => new() { PageMediaSize = GetPrintCapabilities().Paper };
    }

    public sealed class LocalPrintServer : IDisposable
    {
        private static Task<(List<PrintQueue> All, PrintQueue? Default)>? _known;

        /// <summary>Asks CUPS for the printers in the background, so the print window opens without waiting for it. Each opening of
        /// the window asks again for the next one.</summary>
        internal static void Warm() => _known = Task.Run(() =>
        {
            // Every printer, the ones found on the network too. An older lpstat has no -e and names each one at the start of a line.
            string? names = Cups.Ask("lpstat", ["-e"]);
            if (string.IsNullOrWhiteSpace(names)) names = Cups.Ask("lpstat", ["-a"]);
            List<PrintQueue> all = [.. (names ?? "").Split('\n').Select(line => line.Split(' ', 2)[0].Trim()).Where(n => n.Length > 0).Distinct().Select(n => new PrintQueue(n))];
            string said = all.Count == 0 ? "" : Cups.Ask("lpstat", ["-d"]) ?? "";
            int colon = said.IndexOf(':');
            string chosen = colon < 0 ? "" : said[(colon + 1)..].Trim();
            var first = all.FirstOrDefault(q => q.FullName == chosen);
            // The printer the window opens on is asked what it can do here too, since a network printer can be slow to answer.
            // The others are asked behind it, so picking one in the window does not wait for it either.
            (first ?? all.FirstOrDefault())?.GetPrintCapabilities();
            _ = Task.Run(() => Parallel.ForEach(all, queue => queue.GetPrintCapabilities()));
            return (all, first);
        });

        private readonly List<PrintQueue> _all;
        public LocalPrintServer()
        {
            // Started at launch, so this is normally done. The first print right after launch waits for it, at most a few seconds.
            if (_known == null) Warm();
            (_all, DefaultPrintQueue) = _known!.GetAwaiter().GetResult();
        }
        public void Dispose() => Warm();
        public PrintQueue? DefaultPrintQueue { get; }
        public IEnumerable<PrintQueue> GetPrintQueues(EnumeratedPrintQueueTypes[] _) => _all;
    }

    /// <summary>Runs the CUPS commands. Each argument goes over as it is, with no shell in between.</summary>
    internal static class Cups
    {
        private static ProcessStartInfo Command(string program, IEnumerable<string> arguments)
        {
            var start = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            foreach (string argument in arguments) start.ArgumentList.Add(argument);
            return start;
        }

        /// <summary>What a command prints, or null when it is not there, fails, or takes longer than five seconds.</summary>
        internal static string? Ask(string program, string[] arguments)
        {
            var start = Command(program, arguments);
            start.Environment["LC_ALL"] = "C.UTF-8";   // its words are read here
            start.Environment.Remove("LANGUAGE");
            try
            {
                using var running = Process.Start(start)!;
                var said = running.StandardOutput.ReadToEndAsync();
                _ = running.StandardError.ReadToEndAsync();
                if (!running.WaitForExit(5000)) { running.Kill(); return null; }
                return running.ExitCode == 0 ? said.GetAwaiter().GetResult() : null;
            }
            catch (Win32Exception) { return null; }
        }

        /// <summary>The job as lp takes it, the page coming in on stdin so no copy of the picture is left on disk. The page is already
        /// the size of the paper and already turned, so nothing may scale or turn it.</summary>
        internal static List<string> Job(string printer, PrintTicket ticket)
        {
            List<string> job = ["-d", printer, "-t", "KillerNotes"];
            void Option(string name, string value) => job.AddRange(["-o", name + "=" + value]);
            if (ticket.PageMediaSize is { } paper) Option("media", paper.Choice);
            if (ticket.CopyCount is > 1 and var copies) Option("copies", copies.ToString(CultureInfo.InvariantCulture));
            if (ticket.OutputColor is { } color) Option("print-color-mode", color == OutputColor.Color ? "color" : "monochrome");
            Option("print-scaling", "none");
            return job;
        }

        /// <summary>Hands a PDF to the printer, off the UI thread. It ends once CUPS has its own copy.</summary>
        internal static async Task Print(string printer, PrintTicket ticket, byte[] pdf)
        {
            var start = Command("lp", Job(printer, ticket));
            start.RedirectStandardInput = true;
            using var running = Process.Start(start)!;
            var said = running.StandardOutput.ReadToEndAsync();
            var wrong = running.StandardError.ReadToEndAsync();
            // One limit covers the page going in and lp finishing, so a stuck lp never leaves the window waiting.
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            try
            {
                try
                {
                    await running.StandardInput.BaseStream.WriteAsync(pdf, limit.Token);
                    running.StandardInput.Close();
                }
                // lp stopped reading, normally because it refused the job before taking the page. Its own words say why.
                catch (IOException) { }
                await running.WaitForExitAsync(limit.Token);
            }
            catch (OperationCanceledException) { running.Kill(); throw new IOException("lp did not answer."); }
            await said;
            if (running.ExitCode != 0) throw new IOException((await wrong).Trim() is { Length: > 0 } reason ? reason : "lp " + running.ExitCode);
        }
    }
}

namespace KillerFamily.Compat
{
    /// <summary>One printed sheet as a PDF page the size of the paper, the picture filling it edge to edge.</summary>
    internal static class PagePdf
    {
        /// <summary>Writes premultiplied BGRA pixels, drawn on white, as a page of <paramref name="pageWidth"/> by
        /// <paramref name="pageHeight"/> in 1/96 inch.</summary>
        internal static void Write(Stream to, byte[] bgra, int width, int height, double pageWidth, double pageHeight)
        {
            using var squeezed = new MemoryStream();
            using (var zip = new ZLibStream(squeezed, CompressionLevel.Optimal, leaveOpen: true))
            {
                byte[] row = new byte[width * 3];
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0, i = y * width * 4; x < width; x++, i += 4)
                    {
                        // Premultiplied over white: what shows through the transparent part is the paper.
                        int clear = 255 - bgra[i + 3];
                        row[x * 3] = (byte)Math.Min(255, bgra[i + 2] + clear);
                        row[x * 3 + 1] = (byte)Math.Min(255, bgra[i + 1] + clear);
                        row[x * 3 + 2] = (byte)Math.Min(255, bgra[i] + clear);
                    }
                    zip.Write(row);
                }
            }
            string w = Points(pageWidth), h = Points(pageHeight);
            byte[] draw = Encoding.ASCII.GetBytes($"q {w} 0 0 {h} 0 0 cm /Im0 Do Q\n");
            var offsets = new List<long>();
            void Text(string s) { byte[] b = Encoding.ASCII.GetBytes(s); to.Write(b); }
            long start = to.Position;
            void Begin() { offsets.Add(to.Position - start); }
            Text("%PDF-1.4\n");
            to.Write([(byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']);   // binary marker, so nothing treats the file as text
            Begin(); Text("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
            Begin(); Text("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
            Begin(); Text($"3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {w} {h}] /Resources << /XObject << /Im0 4 0 R >> >> /Contents 5 0 R >>\nendobj\n");
            Begin(); Text($"4 0 obj\n<< /Type /XObject /Subtype /Image /Width {width} /Height {height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode /Length {squeezed.Length} >>\nstream\n");
            squeezed.Position = 0; squeezed.CopyTo(to); Text("\nendstream\nendobj\n");
            Begin(); Text($"5 0 obj\n<< /Length {draw.Length} >>\nstream\n"); to.Write(draw); Text("endstream\nendobj\n");
            long xref = to.Position - start;
            var table = new StringBuilder("xref\n0 6\n0000000000 65535 f \n");
            foreach (long offset in offsets) table.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
            Text(table.ToString());
            Text($"trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        }

        /// <summary>1/96 inch in points, the way PDF counts.</summary>
        private static string Points(double dip) => Math.Round(dip * 72 / 96, 2).ToString("0.##", CultureInfo.InvariantCulture);
    }
}
