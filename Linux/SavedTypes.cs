using System.Text.Json.Serialization;
namespace KillerFamily.Compat;

/// <summary>Every type the shared interface files save as JSON. Native builds cannot work these out at run time.</summary>
[JsonSerializable(typeof(Dictionary<string, string>))]
internal sealed partial class SavedTypes : JsonSerializerContext;
