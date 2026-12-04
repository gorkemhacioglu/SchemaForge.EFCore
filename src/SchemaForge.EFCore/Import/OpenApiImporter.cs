using NJsonSchema;
using NSwag;
using SchemaForge.EFCore.Model;

namespace SchemaForge.EFCore.Import;

/// <summary>
/// Bootstraps a <see cref="PdcDocument"/> from an OpenAPI 3.0 / Swagger 2.0 document using NSwag.
/// Object schemas become entities; primary keys (from <c>x-key</c> or a conventional <c>Id</c>
/// property), unique indexes (from <c>x-unique</c>), and unambiguous <c>array of $ref</c>
/// one-to-many relationships are derived automatically.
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

        var schemaByName = new Dictionary<string, JsonSchema>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, schema) in schemas)
        {
            if (schema.Type != JsonObjectType.Object || schema.IsEnumeration)
                continue;
            schemaByName[name] = schema;
        }

        var nameBySchema = new Dictionary<JsonSchema, string>(ReferenceEqualityComparer.Instance);
        foreach (var (name, schema) in schemaByName)
            nameBySchema[schema] = name;

        foreach (var (name, schema) in schemaByName)
        {
            var entity = new PdcEntity { Name = name };

            foreach (var (propertyName, propertySchema) in schema.Properties ?? new Dictionary<string, JsonSchemaProperty>())
            {
                if (propertySchema.Reference != null || IsArrayOfReferences(propertySchema))
                    continue; // A reference to another entity, handled as a relationship below.

                entity.Properties.Add(new PdcProperty
                {
                    Name = propertyName,
                    Type = MapSchemaType(propertySchema),
                    Required = propertySchema.IsRequired,
                    MaxLength = propertySchema.MaxLength,
                });
            }

            AssignPrimaryKey(entity, schema);
            AssignUniqueIndexes(entity, schema);

            result.Entities.Add(entity);
        }

        foreach (var (name, schema) in schemaByName)
        {
            var entity = result.Entities.First(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));

            foreach (var (propertyName, propertySchema) in schema.Properties ?? new Dictionary<string, JsonSchemaProperty>())
            {
                if (!IsArrayOfReferences(propertySchema))
                    continue;

                var target = ReferenceName(propertySchema.Item, nameBySchema);
                if (target == null)
                    continue;

                var targetEntity = result.Entities.FirstOrDefault(e => string.Equals(e.Name, target, StringComparison.OrdinalIgnoreCase));
                if (targetEntity == null)
                    continue;

                var foreignKey = entity.Name + "Id";
                if (!targetEntity.Properties.Any(p => string.Equals(p.Name, foreignKey, StringComparison.OrdinalIgnoreCase)))
                {
                    targetEntity.Properties.Add(new PdcProperty
                    {
                        Name = foreignKey,
                        Type = PrimaryKeyType(entity),
                        Required = true,
                    });
                }

                entity.Relationships.Add(new PdcRelationship
                {
                    Type = "one-to-many",
                    Target = target,
                    Navigation = propertyName,
                    InverseNavigation = entity.Name,
                    ForeignKey = { foreignKey },
                });
            }
        }

        return result;
    }

    private static void AssignPrimaryKey(PdcEntity entity, JsonSchema schema)
    {
        foreach (var key in ReadKeyNames(schema))
            if (entity.Properties.Any(p => string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase)))
                entity.PrimaryKey.Add(key);

        if (entity.PrimaryKey.Count == 0)
        {
            var id = entity.Properties.FirstOrDefault(p => string.Equals(p.Name, "Id", StringComparison.OrdinalIgnoreCase));
            if (id != null)
                entity.PrimaryKey.Add(id.Name);
        }
    }

    private static void AssignUniqueIndexes(PdcEntity entity, JsonSchema schema)
    {
        foreach (var property in entity.Properties)
        {
            if (schema.Properties != null
                && schema.Properties.TryGetValue(property.Name, out var propertySchema)
                && IsUnique(propertySchema))
            {
                entity.Indexes.Add(new PdcIndex { Properties = { property.Name }, Unique = true });
            }
        }
    }

    private static IReadOnlyList<string> ReadKeyNames(JsonSchema schema)
    {
        var extension = Extension(schema, "x-key");
        if (extension is string single && !string.IsNullOrWhiteSpace(single))
            return new[] { single };
        if (extension is IEnumerable<object> many)
            return many.OfType<string>().Where(static s => !string.IsNullOrWhiteSpace(s)).ToArray();
        return Array.Empty<string>();
    }

    private static bool IsUnique(JsonSchema schema)
        => Extension(schema, "x-unique") is true;

    private static object? Extension(JsonSchema schema, string name)
        => schema.ExtensionData != null && schema.ExtensionData.TryGetValue(name, out var value) ? value : null;

    private static bool IsArrayOfReferences(JsonSchema schema)
        => schema.Type == JsonObjectType.Array && schema.Item?.Reference != null;

    private static string? ReferenceName(JsonSchema? schema, IReadOnlyDictionary<JsonSchema, string> nameBySchema)
    {
        var reference = schema?.Reference;
        if (reference == null)
            return null;
        return nameBySchema.TryGetValue(reference, out var name) ? name : null;
    }

    private static string PrimaryKeyType(PdcEntity entity)
    {
        var keyProperty = entity.Properties.FirstOrDefault(p =>
            entity.PrimaryKey.Any(k => string.Equals(k, p.Name, StringComparison.OrdinalIgnoreCase)));
        return keyProperty?.Type ?? "guid";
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
