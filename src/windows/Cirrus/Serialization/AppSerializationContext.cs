using System.Text.Json.Serialization;

namespace Cirrus.Serialization;

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(int?))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(DateTimeOffset))]
[JsonSerializable(typeof(DateTimeOffset?))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(Utilities.Primitives.KeyboardShortcut[]))]
public partial class AppSerializationContext : JsonSerializerContext;