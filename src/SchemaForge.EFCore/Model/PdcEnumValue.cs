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

        var name = "";
        long? value = null;

        if (reader.TokenType == JsonTokenType.StartObject)
        {
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndObject)
                    break;
                if (reader.TokenType != JsonTokenType.PropertyName)
                    continue;

                var property = reader.GetString();
                reader.Read();

                if (string.Equals(property, "name", StringComparison.OrdinalIgnoreCase))
                    name = reader.GetString() ?? "";
                else if (string.Equals(property, "value", StringComparison.OrdinalIgnoreCase) && reader.TokenType == JsonTokenType.Number)
                    value = reader.TryGetInt64(out var parsed) ? parsed : null;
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
