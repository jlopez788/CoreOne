using System.Text.Json;
using System.Text.Json.Serialization;
using CoreOne.Converters;

namespace CoreOne.Models;

public static class SystemTextJsonSettings
{
    public static readonly JsonSerializerOptions Default = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            ReferenceHandler = ReferenceHandler.IgnoreCycles
        };
        options.Converters.Add(new JsonStringEnumConverter());
        options.Converters.Add(new DateTimeSystemJsonConverter());
        options.Converters.Add(new FileSizeConverter.SystemJsonConverter());
        options.Converters.Add(new TypeKeyConverter.SystemJsonConverter());
        options.Converters.Add(new OperationSystemJsonConverter());
        options.Converters.Add(new TypeSystemJsonConverter());
        options.Converters.Add(new ObjectSystemJsonConverter());
        options.Converters.Add(new VersionSystemJsonConverter());
        return options;
    }
}
