using System.Text.Json;
using System.Text.Json.Serialization;
using CoreOne.Operations;

namespace CoreOne.Converters;

public sealed class OperationSystemJsonConverter : JsonConverter<IOperation>
{
    private static readonly Dictionary<string, Type> OperationTypes = new(StringComparer.Ordinal) {
        ["availableField"] = typeof(AvailableField),
        ["filterBy"] = typeof(FilterBy),
        ["orderBy"] = typeof(OrderBy),
        ["singleOrderBy"] = typeof(SingleOrderBy)
    };

    private static readonly Dictionary<Type, string> OperationNames = OperationTypes.ToDictionary(p => p.Value, p => p.Key);

    public override IOperation Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        if (!root.TryGetProperty("$type", out var typeProperty)
            || typeProperty.ValueKind != JsonValueKind.String
            || !OperationTypes.TryGetValue(typeProperty.GetString()!, out var operationType))
            throw new JsonException("Unknown operation type discriminator.");

        return (IOperation?)root.Deserialize(operationType, options)
            ?? throw new JsonException("The operation payload deserialized to null.");
    }

    public override void Write(Utf8JsonWriter writer, IOperation value, JsonSerializerOptions options)
    {
        if (!OperationNames.TryGetValue(value.GetType(), out var typeName))
            throw new JsonException($"Unsupported operation type '{value.GetType()}'.");

        var element = JsonSerializer.SerializeToElement(value, value.GetType(), options);
        writer.WriteStartObject();
        writer.WriteString("$type", typeName);
        foreach (var property in element.EnumerateObject())
            property.WriteTo(writer);
        writer.WriteEndObject();
    }
}
