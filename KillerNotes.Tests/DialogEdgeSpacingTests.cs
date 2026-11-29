using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace KillerNotes.Tests
{
    // The app's own dialogs sit 8 px from the window's sides, at most 8 px under the title bar, and the button row
    // sits at most 8 px from the bottom with no more than 8 px between it and the body (Steve 2026-11-28). The
    // pickers keep the kit picker layout, and the confirm dialog takes the kit's ConfirmBodyMargin.
    public sealed class DialogEdgeSpacingTests
    {
        private static readonly string[] Exempt = { "MainWindow.xaml", "FileDialog.xaml", "FolderPickerDialog.xaml", "ConfirmDialog.xaml" };

        [Fact]
        public void DialogsSitEightFromTheEdges()
        {
            var wrong = new List<string>();
            string root = Root();
            foreach (string path in Directory.GetFiles(root, "*.xaml", SearchOption.AllDirectories))
            {
                string rel = path.Substring(root.Length + 1);
                if (rel.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj" or "scratch")) continue;
                if (Exempt.Contains(Path.GetFileName(path))) continue;
                XDocument doc = XDocument.Load(path);
                if (doc.Root?.Name.LocalName != "Window") continue;
                foreach (XElement parent in doc.Descendants().Where(e => e.Elements().Any(c => c.Attribute("Grid.Row") != null)))
                {
                    double bodyBottom = 0, buttonsTop = 0;
                    foreach (XElement row in parent.Elements())
                    {
                        // Only the rows that carry the side inset: inner rows with no side margin aren't the edge.
                        if (!Inset((string?)row.Attribute("Margin"), out double l, out double t, out double r, out double b) || l != r || l <= 0) continue;
                        string? n = (string?)row.Attribute("Grid.Row");
                        if (l > 8) wrong.Add($"{rel}: row {n} sits {l} px from the sides");
                        if (n == "1")
                        {
                            if (t > 8) wrong.Add($"{rel}: the body sits {t} px under the title bar");
                            bodyBottom = Math.Max(bodyBottom, b);
                        }
                        if (n == "2")
                        {
                            if (b > 8) wrong.Add($"{rel}: the buttons sit {b} px above the bottom");
                            buttonsTop = Math.Max(buttonsTop, t);
                        }
                    }
                    if (bodyBottom + buttonsTop > 8) wrong.Add($"{rel}: {bodyBottom + buttonsTop} px between the body and the buttons");
                }
            }
            Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
        }

        private static bool Inset(string? margin, out double l, out double t, out double r, out double b)
        {
            l = t = r = b = 0;
            if (string.IsNullOrWhiteSpace(margin) || margin!.StartsWith("{", StringComparison.Ordinal)) return false;
            var v = new List<double>();
            foreach (string part in margin.Split(','))
            {
                if (!double.TryParse(part.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) return false;
                v.Add(d);
            }
            switch (v.Count)
            {
                case 1: l = t = r = b = v[0]; return true;
                case 2: l = r = v[0]; t = b = v[1]; return true;
                case 4: l = v[0]; t = v[1]; r = v[2]; b = v[3]; return true;
                default: return false;
            }
        }

        private static string Root()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "KillerNotes.csproj"))) return dir.FullName;
            throw new InvalidOperationException("KillerNotes.csproj was not found above the test output.");
        }
    }
}
