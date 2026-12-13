using System.Globalization;
using System.Text.Json;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>The app's settings by name, in one small file. The names are the Windows app's where it
    /// has the same setting.</summary>
    internal sealed class Settings
    {
        private readonly string _file;
        private readonly Dictionary<string, string> _values = [];

        private readonly Action<Exception>? _problem;

        internal Settings(string file, Action<Exception>? problem = null)
        {
            _file = file;
            _problem = problem;
            try
            {
                if (File.Exists(file)) _values = JsonSerializer.Deserialize(File.ReadAllText(file), SettingsJson.Default.DictionaryStringString) ?? [];
            }
            // A damaged settings file costs the settings, not the notes.
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        }

        internal string? this[string name]
        {
            get => _values.GetValueOrDefault(name);
            set
            {
                if (value == _values.GetValueOrDefault(name)) return;
                if (value == null) _values.Remove(name); else _values[name] = value;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                    AtomicFile.Write(_file, path => File.WriteAllText(path, JsonSerializer.Serialize(_values, SettingsJson.Default.DictionaryStringString)));
                }
                // It counts until the app ends, and the next setting that is saved takes it along.
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _problem?.Invoke(ex); }
            }
        }

        internal bool Is(string name, bool otherwise = false) => this[name] is { } value ? value == "1" : otherwise;
        internal void Set(string name, bool on) => this[name] = on ? "1" : "0";

        internal int Number(string name, int otherwise) =>
            int.TryParse(this[name], NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : otherwise;

        internal void Set(string name, int value) => this[name] = value.ToString(CultureInfo.InvariantCulture);

        /// <summary>Lets the engine use these settings. It asks for its own names only.</summary>
        internal void Serve(string dataFolder)
        {
            EngineHost.GetSetting = name => name == "DataFolder" ? dataFolder : this[name];
            EngineHost.SetSetting = (name, value) => this[name] = value;
            EngineHost.RemoveSetting = name => this[name] = null;
        }
    }

    [System.Text.Json.Serialization.JsonSerializable(typeof(Dictionary<string, string>))]
    internal sealed partial class SettingsJson : System.Text.Json.Serialization.JsonSerializerContext;
}
