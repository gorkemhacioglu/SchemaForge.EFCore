using NJsonSchema;
using NSwag;
using SchemaForge.EFCore.Model;

namespace SchemaForge.EFCore.Import;

/// <summary>
/// Bootstraps a <see cref="PdcDocument"/> from an OpenAPI 3.0 / Swagger 2.0 document using NSwag.
/// Object schemas become entities; keys, indexes, and relationships are left for the author to add.
/// </summary>
public static class OpenApiImporter
{
    /// <summary>Imports an OpenAPI/Swagger document from a JSON string.</summary>
    public static async Task<PdcDocument> ImportAsync(string openApiJson, string @namespace = "Generated")
    {
        var document = await OpenApiDocument.FromJsonAsync(openApiJson).ConfigureAwait(false);
        return Import(document, @namespace);
    }

    /// <summary>Imports an already-parsed <see cref="OpenApiDocument"/>.</summary>
    public static PdcDocument Import(OpenApiDocument document, string @namespace = "Generated")
    {
        ArgumentNullException.ThrowIfNull(document);

        var schemas = new List<KeyValuePair<string, JsonSchema>>();
        if (document.Components?.Schemas is { Count: > 0 } components)
            schemas.AddRange(components);
        else if (document.Definitions is { Count: > 0 } definitions)
            schemas.AddRange(definitions);

        var result = new PdcDocument { Namespace = @namespace };

        foreach (var (name, schema) in schemas)
        {
            if (schema.Type != JsonObjectType.Object || schema.IsEnumeration)
                continue;

            var entity = new PdcEntity { Name = name };
            foreach (var (propertyName, propertySchema) in schema.Properties ?? new Dictionary<string, JsonSchemaProperty>())
            {
                entity.Properties.Add(new PdcProperty
                {
                    Name = propertyName,
                    Type = MapSchemaType(propertySchema),
                    Required = propertySchema.IsRequired,
                    MaxLength = propertySchema.MaxLength,
                });
            }

            result.Entities.Add(entity);
        }

        return result;
    }

    private static string MapSchemaType(JsonSchema schema)
    {
        return schema.Type switch
        {
            JsonObjectType.String when string.Equals(schema.Format, "date-time", StringComparison.OrdinalIgnoreCase) => "dateTime",
            JsonObjectType.String => "string",
            JsonObjectType.Integer when string.Equals(schema.Format, "int32", StringComparison.OrdinalIgnoreCase) => "int",
            JsonObjectType.Integer => "long",
            JsonObjectType.Number when schema.Format is "float" or "double" => "double",
            JsonObjectType.Number => "decimal",
            JsonObjectType.Boolean => "bool",
            JsonObjectType.Array => "byte[]",
            _ => "string",
        };
    }
}
