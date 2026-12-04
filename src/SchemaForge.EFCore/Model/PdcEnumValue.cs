using System.Text.Json;
using System.Text.Json.Serialization;

namespace SchemaForge.EFCore.Model;

/// <summary>A single member of a <see cref="PdcEnum"/>.</summary>
[JsonConverter(typeof(PdcEnumValueJsonConverter))]
public sealed class PdcEnumValue
{
    /// <summary>The C# member name.</summary>
    public string Name { get; set; } = "";

    /// <summary>The optional explicit numeric value. When omitted, the member is auto-assigned.</summary>
    public long? Value { get; set; }
}

/// <summary>
/// Accepts a PDC enum value either as a plain JSON string (<c>"Draft"</c>) or as an
/// object with an optional numeric value (<c>{ "name": "Draft", "value": 1 }</c>).
/// </summary>
public sealed class PdcEnumValueJsonConverter : JsonConverter<PdcEnumValue>
{
    /// <inheritdoc />
    public override PdcEnumValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
            return new PdcEnumValue { Name = reader.GetString() ?? "" };

        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException("A PDC enum value must be a string or an object with 'name' and optional 'value' members.");

        var name = "";
        long? value = null;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
                break;
            if (reader.TokenType != JsonTokenType.PropertyName)
                continue;

            var property = reader.GetString();
            reader.Read();

            if (string.Equals(property, "name", StringComparison.OrdinalIgnoreCase))
            {
                if (reader.TokenType != JsonTokenType.String)
                    throw new JsonException("The 'name' member of a PDC enum value must be a string.");
                name = reader.GetString() ?? "";
            }
            else if (string.Equals(property, "value", StringComparison.OrdinalIgnoreCase))
            {
                if (reader.TokenType == JsonTokenType.Null)
                    value = null;
                else if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out var parsed))
                    value = parsed;
                else
                    throw new JsonException("The 'value' member of a PDC enum value must be a 64-bit integer.");
            }
            else
            {
                throw new JsonException($"Unknown member '{property}' on a PDC enum value.");
            }
        }

        return new PdcEnumValue { Name = name, Value = value };
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, PdcEnumValue value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("name", value.Name);
        if (value.Value.HasValue)
            writer.WriteNumber("value", value.Value.Value);
        writer.WriteEndObject();
    }
}
