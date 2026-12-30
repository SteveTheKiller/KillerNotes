using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace KillerNotes.Screens
{
    /// <summary>The app's texts in one language: the Windows app's own, then those only a phone needs.
    /// What a language leaves out is in English.</summary>
    internal sealed partial class Words
    {
        /// <summary>The name a language is saved under (the Windows app's Locale), and its file.</summary>
        internal static readonly (string Name, string File)[] Languages =
        [
            ("EnUS", "en-US"), ("Ar", "ar"), ("Bn", "bn"), ("CsCZ", "cs-CZ"), ("De", "de-DE"), ("Es", "es"), ("FaIR", "fa-IR"), ("Fr", "fr-FR"),
            ("HeIL", "he-IL"), ("HiIN", "hi-IN"), ("HuHU", "hu-HU"), ("IdID", "id-ID"), ("ItIT", "it-IT"), ("JaJP", "ja-JP"), ("KkKZ", "kk-KZ"),
            ("KoKR", "ko-KR"), ("NbNO", "nb-NO"), ("NlNL", "nl-NL"), ("PlPL", "pl-PL"), ("PtBR", "pt-BR"), ("RuRU", "ru-RU"), ("SlSI", "sl-SI"), ("SvSE", "sv-SE"),
            ("ThTH", "th-TH"), ("TrTR", "tr-TR"), ("UkUA", "uk-UA"), ("UrPK", "ur-PK"), ("ViVN", "vi-VN"), ("ZhCN", "zh-CN"), ("ZhTW", "zh-TW"),
        ];

        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";
        private readonly Dictionary<string, string> _texts = [];

        internal Words(string language)
        {
            var (name, file) = Languages.FirstOrDefault(l => l.Name == language, Languages[0]);
            (Language, Tag) = (name, file);
            foreach (string one in file == "en-US" ? [file] : new[] { "en-US", file })
            {
                Read("Strings/" + one + ".xaml", _texts, _computer);
                Read("PhoneStrings/" + one + ".xaml", _texts);
            }
        }

        private readonly Dictionary<string, string> _computer = [];

        /// <summary>What a computer says where a phone usually says something else.</summary>
        internal string OnComputer(string key, params object[] values) => string.Format(CultureInfo.InvariantCulture, _computer.GetValueOrDefault("Str_" + key, key), values);

        internal string Language { get; }

        /// <summary>The language as the system knows it, such as de-DE.</summary>
        internal string Tag { get; }

        internal bool IsRightToLeft => Tag is "ar" or "he-IL" or "fa-IR" or "ur-PK";

        internal string this[string key] => _texts.GetValueOrDefault("Str_" + key, key);

        /// <summary>The same for a key as the engine writes it, with Str_ before it.</summary>
        internal string Whole(string key) => _texts.GetValueOrDefault(key, key);

        internal string Of(string key, params object[] values) => string.Format(CultureInfo.InvariantCulture, this[key], values);

        /// <summary>A tool's name without the desktop's shortcut and whatever explains the mouse after it:
        /// "Bold (Ctrl+B)" is "Bold".</summary>
        internal string Name(string key) => Regex.Replace(this[key], @"\s*[(（].*$", "", RegexOptions.Singleline);

        /// <summary>Why a note cannot be changed, for whoever tries. Empty when it can be.</summary>
        internal string Reason(OpenNote note) => note.Why switch
        {
            OpenNote.State.InTrash => this["St_InTrash"],
            OpenNote.State.DatabaseReadOnly => Of("St_ReadOnly", Services.NoteStore.ReadOnlyOwner ?? "?"),
            OpenNote.State.OldAttachments => this["Phone_OldAttachments"],
            OpenNote.State.Unreadable => Of("St_NoteLoadFailed", note.Problem),
            _ => "",
        };

        internal IReadOnlyCollection<string> Keys => _texts.Keys;

        /// <summary>What a language calls itself.</summary>
        internal static string NameOf(string file)
        {
            string name = CultureInfo.GetCultureInfo(file).NativeName;
            return name.Length == 0 ? file : char.ToUpper(name[0], CultureInfo.GetCultureInfo(file)) + name[1..];
        }

        /// <summary>The language to start in: the phone's own, or English.</summary>
        internal static string For(CultureInfo culture)
        {
            string two = culture.TwoLetterISOLanguageName;
            if (two == "zh")
                return culture.Name.Contains("Hant", StringComparison.OrdinalIgnoreCase) || culture.Name.EndsWith("-TW", StringComparison.OrdinalIgnoreCase)
                    || culture.Name.EndsWith("-HK", StringComparison.OrdinalIgnoreCase) || culture.Name.EndsWith("-MO", StringComparison.OrdinalIgnoreCase) ? "ZhTW" : "ZhCN";
            two = two switch { "iw" => "he", "in" => "id", "no" or "nn" => "nb", _ => two };   // older codes some systems still report
            return Languages.FirstOrDefault(l => l.File.Split('-')[0] == two, Languages[0]).Name;
        }

        private static void Read(string file, params Dictionary<string, string>[] into)
        {
            using var stream = typeof(Words).Assembly.GetManifestResourceStream(file);
            if (stream == null) return;
            foreach (var element in XDocument.Load(stream, LoadOptions.PreserveWhitespace).Root!.Elements())
            {
                if ((string?)element.Attribute(X + "Key") is not { } key || element.Name.LocalName != "String") continue;
                bool whole = (string?)element.Attribute(XNamespace.Xml + "space") == "preserve";
                string text = whole ? element.Value : Regex.Replace(element.Value.Trim(), @"[ \t\r\n]*\r?\n[ \t\r\n]*", " ");
                text = string.Join('\n', text.Split('\n').Select(Ended));
                foreach (var texts in into) texts[key] = text;
            }
        }

        /// <summary>
        /// Avalonia puts the sign that ends a right-to-left line on the right of a name or a number that's filled in. A mark in front of
        /// it that nobody sees brings it to the left. The Linux app does the same (Ended in Linux/Kit/Compat/SystemWindows.cs).
        /// </summary>
        private static string Ended(string line)
        {
            int end = line.TrimEnd('.', '…', ':', ';', ',', '!', '?', '"', '\'', '\u201D', '\u2019', '\u00BB').Length, last = end - 1;
            while (last >= 0 && line[last] != '}' && char.IsPunctuation(line[last])) last--;
            return last >= 0 && end < line.Length && (line[last] == '}' || char.IsAsciiLetterOrDigit(line[last])) && RightToLeft().IsMatch(line) ? line.Insert(end, "\u200F") : line;
        }
        [GeneratedRegex("[\u0590-\u08FF\uFB1D-\uFDFF\uFE70-\uFEFC]")]
        private static partial Regex RightToLeft();

        /// <summary>A date or time that's written the same way everywhere, such as 2026-12-30 18:45. In a right-to-left app its parts would change places.</summary>
        internal string InOrder(string time) => IsRightToLeft ? "\u200E" + time + "\u200E" : time;

        /// <summary>A date or time as the phone's region writes it. One that's written from right to left is right already.</summary>
        internal string OfRegion(string time) => CultureInfo.CurrentCulture.TextInfo.IsRightToLeft ? time : InOrder(time);
    }
}
