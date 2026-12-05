using System.Collections;
using System.Globalization;
using System.Text.Json;
using NJsonSchema;
using NSwag;
using SchemaForge.EFCore.Generation;
using SchemaForge.EFCore.Model;
using YamlDotNet.Core;
using YamlDotNet.Serialization;

namespace SchemaForge.EFCore.Import;

/// <summary>
/// Bootstraps a <see cref="PdcDocument"/> from an OpenAPI 3.0 / Swagger 2.0 document.
/// </summary>
/// <remarks>
/// <para>Input may be JSON or YAML, supplied as text, a local file, or an HTTP(S) URL.</para>
/// <para>
/// Object schemas become entities. The importer merges <c>allOf</c> composition, materializes
/// inline object schemas as nested entities, and derives primary keys (from <c>x-key</c>
/// extensions, a conventional <c>Id</c> property, or a synthesized <c>Id</c>), unique indexes
/// (from <c>x-unique</c>), and relationships (from arrays of <c>$ref</c> and nested objects).
/// Enum schemas become PDC enums and enum-typed <c>$ref</c> properties are preserved.
/// </para>
/// </remarks>
public static class OpenApiImporter
{
    private static readonly HttpClient SharedHttpClient = new();

    /// <summary>Imports an OpenAPI/Swagger document from a JSON or YAML string.</summary>
    /// <param name="openApiText">The JSON or YAML document text.</param>
    /// <param name="namespace">The namespace assigned to the generated document.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="PdcFormatException">The input is not a valid OpenAPI/Swagger document.</exception>
    public static async Task<PdcDocument> ImportAsync(
        string openApiText,
        string @namespace = "Generated",
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(openApiText);
        if (string.IsNullOrWhiteSpace(openApiText))
            throw new PdcFormatException("The OpenAPI document is empty.");

        var json = ConvertToJson(openApiText);
        var schemaType = DetectSchemaType(json);

        OpenApiDocument document;
        try
        {
            document = await OpenApiDocument
                .FromJsonAsync(json, null, schemaType, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new PdcFormatException(
                "The document is not a valid OpenAPI 3.0 or Swagger 2.0 definition: " + ex.Message,
                ex);
        }

        if (document == null)
            throw new PdcFormatException("The OpenAPI document is empty.");

        return Import(document, @namespace);
    }

    /// <summary>Imports an OpenAPI/Swagger document from a local JSON or YAML file.</summary>
    /// <param name="path">Path to the document.</param>
    /// <param name="namespace">The namespace assigned to the generated document.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="PdcFormatException">The file cannot be read or is not a valid document.</exception>
    public static async Task<PdcDocument> ImportFromFileAsync(
        string path,
        string @namespace = "Generated",
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new PdcFormatException("No OpenAPI/Swagger input file was specified.");

        string text;
        try
        {
            text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw new PdcFormatException($"Could not read OpenAPI/Swagger document '{path}': {ex.Message}", ex);
        }

        return await ImportAsync(text, @namespace, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Imports an OpenAPI/Swagger document (JSON or YAML) from an HTTP(S) URL.</summary>
    /// <param name="url">The absolute HTTP(S) URL to download.</param>
    /// <param name="namespace">The namespace assigned to the generated document.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="PdcFormatException">The URL is invalid, cannot be downloaded, or is not a valid document.</exception>
    public static Task<PdcDocument> ImportFromUrlAsync(
        string url,
        string @namespace = "Generated",
        CancellationToken cancellationToken = default)
        => ImportFromUrlAsync(url, @namespace, SharedHttpClient, cancellationToken);

    /// <summary>Imports an OpenAPI/Swagger document from an HTTP(S) URL using a supplied client.</summary>
    /// <param name="url">The absolute HTTP(S) URL to download.</param>
    /// <param name="namespace">The namespace assigned to the generated document.</param>
    /// <param name="httpClient">The client used to download the document (useful for tests).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="PdcFormatException">The URL is invalid, cannot be downloaded, or is not a valid document.</exception>
    public static async Task<PdcDocument> ImportFromUrlAsync(
        string url,
        string @namespace,
        HttpClient httpClient,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(httpClient);

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new PdcFormatException($"'{url}' is not a valid HTTP(S) URL.");
        }

        string text;
        try
        {
            using var response = await httpClient.GetAsync(uri, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException)
        {
            throw new PdcFormatException($"Could not download OpenAPI/Swagger document '{url}': {ex.Message}", ex);
        }

        return await ImportAsync(text, @namespace, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Imports an already-parsed <see cref="OpenApiDocument"/>.</summary>
    public static PdcDocument Import(OpenApiDocument document, string @namespace = "Generated")
    {
        ArgumentNullException.ThrowIfNull(document);

        var namedSchemas = new List<KeyValuePair<string, JsonSchema>>();
        if (document.Components?.Schemas is { Count: > 0 } components)
            namedSchemas.AddRange(components);
        else if (document.Definitions is { Count: > 0 } definitions)
            namedSchemas.AddRange(definitions);

        var result = new PdcDocument { Namespace = @namespace };

        var nameBySchema = new Dictionary<JsonSchema, string>(ReferenceEqualityComparer.Instance);
        var enumNameBySchema = new Dictionary<JsonSchema, string>(ReferenceEqualityComparer.Instance);
        var usedTypeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var enumSeeds = new List<(string Name, JsonSchema Schema)>();
        var entitySeeds = new List<(string Name, JsonSchema Schema)>();

        foreach (var (name, schema) in namedSchemas)
        {
            if (string.IsNullOrWhiteSpace(name))
                continue;

            var actual = schema.ActualSchema;

            // A schema with allOf may be reported as neither an object nor an enum by
            // NJsonSchema, so treat composition as an object schema.
            if (IsEnumSchema(actual))
                enumSeeds.Add((name, actual));
            else if (IsObjectSchema(actual))
                entitySeeds.Add((name, actual));
            else
                continue;

            nameBySchema[actual] = name;
            usedTypeNames.Add(name);
        }

        foreach (var (name, schema) in enumSeeds)
            EnsureEnum(schema, name, result, enumNameBySchema);

        var entitiesByName = new Dictionary<string, PdcEntity>(StringComparer.OrdinalIgnoreCase);
        var processedSchemas = new HashSet<JsonSchema>(ReferenceEqualityComparer.Instance);
        var pendingRelationships = new List<PendingRelationship>();
        var queue = new Queue<(string Name, JsonSchema Schema)>(entitySeeds);

        while (queue.Count > 0)
        {
            var (name, seedSchema) = queue.Dequeue();
            var schema = seedSchema.ActualSchema;

            // The same schema may be reached through several references; materialize it once.
            if (!processedSchemas.Add(schema))
                continue;

            var entity = new PdcEntity { Name = name };
            var flattened = Flatten(schema);
            var propertySchemas = new Dictionary<string, JsonSchemaProperty>(StringComparer.OrdinalIgnoreCase);

            foreach (var (propertyName, propertySchema) in flattened.Properties)
            {
                var actualProperty = propertySchema.ActualSchema;
                propertySchemas[propertyName] = propertySchema;

                if (IsEnumSchema(actualProperty))
                {
                    var enumName = ReferenceName(propertySchema, nameBySchema)
                        ?? EnsureEnum(
                            actualProperty,
                            MakeUniqueName(NameNormalizer.Identifier(name + "_" + propertyName) + "Enum", usedTypeNames),
                            result,
                            enumNameBySchema);

                    entity.Properties.Add(new PdcProperty
                    {
                        Name = propertyName,
                        Type = "enum",
                        EnumType = enumName,
                        Required = IsRequired(flattened, propertyName, propertySchema),
                    });
                    continue;
                }

                if (IsArraySchema(actualProperty))
                {
                    AddArrayProperty(
                        entity,
                        name,
                        propertyName,
                        propertySchema,
                        actualProperty,
                        flattened,
                        nameBySchema,
                        enumNameBySchema,
                        usedTypeNames,
                        result,
                        queue,
                        pendingRelationships);
                    continue;
                }

                if (IsObjectSchema(actualProperty))
                {
                    // Single $ref properties to another entity are not represented as scalar
                    // columns. Inline objects become nested entities with a one-to-one link.
                    if (propertySchema.Reference == null)
                    {
                        var targetName = ReferenceName(propertySchema, nameBySchema)
                            ?? MakeUniqueName(
                                InlineEntityName(name, propertyName, actualProperty),
                                usedTypeNames);

                        queue.Enqueue((targetName, actualProperty));
                        pendingRelationships.Add(new PendingRelationship(
                            entity,
                            propertyName,
                            targetName,
                            IsCollection: false,
                            Required: IsRequired(flattened, propertyName, propertySchema)));
                    }

                    continue;
                }

                entity.Properties.Add(new PdcProperty
                {
                    Name = propertyName,
                    Type = MapScalarType(actualProperty),
                    Required = IsRequired(flattened, propertyName, propertySchema),
                    MaxLength = propertySchema.MaxLength,
                });
            }

            AssignPrimaryKey(entity, schema, propertySchemas);
            AssignUniqueIndexes(entity, flattened);
            result.Entities.Add(entity);
            entitiesByName[name] = entity;
        }

        CompleteRelationships(result, entitiesByName, pendingRelationships);

        return result;
    }

    private static void AddArrayProperty(
        PdcEntity entity,
        string entityName,
        string propertyName,
        JsonSchemaProperty propertySchema,
        JsonSchema arraySchema,
        FlattenedSchema flattened,
        IReadOnlyDictionary<JsonSchema, string> nameBySchema,
        IDictionary<JsonSchema, string> enumNameBySchema,
        HashSet<string> usedTypeNames,
        PdcDocument document,
        Queue<(string Name, JsonSchema Schema)> queue,
        ICollection<PendingRelationship> pendingRelationships)
    {
        var item = arraySchema.Item;
        var actualItem = item?.ActualSchema;
        var required = IsRequired(flattened, propertyName, propertySchema);

        if (item != null && IsEnumSchema(actualItem))
        {
            var enumName = ReferenceName(item, nameBySchema)
                ?? EnsureEnum(
                    actualItem!,
                    MakeUniqueName(NameNormalizer.Identifier(entityName + "_" + propertyName) + "Enum", usedTypeNames),
                    document,
                    enumNameBySchema);

            entity.Properties.Add(new PdcProperty
            {
                Name = propertyName,
                Type = "enum[]",
                EnumType = enumName,
                Required = required,
            });
            return;
        }

        if (item != null && IsObjectSchema(actualItem))
        {
            var targetName = ReferenceName(item, nameBySchema);

            if (targetName == null)
            {
                // Arrays of inline objects become dependent entities with a one-to-many link.
                targetName = MakeUniqueName(
                    InlineEntityName(entityName, propertyName, actualItem!),
                    usedTypeNames);
                queue.Enqueue((targetName, actualItem!));
            }

            pendingRelationships.Add(new PendingRelationship(
                entity,
                propertyName,
                targetName,
                IsCollection: true,
                Required: required));

            return;
        }

        var elementType = item == null ? "string" : MapScalarType(actualItem!);

        entity.Properties.Add(new PdcProperty
        {
            Name = propertyName,
            // An array of base64-encoded bytes is still binary; everything else becomes
            // an array of the element's CLR type (for example string[] or int[]).
            Type = elementType == "byte[]" ? "byte[]" : elementType + "[]",
            Required = required,
        });
    }

    private static void CompleteRelationships(
        PdcDocument document,
        IReadOnlyDictionary<string, PdcEntity> entitiesByName,
        IReadOnlyList<PendingRelationship> pendingRelationships)
    {
        foreach (var pending in pendingRelationships)
        {
            var source = pending.Source;
            if (!entitiesByName.TryGetValue(pending.TargetName, out var target))
                continue;

            var foreignKey = source.Name + "Id";
            var existingForeignKey = target.Properties.FirstOrDefault(
                p => string.Equals(p.Name, foreignKey, StringComparison.OrdinalIgnoreCase));

            if (existingForeignKey == null)
            {
                target.Properties.Add(new PdcProperty
                {
                    Name = foreignKey,
                    Type = PrimaryKeyType(source),
                    Required = true,
                });
            }
            else
            {
                foreignKey = existingForeignKey.Name;
            }

            source.Relationships.Add(new PdcRelationship
            {
                Type = pending.IsCollection ? "one-to-many" : "one-to-one",
                Target = target.Name,
                Navigation = pending.Navigation,
                InverseNavigation = source.Name,
                ForeignKey = { foreignKey },
                Required = pending.Required,
            });
        }
    }

    private static void AssignPrimaryKey(
        PdcEntity entity,
        JsonSchema schema,
        IReadOnlyDictionary<string, JsonSchemaProperty> propertySchemas)
    {
        var candidates = new List<string>();

        // Schema-level x-key, including keys declared on an allOf base schema.
        candidates.AddRange(ReadKeyNames(schema));

        // Property-level x-key: { "type": "string", "x-key": true }.
        foreach (var (propertyName, propertySchema) in propertySchemas)
        {
            if (FindExtension(propertySchema.ActualSchema, "x-key") is true)
                candidates.Add(propertyName);
        }

        foreach (var candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var property = entity.Properties.FirstOrDefault(
                p => string.Equals(p.Name, candidate, StringComparison.OrdinalIgnoreCase));

            if (property != null
                && !entity.PrimaryKey.Any(k => string.Equals(k, property.Name, StringComparison.OrdinalIgnoreCase)))
            {
                // EF Core treats key values as non-nullable, so a key must not inherit the
                // schema's nullability even when the property is absent from `required`.
                property.Required = true;
                entity.PrimaryKey.Add(property.Name);
            }
        }

        if (entity.PrimaryKey.Count > 0)
            return;

        // Conventional keys: Id, then <Entity>Id.
        foreach (var conventionalName in new[] { "Id", entity.Name + "Id" })
        {
            var property = entity.Properties.FirstOrDefault(
                p => string.Equals(p.Name, conventionalName, StringComparison.OrdinalIgnoreCase));

            if (property != null)
            {
                // EF Core treats key values as non-nullable, so a key must not inherit the
                // schema's nullability even when the property is absent from `required`.
                property.Required = true;
                entity.PrimaryKey.Add(property.Name);
                return;
            }
        }

        // EF Core requires a key, so synthesize one when the contract does not define any.
        var synthesizedName = "Id";
        for (var suffix = 2;
             entity.Properties.Any(p => string.Equals(p.Name, synthesizedName, StringComparison.OrdinalIgnoreCase));
             suffix++)
        {
            synthesizedName = "Id" + suffix.ToString(CultureInfo.InvariantCulture);
        }

        entity.Properties.Add(new PdcProperty
        {
            Name = synthesizedName,
            Type = "guid",
            Required = true,
        });
        entity.PrimaryKey.Add(synthesizedName);
    }

    private static void AssignUniqueIndexes(PdcEntity entity, FlattenedSchema flattened)
    {
        foreach (var property in entity.Properties)
        {
            if (flattened.Properties.TryGetValue(property.Name, out var propertySchema)
                && IsUnique(propertySchema.ActualSchema))
            {
                entity.Indexes.Add(new PdcIndex { Properties = { property.Name }, Unique = true });
            }
        }
    }

    private static string? ReferenceName(
        JsonSchema? schema,
        IReadOnlyDictionary<JsonSchema, string> nameBySchema)
    {
        if (schema?.Reference is { } reference)
        {
            if (nameBySchema.TryGetValue(reference, out var name))
                return name;
            if (nameBySchema.TryGetValue(reference.ActualSchema, out name))
                return name;
        }

        return null;
    }

    private static string EnsureEnum(
        JsonSchema schema,
        string preferredName,
        PdcDocument document,
        IDictionary<JsonSchema, string> enumNameBySchema)
    {
        var actual = schema.ActualSchema;
        if (enumNameBySchema.TryGetValue(actual, out var existing))
            return existing;

        var enumDefinition = new PdcEnum { Name = preferredName };

        foreach (var value in actual.Enumeration)
        {
            if (value is null)
                continue;

            switch (value)
            {
                case int intValue:
                    enumDefinition.Values.Add(new PdcEnumValue { Name = "Value" + intValue.ToString(CultureInfo.InvariantCulture), Value = intValue });
                    break;
                case long longValue:
                    enumDefinition.Values.Add(new PdcEnumValue { Name = "Value" + longValue.ToString(CultureInfo.InvariantCulture), Value = longValue });
                    break;
                case string stringValue when !string.IsNullOrWhiteSpace(stringValue):
                    enumDefinition.Values.Add(new PdcEnumValue { Name = stringValue });
                    break;
                case bool boolValue:
                    enumDefinition.Values.Add(new PdcEnumValue { Name = boolValue ? "True" : "False" });
                    break;
            }
        }

        document.Enums.Add(enumDefinition);
        enumNameBySchema[actual] = enumDefinition.Name;
        return enumDefinition.Name;
    }

    private static IReadOnlyList<string> ReadKeyNames(JsonSchema schema)
    {
        var extension = FindExtension(schema, "x-key");
        if (extension is string single && !string.IsNullOrWhiteSpace(single))
            return new[] { single };

        if (extension is IEnumerable many and not string)
        {
            var names = new List<string>();
            foreach (var item in many)
            {
                if (item is string name && !string.IsNullOrWhiteSpace(name))
                    names.Add(name);
            }

            return names;
        }

        return Array.Empty<string>();
    }

    private static bool IsUnique(JsonSchema schema)
        => FindExtension(schema, "x-unique") is true or "true";

    private static object? FindExtension(JsonSchema schema, string name)
    {
        var actual = schema.ActualSchema;
        var extension = Extension(actual, name);
        if (extension != null)
            return extension;

        foreach (var part in actual.AllOf)
        {
            extension = FindExtension(part, name);
            if (extension != null)
                return extension;
        }

        return null;
    }

    private static object? Extension(JsonSchema schema, string name)
        => schema.ExtensionData != null && schema.ExtensionData.TryGetValue(name, out var value) ? value : null;

    private static bool IsEnumSchema(JsonSchema? schema)
    {
        var actual = schema?.ActualSchema;
        return actual != null && (actual.IsEnumeration || actual.Enumeration.Count > 0);
    }

    private static bool IsObjectSchema(JsonSchema? schema)
    {
        var actual = schema?.ActualSchema;
        if (actual == null || IsEnumSchema(actual))
            return false;

        if (actual.Type.HasFlag(JsonObjectType.Object))
            return true;

        return actual.Type == JsonObjectType.None
            && (actual.Properties is { Count: > 0 } || actual.AllOf.Count > 0);
    }

    private static bool IsArraySchema(JsonSchema schema)
        => schema.Type.HasFlag(JsonObjectType.Array);

    private static bool IsRequired(FlattenedSchema flattened, string propertyName, JsonSchemaProperty propertySchema)
        => flattened.Required.Contains(propertyName) || propertySchema.IsRequired;

    private static string MapScalarType(JsonSchema schema)
    {
        var actual = schema.ActualSchema;
        var format = actual.Format?.Trim().ToLowerInvariant();

        if (actual.Type.HasFlag(JsonObjectType.String))
        {
            return format switch
            {
                "uuid" => "guid",
                "guid" => "guid",
                "date" => "dateTime",
                "date-time" => "dateTime",
                "byte" => "byte[]",
                "binary" => "byte[]",
                _ => "string",
            };
        }

        if (actual.Type.HasFlag(JsonObjectType.Integer))
        {
            return format switch
            {
                "int16" => "short",
                "int32" => "int",
                _ => "long",
            };
        }

        if (actual.Type.HasFlag(JsonObjectType.Number))
        {
            return format switch
            {
                "float" => "float",
                "double" => "double",
                _ => "decimal",
            };
        }

        if (actual.Type.HasFlag(JsonObjectType.Boolean))
            return "bool";

        return "string";
    }

    private static string InlineEntityName(string parentName, string propertyName, JsonSchema schema)
        => !string.IsNullOrWhiteSpace(schema.Title)
            ? schema.Title!
            : NameNormalizer.Identifier(parentName + "_" + propertyName);

    private static string MakeUniqueName(string desired, ISet<string> usedNames)
    {
        var name = desired;
        for (var suffix = 2; !usedNames.Add(name); suffix++)
            name = desired + suffix.ToString(CultureInfo.InvariantCulture);

        return name;
    }

    private static string PrimaryKeyType(PdcEntity entity)
    {
        var keyProperty = entity.Properties.FirstOrDefault(p =>
            entity.PrimaryKey.Any(k => string.Equals(k, p.Name, StringComparison.OrdinalIgnoreCase)));
        return keyProperty?.Type ?? "guid";
    }

    private static FlattenedSchema Flatten(JsonSchema schema)
    {
        var flattened = new FlattenedSchema();
        MergeSchema(schema, flattened, new HashSet<JsonSchema>(ReferenceEqualityComparer.Instance));
        return flattened;
    }

    private static void MergeSchema(
        JsonSchema schema,
        FlattenedSchema flattened,
        ISet<JsonSchema> visited)
    {
        var actual = schema.ActualSchema;
        if (!visited.Add(actual))
            return;

        // Base schemas are merged first so the derived schema can override their properties.
        foreach (var part in actual.AllOf)
            MergeSchema(part, flattened, visited);

        if (actual.Properties != null)
        {
            foreach (var (name, property) in actual.Properties)
                flattened.Properties[name] = property;
        }

        foreach (var required in actual.RequiredProperties)
            flattened.Required.Add(required);
    }

    private static string ConvertToJson(string text)
    {
        var trimmed = text.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        if (trimmed.Length > 0 && trimmed[0] is '{' or '[')
            return text;

        try
        {
            var yaml = new DeserializerBuilder().Build().Deserialize<object?>(text);
            if (yaml == null)
                throw new PdcFormatException("The OpenAPI document is empty.");

            return new SerializerBuilder().JsonCompatible().Build().Serialize(yaml);
        }
        catch (YamlException ex)
        {
            throw new PdcFormatException(
                "The document is not valid JSON or YAML: " + ex.Message,
                ex);
        }
    }

    private static SchemaType DetectSchemaType(string json)
    {
        try
        {
            using var parsed = JsonDocument.Parse(json);
            if (parsed.RootElement.ValueKind == JsonValueKind.Object
                && parsed.RootElement.TryGetProperty("swagger", out _))
            {
                return SchemaType.Swagger2;
            }
        }
        catch (JsonException)
        {
            // Let NSwag produce the detailed parse error below.
        }

        return SchemaType.OpenApi3;
    }

    private sealed class FlattenedSchema
    {
        public Dictionary<string, JsonSchemaProperty> Properties { get; } = new(StringComparer.OrdinalIgnoreCase);

        public HashSet<string> Required { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed record PendingRelationship(
        PdcEntity Source,
        string Navigation,
        string TargetName,
        bool IsCollection,
        bool Required);
}
