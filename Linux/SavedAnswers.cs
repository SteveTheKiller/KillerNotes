using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using KillerNotes.Cli;
using KillerNotes.Services;
using KillerNotes.Shell;

namespace KillerNotes;

/// <summary>
/// .NET's serializer for data contracts, as KillerNotes.Cli\Program.cs and Services\VaultExporter.cs call it. The real
/// one works its types out at run time, which a native build cannot do: it fails on every list. This one answers from
/// <see cref="AnswerTypes"/>, under the same names, so Windows and Linux read each other's files. Being in this
/// namespace, it is found before the one those files import.
/// </summary>
internal sealed class DataContractJsonSerializer(Type type)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        TypeInfoResolver = AnswerTypes.Default.WithAddedModifier(LeaveOutWhatIsMissing),
        // Every contract name is the member's own with a small first letter.
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        IncludeFields = true,   // the export manifest is made of fields
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // A type missing from the list below throws here.
    private readonly JsonTypeInfo _info = Options.GetTypeInfo(type);

    public void WriteObject(Stream stream, object? value)
    {
        using var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = Options.Encoder });
        System.Text.Json.JsonSerializer.Serialize(json, value, _info);
    }

    public object? ReadObject(Stream stream) => System.Text.Json.JsonSerializer.Deserialize(stream, _info);

    /// <summary>The contracts that have EmitDefaultValue off: an answer names only what the command gave back, and a
    /// note's list entry leaves out only what it says.</summary>
    private static void LeaveOutWhatIsMissing(JsonTypeInfo info)
    {
        if (info.Type == typeof(NoteSummary)) info.Properties.Single(p => p.Name == "snippet").ShouldSerialize = static (_, value) => value != null;
        if (info.Type != typeof(McpCommandResult) && info.Type != typeof(McpActionResult)) return;
        foreach (var property in info.Properties) property.ShouldSerialize = static (_, value) => value is not (null or 0L);
    }
}

/// <summary>Every type the command line answers with, its pipe carries, or an export lists.</summary>
[JsonSourceGenerationOptions(IncludeFields = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(McpRequest))]
[JsonSerializable(typeof(McpResponse))]
[JsonSerializable(typeof(List<NoteSummary>))]
[JsonSerializable(typeof(Cli.NoteContent), TypeInfoPropertyName = "CliNoteContent")]
[JsonSerializable(typeof(List<NamedItem>))]
[JsonSerializable(typeof(List<NoteLink>))]
[JsonSerializable(typeof(List<NoteVersion>))]
[JsonSerializable(typeof(VaultStats))]
[JsonSerializable(typeof(McpActionResult))]
[JsonSerializable(typeof(McpCommandResult))]
[JsonSerializable(typeof(VaultManifest))]
internal sealed partial class AnswerTypes : JsonSerializerContext;
