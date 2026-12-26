using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameStudio.Components.Model;

/// <summary>
/// Reads and writes a <see cref="ComponentId"/> as its string value.
/// </summary>
public sealed class ComponentIdJsonConverter : JsonConverter<ComponentId>
{
    /// <inheritdoc />
    public override ComponentId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var value = reader.GetString();
        if (!ComponentId.TryParse(value, out var id))
        {
            throw new JsonException($"'{value}' is not a valid component id.");
        }

        return id;
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, ComponentId value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.Value);
    }
}

/// <summary>
/// Reads and writes a <see cref="ComponentVersion"/> as its canonical
/// string form.
/// </summary>
public sealed class ComponentVersionJsonConverter : JsonConverter<ComponentVersion>
{
    /// <inheritdoc />
    public override ComponentVersion Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var text = reader.GetString();
        if (!ComponentVersion.TryParse(text, out var version))
        {
            throw new JsonException($"'{text}' is not a valid semantic version.");
        }

        return version;
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, ComponentVersion value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.ToString());
    }
}

/// <summary>
/// Options shared by every component-subsystem JSON document: camelCase,
/// string enums and the component identifier and version converters.
/// </summary>
public static class ComponentJson
{
    /// <summary>Gets the shared serializer options.</summary>
    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            Converters = { new JsonStringEnumConverter(), new ComponentIdJsonConverter(), new ComponentVersionJsonConverter() },
        };

        return options;
    }
}
