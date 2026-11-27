using System.Text.Json;
using System.Text.Json.Serialization;

namespace CoreOne.Converters;

public sealed class VersionSystemJsonConverter : JsonConverter<Version>
{
    public override Version? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var value = reader.GetString();
        return value is not null && Version.TryParse(value, out var version)
            ? version
            : throw new JsonException($"Unable to parse version '{value}'.");
    }

    public override void Write(Utf8JsonWriter writer, Version value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
