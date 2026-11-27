using System.Text;
using System.Text.Json;
using CoreOne.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CoreOne.Services;

[Service(ServiceLifetime.Singleton)]
public class SystemTextJsonService(JsonSerializerOptions? options) : ISerializer
{
    public static readonly SystemTextJsonService Instance = new(null);
    public string ContentType { get; set; } = "application/json";
    public Encoding Encoding { get; set; } = Encoding.UTF8;
    public JsonSerializerOptions Options { get; } = options ?? SystemTextJsonSettings.Default;

    public IResult<object> Deserialize(byte[]? data, Type objectType)
    {
        try
        {
            if (data?.Length > 0)
            {
                var content = Encoding.GetString(data);
                return new Result<object>(JsonSerializer.Deserialize(content, objectType, Options));
            }
            return new Result<object>(null);
        }
        catch (Exception ex)
        {
            return Result.FromException<object>(ex);
        }
    }

    public async Task<IResult<object>> DeserializeAsync(Stream stream, Type objectType, CancellationToken cancellationToken = default)
    {
        try
        {
            using var reader = new StreamReader(stream, Encoding);
            var content = await reader.ReadToEndAsync().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return new Result<object>(JsonSerializer.Deserialize(content, objectType, Options));
        }
        catch (Exception ex)
        {
            return Result.FromException<object>(ex);
        }
    }

    public byte[] Serialize(object? model, Type? objectType = null)
    {
        var content = JsonSerializer.Serialize(model, objectType ?? model?.GetType() ?? typeof(object), Options);
        return Encoding.GetBytes(content);
    }
}
