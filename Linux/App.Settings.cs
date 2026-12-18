namespace KillerNotes;

/// <summary>
/// The settings the Windows app keeps under Software\KillerNotes\Settings, kept here in the phone app's
/// settings file, under the same names, in the user's config folder.
/// </summary>
public partial class App
{
    private static readonly Screens.Settings Store = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "KillerNotes", "settings.json"));

    internal static string? GetSetting(string name) => Store[name];
    internal static void SetSetting(string name, string value) => Store[name] = value;
    internal static void RemoveSetting(string name) => Store[name] = null;
}
