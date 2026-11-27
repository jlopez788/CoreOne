using System.Text;
using System.Text.Json;

namespace CoreOne;

public partial class Utility
{
    /// <summary>
    /// Gets the default JSON serializer used by CoreOne APIs that accept the <see cref="ISerializer"/> contract.
    /// </summary>
    public static ISerializer DefaultSerializer { get; } = SystemTextJsonService.Instance;
    public static JsonSerializerOptions JsonSettings { get; private set; } = default!;

    public static object? Deserialize(Type type, string? content)
    {
        InitializeSettings();
        return !string.IsNullOrEmpty(content) ? type == Types.String ? content : JsonSerializer.Deserialize(content!, type, JsonSettings) : null;
    }

    public static T? DeserializeObject<T>(string? jsonContent)
    {
        InitializeSettings();
        return !string.IsNullOrEmpty(jsonContent) ? jsonContent is T value ? value : JsonSerializer.Deserialize<T>(jsonContent!, JsonSettings) : default;
    }

    public static IResult<T> DeserializeObject<T>(Stream stream)
    {
        InitializeSettings();
        try
        {
            using var reader = new StreamReader(stream);
            var model = JsonSerializer.Deserialize<T>(reader.ReadToEnd(), JsonSettings);
            return new Result<T>(model);
        }
        catch (Exception ex)
        {
            return Result.FromException<T>(ex);
        }
    }

    public static void InitializeSettings()
    {
        if (JsonSettings == null)
        {// Initialize
            UseSettings(null);
        }
    }

    public static string Serialize<T>(T? entity, bool prettyPrint = false)
    {
        InitializeSettings();
        return entity is not null ? JsonSerializer.Serialize(entity, typeof(T), GetSettings(prettyPrint)) : string.Empty;
    }

    public static IResult SerializeToStream<T>(T entity, Stream stream, Encoding? encoding = null, bool prettyPrint = false)
    {
        var result = Result.Ok;
        InitializeSettings();
        try
        {
            encoding ??= Encoding.UTF8;

            using var writer = new StreamWriter(stream, encoding);
            var json = JsonSerializer.Serialize(entity, entity?.GetType() ?? typeof(T), GetSettings(prettyPrint));
            writer.Write(json);
        }
        catch (Exception ex) { result = Result.FromException(ex); }
        return result;
    }

    public static void UseSettings(JsonSerializerOptions? settings = null)
    {
        JsonSettings = settings ?? SystemTextJsonSettings.Default;
    }

    private static JsonSerializerOptions GetSettings(bool prettyPrint) => prettyPrint
        ? new JsonSerializerOptions(JsonSettings) { WriteIndented = true }
        : JsonSettings;
}