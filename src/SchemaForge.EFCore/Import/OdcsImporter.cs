using System.Collections;
using System.Globalization;
using System.Text.RegularExpressions;
using SchemaForge.EFCore.Generation;
using SchemaForge.EFCore.Model;
using YamlDotNet.Core;
using YamlDotNet.Serialization;

namespace SchemaForge.EFCore.Import;

/// <summary>
/// Bootstraps a <see cref="PdcDocument"/> from a Bitol Open Data Contract Standard (ODCS)
/// v3.x YAML document.
/// </summary>
/// <remarks>
/// <para>
/// Only the <c>schema</c> section is imported; every other ODCS section (servers, quality,
/// pricing, team, SLA, and so on) is ignored. Schema objects with <c>physicalType</c>
/// <c>table</c> or <c>view</c> (or no physical type) become entities; topics and files are
/// skipped.
/// </para>
/// <para>
/// Properties become scalar PDC properties. <c>logicalType</c> selects the PDC type, with
/// <c>physicalType</c> supplying length/precision hints and a fallback when the logical type
/// is absent. <c>primaryKey</c> plus <c>primaryKeyPosition</c> produce ordered primary keys
/// (a conventional <c>Id</c>/<c>&lt;Entity&gt;Id</c> property is promoted when no key is
/// declared, and a <c>guid</c> <c>Id</c> is synthesized when no candidate exists).
/// <c>required</c> and <c>unique</c> map directly. Schema-level and property-level
/// <c>foreignKey</c> relationships (scalar or composite) become one-to-many PDC
/// relationships; references that cannot be resolved (external files or undefined targets)
/// are skipped. Foreign keys must target the full primary key: composite pairs are reordered
/// to match <c>primaryKeyPosition</c>, a property-level relationship that only restates part
/// of a composite schema-level relationship is folded into it, and targets outside the
/// primary key are rejected because PDC has no alternate-key support.
/// </para>
/// <para>
/// Nested <c>object</c> properties and arrays of objects are not supported and raise
/// <see cref="PdcFormatException"/>; declare them as separate schema objects or flatten
/// them. Arrays of scalars map to PDC collection types; an array without <c>items</c> is
/// accepted and imported as <c>string[]</c> because its element type is unspecified. The
/// mapping is intentionally lossy:
/// <c>date</c> and <c>timestamp</c> become <c>dateTime</c>/<c>dateTimeOffset</c>,
/// <c>time</c> becomes <c>string</c>, integer widths are narrowed to the smallest PDC type
/// that preserves the range, and <c>uuid</c>/binary formats become <c>guid</c>/<c>byte[]</c>.
/// ODCS v3.2 <c>map</c> properties become JSON-text <c>string</c> columns, and <c>vector</c>
/// properties become scalar arrays; v3.2 property-level <c>enum</c> values are accepted as
/// string constraints but are not emitted as integer-backed PDC enums.
/// </para>
/// </remarks>
public static class OdcsImporter
{
    private static readonly HttpClient SharedHttpClient = new();

    private static readonly IReadOnlyDictionary<string, object?> EmptyMap =
        new Dictionary<string, object?>(StringComparer.Ordinal);

    // ODCS v3.0 through v3.2 are the versions whose relational schema sections this
    // importer understands. Later minor versions are rejected instead of being silently
    // interpreted with missing constructs.
    private static readonly Regex SupportedApiVersion = new(
        @"^v3\.[0-2]\.\d+$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex ReferenceIdentifier = new(
        @"^[A-Za-z_][A-Za-z0-9_\-]*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex CharacterLengthPattern = new(
        @"^\s*(?:character\s+varying|n?varchar2?|n?char)\s*\(\s*(?<length>\d+)\s*\)\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex DecimalShapePattern = new(
        @"^\s*(?:decimal|numeric|number)\s*\(\s*(?<precision>\d+)\s*(?:,\s*(?<scale>\d+)\s*)?\)\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>Imports an ODCS document from a YAML string.</summary>
    /// <param name="odcsText">The ODCS YAML document text.</param>
    /// <param name="namespace">The namespace assigned to the generated document.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="PdcFormatException">The input is not a supported ODCS v3.x document.</exception>
    public static Task<PdcDocument> ImportAsync(
        string odcsText,
        string @namespace = "Generated",
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(odcsText);
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(odcsText))
            throw new PdcFormatException("The ODCS document is empty.");

        object? parsed;
        try
        {
            parsed = new DeserializerBuilder().Build().Deserialize<object?>(odcsText);
        }
        catch (YamlException ex)
        {
            throw new PdcFormatException("The document is not valid ODCS YAML: " + ex.Message, ex);
        }

        var root = AsMap(parsed)
            ?? throw new PdcFormatException("The ODCS document must be a YAML mapping.");

        return Task.FromResult(Import(root, @namespace));
    }

    /// <summary>Imports an ODCS document from a local YAML file.</summary>
    /// <param name="path">Path to the document.</param>
    /// <param name="namespace">The namespace assigned to the generated document.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="PdcFormatException">The file cannot be read or is not a supported ODCS v3.x document.</exception>
    public static async Task<PdcDocument> ImportFromFileAsync(
        string path,
        string @namespace = "Generated",
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new PdcFormatException("No ODCS input file was specified.");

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
            throw new PdcFormatException($"Could not read ODCS document '{path}': {ex.Message}", ex);
        }

        return await ImportAsync(text, @namespace, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Imports an ODCS document from an HTTP(S) URL.</summary>
    /// <param name="url">The absolute HTTP(S) URL to download.</param>
    /// <param name="namespace">The namespace assigned to the generated document.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="PdcFormatException">The URL is invalid, cannot be downloaded, or is not a supported document.</exception>
    public static Task<PdcDocument> ImportFromUrlAsync(
        string url,
        string @namespace = "Generated",
        CancellationToken cancellationToken = default)
        => ImportFromUrlAsync(url, @namespace, SharedHttpClient, cancellationToken);

    /// <summary>Imports an ODCS document from an HTTP(S) URL using a supplied client.</summary>
    /// <param name="url">The absolute HTTP(S) URL to download.</param>
    /// <param name="namespace">The namespace assigned to the generated document.</param>
    /// <param name="httpClient">The client used to download the document (useful for tests).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="PdcFormatException">The URL is invalid, cannot be downloaded, or is not a supported document.</exception>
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
            throw new PdcFormatException($"Could not download ODCS document '{url}': {ex.Message}", ex);
        }

        return await ImportAsync(text, @namespace, cancellationToken).ConfigureAwait(false);
    }

    private static PdcDocument Import(
        IReadOnlyDictionary<string, object?> root,
        string @namespace)
    {
        var apiVersion = NullIfWhiteSpace(AsText(GetValue(root, "apiVersion")));
        if (apiVersion is null || !SupportedApiVersion.IsMatch(apiVersion))
        {
            throw new PdcFormatException(
                $"Unsupported ODCS apiVersion '{apiVersion ?? "(missing)"}'. " +
                "Supported versions are v3.0.x, v3.1.x, and v3.2.x (for example 'v3.1.0').");
        }

        var kind = NullIfWhiteSpace(AsText(GetValue(root, "kind")));
        if (!string.Equals(kind, "DataContract", StringComparison.Ordinal))
        {
            throw new PdcFormatException(
                $"Unsupported ODCS kind '{kind ?? "(missing)"}'. Expected 'DataContract'.");
        }

        var schemaValue = GetValue(root, "schema");
        if (schemaValue is null)
            throw new PdcFormatException("The ODCS document has no 'schema' array to import.");

        var schemaEntries = AsSequence(schemaValue)
            ?? throw new PdcFormatException("The 'schema' of an ODCS document must be an array.");
        if (schemaEntries.Count == 0)
            throw new PdcFormatException("The ODCS document defines no schema objects to import.");

        var entities = new List<ParsedEntity>();
        var entitiesByName = new Dictionary<string, ParsedEntity>(StringComparer.OrdinalIgnoreCase);
        var entitiesById = new Dictionary<string, ParsedEntity>(StringComparer.Ordinal);

        for (var index = 0; index < schemaEntries.Count; index++)
        {
            var map = AsMap(schemaEntries[index])
                ?? throw new PdcFormatException($"ODCS schema entry {index + 1} must be an object.");

            // Only relational objects can become EF Core entities.
            var physicalType = NormalizeType(AsText(GetValue(map, "physicalType")));
            if (physicalType is not (null or "table" or "view"))
                continue;

            var logicalType = NormalizeType(AsText(GetValue(map, "logicalType")));
            if (logicalType is not (null or "object"))
                continue;

            var name = RequireText(map, "name", $"ODCS schema entry {index + 1}");
            var parsed = new ParsedEntity
            {
                Entity = new PdcEntity
                {
                    Name = name,
                    Table = NullIfWhiteSpace(AsText(GetValue(map, "physicalName"))),
                },
                Id = NullIfWhiteSpace(AsText(GetValue(map, "id"))),
            };

            if (!entitiesByName.TryAdd(name, parsed))
                throw new PdcFormatException($"Duplicate ODCS schema object name '{name}'.");

            if (parsed.Id is not null && !entitiesById.TryAdd(parsed.Id, parsed))
                throw new PdcFormatException($"Duplicate ODCS schema object id '{parsed.Id}'.");

            ParseProperties(parsed, map);
            parsed.SchemaRelationships.AddRange(
                ReadObjectList(map, "relationships", $"ODCS schema object '{name}'"));

            entities.Add(parsed);
        }

        if (entities.Count == 0)
        {
            throw new PdcFormatException(
                "The ODCS document defines no table or view schema objects to import.");
        }

        foreach (var entity in entities)
        {
            ApplyPrimaryKey(entity);
            ApplyUniqueIndexes(entity);
        }

        var relationships = PrepareRelationships(
            CollectRelationships(entities, entitiesByName, entitiesById));
        ApplyRelationships(entities, relationships);

        var document = new PdcDocument { Namespace = @namespace };
        foreach (var entity in entities)
            document.Entities.Add(entity.Entity);

        return document;
    }

    private static void ParseProperties(ParsedEntity parsed, IReadOnlyDictionary<string, object?> map)
    {
        var value = GetValue(map, "properties");
        if (value is null)
            return;

        var properties = AsSequence(value)
            ?? throw new PdcFormatException(
                $"The 'properties' of ODCS schema object '{parsed.Entity.Name}' must be an array.");

        for (var index = 0; index < properties.Count; index++)
        {
            var propertyMap = AsMap(properties[index])
                ?? throw new PdcFormatException(
                    $"Property {index + 1} of ODCS schema object '{parsed.Entity.Name}' must be an object.");

            var name = RequireText(
                propertyMap,
                "name",
                $"property {index + 1} of ODCS schema object '{parsed.Entity.Name}'");

            var property = new ParsedProperty
            {
                Property = BuildProperty(propertyMap, name, parsed.Entity.Name),
                Id = NullIfWhiteSpace(AsText(GetValue(propertyMap, "id"))),
                PrimaryKey = AsBool(GetValue(propertyMap, "primaryKey")) ?? false,
                PrimaryKeyPosition = AsInt(GetValue(propertyMap, "primaryKeyPosition")) ?? -1,
                Unique = AsBool(GetValue(propertyMap, "unique")) ?? false,
            };

            if (!parsed.PropertiesByName.TryAdd(name, property))
            {
                throw new PdcFormatException(
                    $"Duplicate property name '{name}' on ODCS schema object '{parsed.Entity.Name}'.");
            }

            if (property.Id is not null && !parsed.PropertiesById.TryAdd(property.Id, property))
            {
                throw new PdcFormatException(
                    $"Duplicate property id '{property.Id}' on ODCS schema object '{parsed.Entity.Name}'.");
            }

            property.Relationships.AddRange(
                ReadObjectList(
                    propertyMap,
                    "relationships",
                    $"property '{name}' of ODCS schema object '{parsed.Entity.Name}'"));

            parsed.Properties.Add(property);
            parsed.Entity.Properties.Add(property.Property);
        }
    }

    private static PdcProperty BuildProperty(
        IReadOnlyDictionary<string, object?> map,
        string name,
        string entityName)
    {
        var context = $"property '{name}' on ODCS schema object '{entityName}'";
        var mapped = MapType(map, context);

        return new PdcProperty
        {
            Name = name,
            Type = mapped.Type,
            Required = AsBool(GetValue(map, "required")) ?? false,
            MaxLength = mapped.MaxLength,
            Precision = mapped.Precision,
            Scale = mapped.Scale,
            Column = NullIfWhiteSpace(AsText(GetValue(map, "physicalName"))),
        };
    }

    private readonly record struct MappedType(
        string Type,
        int? MaxLength = null,
        int? Precision = null,
        int? Scale = null);

    private static MappedType MapType(
        IReadOnlyDictionary<string, object?> propertyMap,
        string context,
        int depth = 0)
    {
        var logicalType = NormalizeType(AsText(GetValue(propertyMap, "logicalType")));
        var physicalType = NullIfWhiteSpace(AsText(GetValue(propertyMap, "physicalType")));

        // ODCS permits omitting logicalType; fall back to the physical type.
        if (logicalType is null)
            return InferFromPhysical(physicalType);

        var options = ReadOptions(propertyMap, context);
        var format = NormalizeType(AsText(GetValue(options, "format")));

        switch (logicalType)
        {
            case "string":
            {
                if (format is "uuid" || IsUuidPhysical(physicalType))
                    return new MappedType("guid");

                if (format is "byte" or "binary" || IsBinaryPhysical(physicalType))
                    return new MappedType("byte[]");

                var maxLength = AsInt(GetValue(options, "maxLength"));
                if (maxLength is < 1)
                    maxLength = null;
                maxLength ??= CharacterLength(physicalType);
                return new MappedType("string", maxLength);
            }

            case "date":
                return new MappedType("dateTime");

            case "timestamp":
            {
                var timezone = AsBool(GetValue(options, "timezone")) ?? false;
                return new MappedType(
                    timezone || IsTimeZonePhysical(physicalType) ? "dateTimeOffset" : "dateTime");
            }

            case "time":
                return new MappedType("string");

            case "number":
            {
                var physical = NormalizeType(physicalType);
                if (format == "f32" || physical is "real" or "float4")
                    return new MappedType("float");
                if (format == "f64" || physical is "double" or "float8" or "double precision" or "float")
                    return new MappedType("double");

                var (precision, scale) = DecimalShape(physicalType);
                return new MappedType("decimal", null, precision, scale);
            }

            case "integer":
            {
                var physical = NormalizeType(physicalType);
                var kind = format ?? physical switch
                {
                    "tinyint" or "int1" or "smallint" or "int2" => "short",
                    "bigint" or "int8" or "bigserial" => "long",
                    _ => "int",
                };
                return new MappedType(
                    kind switch
                    {
                        "i8" or "i16" or "u8" => "short",
                        "i32" or "u16" => "int",
                        "i64" or "u32" => "long",
                        "i128" or "u64" or "u128" => "decimal",
                        _ => "int",
                    });
            }

            case "boolean":
                return new MappedType("bool");

            case "array":
                return MapArrayType(propertyMap, context, depth);

            case "map":
                // PDC has no dictionary type. A map is imported as a JSON-text string column:
                // the key/value types and the physical MAP<...> type are not preserved.
                return new MappedType("string");

            case "vector":
                return MapVectorType(options, context);

            case "object":
                throw new PdcFormatException(
                    $"The {context} uses ODCS logicalType 'object'; nested object properties are not " +
                    "supported. Declare the nested fields as a separate schema object or flatten them.");

            default:
                throw new PdcFormatException(
                    $"The {context} uses unsupported ODCS logicalType '{logicalType}'. Supported " +
                    "logical types are string, date, timestamp, time, number, integer, boolean, " +
                    "array, map, and vector.");
        }
    }

    /// <summary>
    /// Maps an ODCS v3.2 <c>vector</c> property to a PDC scalar array. v3.2 declares the
    /// vector options (<c>dimensions</c>, <c>elementType</c>, <c>distanceMetric</c>, and so
    /// on) under <c>logicalTypeOptions</c>. The fixed dimension and the embedding metadata are
    /// not represented in PDC, so the length of the vector is not enforced by the generated
    /// model.
    /// </summary>
    private static MappedType MapVectorType(
        IReadOnlyDictionary<string, object?> options,
        string context)
    {
        var elementType = NormalizeType(AsText(GetValue(options, "elementType"))) ?? "float32";
        return elementType switch
        {
            "float32" or "float16" or "bfloat16" => new MappedType("float[]"),
            "float64" => new MappedType("double[]"),
            "int8" or "uint8" => new MappedType("short[]"),
            "binary" => new MappedType("byte[]"),
            _ => throw new PdcFormatException(
                $"The {context} uses unsupported vector elementType '{elementType}'. Supported " +
                "element types are bfloat16, binary, float16, float32, float64, int8, and uint8."),
        };
    }

    private static MappedType MapArrayType(
        IReadOnlyDictionary<string, object?> propertyMap,
        string context,
        int depth)
    {
        var itemValue = GetValue(propertyMap, "items");

        // ODCS permits an array without 'items' (only 'name' is required by the JSON Schema).
        // PDC has no untyped collection, so such an array is imported as string[] by default,
        // consistent with how an unknown scalar type falls back to string. The element type is
        // not represented in the generated model.
        if (itemValue is null)
            return new MappedType("string[]");

        var itemMap = AsMap(itemValue)
            ?? throw new PdcFormatException($"The 'items' of {context} must be an object.");

        var itemLogicalType = NormalizeType(AsText(GetValue(itemMap, "logicalType")));
        if (itemLogicalType == "array" || depth > 0)
        {
            throw new PdcFormatException(
                $"The 'items' of {context} form an array; nested arrays are not supported.");
        }

        if (itemLogicalType == "object" || GetValue(itemMap, "properties") is not null)
        {
            throw new PdcFormatException(
                $"The 'items' of {context} form an object; arrays of objects are not supported. " +
                "Model the nested objects as a separate schema object.");
        }

        var item = MapType(itemMap, $"items of {context}", depth + 1);
        if (item.Type == "byte[]")
        {
            throw new PdcFormatException(
                $"The 'items' of {context} map to binary data; arrays of binary values are not supported.");
        }

        if (item.Type.EndsWith("[]", StringComparison.Ordinal))
        {
            throw new PdcFormatException(
                $"The 'items' of {context} are themselves arrays; nested arrays are not supported. " +
                "A vector is already imported as an array, so arrays of vectors are not supported either.");
        }

        return new MappedType(item.Type + "[]", item.Type == "string" ? item.MaxLength : null);
    }

    private static MappedType InferFromPhysical(string? physicalType)
    {
        var physical = NormalizeType(physicalType);
        if (physical is null)
            return new MappedType("string");

        if (IsUuidPhysical(physical))
            return new MappedType("guid");
        if (IsBinaryPhysical(physical))
            return new MappedType("byte[]");

        var length = CharacterLength(physical);
        if (length is not null)
            return new MappedType("string", length);

        if (physical is "char" or "character" or "text" or "clob" or "nclob" or "ntext"
            or "string" or "xml" or "json" or "jsonb" or "varchar(max)" or "nvarchar(max)")
        {
            return new MappedType("string");
        }

        if (physical is "bool" or "boolean" or "bit")
            return new MappedType("bool");

        if (physical is "tinyint" or "int1" or "smallint" or "int2")
            return new MappedType("short");

        if (physical is "int" or "integer" or "int4" or "serial" or "mediumint")
            return new MappedType("int");

        if (physical is "bigint" or "int8" or "bigserial")
            return new MappedType("long");

        if (physical is "real" or "float4" or "float32")
            return new MappedType("float");

        if (physical is "double" or "float8" or "float64" or "double precision" or "float")
            return new MappedType("double");

        var (precision, scale) = DecimalShape(physical);
        if (precision is not null
            || physical.StartsWith("decimal", StringComparison.Ordinal)
            || physical.StartsWith("numeric", StringComparison.Ordinal)
            || physical.StartsWith("number", StringComparison.Ordinal))
        {
            return new MappedType("decimal", null, precision, scale);
        }

        if (physical is "date" or "datetime" or "datetime2" or "smalldatetime")
            return new MappedType("dateTime");

        if (physical is "timestamptz" or "datetimeoffset" || IsTimeZonePhysical(physical))
            return new MappedType("dateTimeOffset");

        if (physical.StartsWith("timestamp", StringComparison.Ordinal))
            return new MappedType("dateTime");

        if (physical is "time" or "timetz")
            return new MappedType("string");

        if (physical is "money" or "smallmoney")
            return new MappedType("decimal");

        return new MappedType("string");
    }

    private static IReadOnlyDictionary<string, object?> ReadOptions(
        IReadOnlyDictionary<string, object?> propertyMap,
        string context)
    {
        var value = GetValue(propertyMap, "logicalTypeOptions");
        if (value is null)
            return EmptyMap;

        return AsMap(value)
            ?? throw new PdcFormatException(
                $"The 'logicalTypeOptions' of {context} must be an object.");
    }

    private static bool IsUuidPhysical(string? physicalType)
        => NormalizeType(physicalType) is "uuid" or "uniqueidentifier";

    private static bool IsBinaryPhysical(string? physicalType)
    {
        var physical = NormalizeType(physicalType);
        if (physical is null)
            return false;

        return physical is "bytea" or "blob" or "binary" or "varbinary" or "image" or "raw"
            or "longblob" or "mediumblob" or "tinyblob"
            || physical.StartsWith("binary(", StringComparison.Ordinal)
            || physical.StartsWith("varbinary(", StringComparison.Ordinal);
    }

    private static bool IsTimeZonePhysical(string? physicalType)
    {
        var physical = NormalizeType(physicalType);
        return physical is "timestamptz" or "timestamp with time zone" or "datetimeoffset"
            || (physical?.Contains("with time zone", StringComparison.Ordinal) ?? false);
    }

    private static int? CharacterLength(string? physicalType)
    {
        if (physicalType is null)
            return null;

        var match = CharacterLengthPattern.Match(physicalType);
        if (!match.Success)
            return null;

        return int.TryParse(
            match.Groups["length"].Value,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var length) && length > 0
            ? length
            : null;
    }

    private static (int? Precision, int? Scale) DecimalShape(string? physicalType)
    {
        if (physicalType is null)
            return (null, null);

        var match = DecimalShapePattern.Match(physicalType);
        if (!match.Success)
            return (null, null);

        if (!int.TryParse(
                match.Groups["precision"].Value,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var precision)
            || precision < 1)
        {
            return (null, null);
        }

        int? scale = null;
        if (match.Groups["scale"].Success
            && int.TryParse(
                match.Groups["scale"].Value,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var parsedScale)
            && parsedScale >= 0
            && parsedScale <= precision)
        {
            scale = parsedScale;
        }

        return (precision, scale);
    }

    private static void ApplyPrimaryKey(ParsedEntity parsed)
    {
        var marked = parsed.Properties.Where(static p => p.PrimaryKey).ToList();
        if (marked.Count > 0)
        {
            var ordered = marked
                .Select((property, index) => (Property: property, Index: index))
                .OrderBy(static x => x.Property.PrimaryKeyPosition > 0
                    ? x.Property.PrimaryKeyPosition
                    : int.MaxValue)
                .ThenBy(static x => x.Index)
                .Select(static x => x.Property);

            foreach (var property in ordered)
            {
                if (!parsed.Entity.PrimaryKey.Contains(
                        property.Property.Name,
                        StringComparer.OrdinalIgnoreCase))
                {
                    parsed.Entity.PrimaryKey.Add(property.Property.Name);
                }

                // Key columns are non-nullable in the generated model.
                property.Property.Required = true;
            }

            return;
        }

        // Mirror the OpenAPI importer: promote a conventional key before synthesizing one.
        var conventional =
            parsed.Properties.FirstOrDefault(
                static p => string.Equals(p.Property.Name, "Id", StringComparison.OrdinalIgnoreCase))
            ?? parsed.Properties.FirstOrDefault(
                p => string.Equals(
                    NameNormalizer.Identifier(p.Property.Name),
                    NameNormalizer.Identifier(parsed.Entity.Name + "Id"),
                    StringComparison.OrdinalIgnoreCase));

        if (conventional is not null)
        {
            conventional.Property.Required = true;
            parsed.Entity.PrimaryKey.Add(conventional.Property.Name);
            return;
        }

        var existingNames = new HashSet<string>(
            parsed.Properties.Select(static p => p.Property.Name),
            StringComparer.OrdinalIgnoreCase);

        var idName = "Id";
        for (var suffix = 2; !existingNames.Add(idName); suffix++)
            idName = "Id" + suffix.ToString(CultureInfo.InvariantCulture);

        var synthetic = new PdcProperty { Name = idName, Type = "guid", Required = true };
        parsed.Properties.Add(new ParsedProperty
        {
            Property = synthetic,
            PrimaryKey = true,
            PrimaryKeyPosition = 1,
        });
        parsed.PropertiesByName[idName] = parsed.Properties[^1];
        parsed.Entity.Properties.Add(synthetic);
        parsed.Entity.PrimaryKey.Add(idName);
    }

    private static void ApplyUniqueIndexes(ParsedEntity parsed)
    {
        foreach (var property in parsed.Properties)
        {
            if (!property.Unique)
                continue;

            if (parsed.Entity.PrimaryKey.Contains(
                    property.Property.Name,
                    StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            parsed.Entity.Indexes.Add(new PdcIndex
            {
                Properties = { property.Property.Name },
                Unique = true,
            });
        }
    }

    private static List<ForeignKeySpec> CollectRelationships(
        List<ParsedEntity> entities,
        IReadOnlyDictionary<string, ParsedEntity> entitiesByName,
        IReadOnlyDictionary<string, ParsedEntity> entitiesById)
    {
        var specs = new List<ForeignKeySpec>();

        void Add(ForeignKeySpec? spec)
        {
            if (spec is not null)
                specs.Add(spec);
        }

        foreach (var entity in entities)
        {
            foreach (var raw in entity.SchemaRelationships)
            {
                Add(BuildSchemaRelationship(entity, raw, entitiesByName, entitiesById));
            }

            foreach (var property in entity.Properties)
            {
                foreach (var raw in property.Relationships)
                {
                    Add(BuildPropertyRelationship(
                        entity,
                        property,
                        raw,
                        entitiesByName,
                        entitiesById));
                }
            }
        }

        return specs;
    }

    /// <summary>
    /// Normalizes the collected relationships into constraints EF Core can model.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ODCS often repeats the same constraint: a schema-level composite foreign key plus one
    /// property-level relationship per column, or the same relationship declared twice. Duplicate
    /// pair sets are collapsed, and a pair set that is a strict subset of another relationship
    /// between the same two objects (the scalar shorthand for part of a composite key) is
    /// dropped. EF Core cannot target only part of a composite principal key, so keeping both
    /// would produce an invalid model.
    /// </para>
    /// <para>
    /// The remaining relationships must target exactly the principal's primary key. The pair
    /// order is rewritten to follow <c>primaryKeyPosition</c>; EF matches composite foreign-key
    /// columns positionally, so an FK that lists the same columns in a different order would
    /// otherwise silently map the wrong columns. Targets that are not the primary key (unique
    /// or alternate keys, or a subset of a composite key) are rejected because PDC has no
    /// alternate-key support, and the dependent/principal types must match.
    /// </para>
    /// </remarks>
    private static List<ForeignKeySpec> PrepareRelationships(List<ForeignKeySpec> specs)
    {
        var unique = new List<ForeignKeySpec>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var spec in specs)
        {
            if (seen.Add(spec.CanonicalKey))
                unique.Add(spec);
        }

        var retained = new List<ForeignKeySpec>();
        foreach (var spec in unique)
        {
            var redundant = unique.Any(other =>
                !ReferenceEquals(other, spec)
                && ReferenceEquals(other.Dependent, spec.Dependent)
                && ReferenceEquals(other.Principal, spec.Principal)
                && other.Pairs.Count > spec.Pairs.Count
                && spec.Pairs.All(pair => other.Pairs.Any(candidate =>
                    ReferenceEquals(candidate.Dependent, pair.Dependent)
                    && ReferenceEquals(candidate.Principal, pair.Principal))));

            if (!redundant)
                retained.Add(spec);
        }

        foreach (var spec in retained)
            NormalizeRelationship(spec);

        return retained;
    }

    private static void NormalizeRelationship(ForeignKeySpec spec)
    {
        var principal = spec.Principal.Entity;
        var primaryKey = principal.PrimaryKey;

        var keyPositions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < primaryKey.Count; index++)
            keyPositions[primaryKey[index]] = index;

        var targetNames = new List<string>();
        var targetPositions = new HashSet<int>();
        foreach (var pair in spec.Pairs)
        {
            var name = pair.Principal.Property.Name;
            targetNames.Add(name);

            if (!keyPositions.TryGetValue(name, out var position))
            {
                throw new PdcFormatException(
                    $"The {spec.Context} targets column '{name}' on ODCS schema object " +
                    $"'{principal.Name}', which is not part of its primary key " +
                    $"({FormatNames(primaryKey)}). PDC has no alternate-key support, so foreign keys " +
                    "must target the full primary key; declare the unique column as the primary key " +
                    "or model the relationship against the key columns.");
            }

            if (!targetPositions.Add(position))
            {
                throw new PdcFormatException(
                    $"The {spec.Context} lists primary-key column '{name}' of ODCS schema object " +
                    $"'{principal.Name}' more than once.");
            }
        }

        if (spec.Pairs.Count != primaryKey.Count)
        {
            throw new PdcFormatException(
                $"The {spec.Context} targets {FormatNames(targetNames)} on ODCS schema object " +
                $"'{principal.Name}', but its primary key is {FormatNames(primaryKey)}. A foreign " +
                "key must target the full primary key; targeting only part of a composite key is " +
                "not supported by EF Core.");
        }

        // EF pairs composite foreign-key columns by position. Reorder the pairs so the
        // dependent columns line up with the principal's primary-key order.
        spec.Pairs.Sort(
            (left, right) => keyPositions[left.Principal.Property.Name]
                .CompareTo(keyPositions[right.Principal.Property.Name]));

        foreach (var pair in spec.Pairs)
        {
            var dependentType = PdcTypeName(pair.Dependent.Property);
            var principalType = PdcTypeName(pair.Principal.Property);
            if (!string.Equals(dependentType, principalType, StringComparison.OrdinalIgnoreCase))
            {
                throw new PdcFormatException(
                    $"The {spec.Context} maps foreign-key column '{pair.Dependent.Property.Name}' " +
                    $"of type '{dependentType}' to principal column '{pair.Principal.Property.Name}' " +
                    $"of type '{principalType}' on ODCS schema object '{principal.Name}'. EF Core " +
                    "requires both sides of a foreign key to have the same type.");
            }
        }
    }

    private static string PdcTypeName(PdcProperty property)
    {
        var type = (property.Type ?? "string").Trim().ToLowerInvariant();
        return string.Equals(type, "enum", StringComparison.OrdinalIgnoreCase)
            ? "enum:" + (property.EnumType ?? string.Empty).Trim().ToLowerInvariant()
            : type;
    }

    private static string FormatNames(IEnumerable<string> names)
        => string.Join(", ", names.Select(static name => $"'{name}'"));

    private static ForeignKeySpec? BuildSchemaRelationship(
        ParsedEntity declaring,
        object? raw,
        IReadOnlyDictionary<string, ParsedEntity> entitiesByName,
        IReadOnlyDictionary<string, ParsedEntity> entitiesById)
    {
        var context = $"relationship on ODCS schema object '{declaring.Entity.Name}'";
        var map = AsMap(raw)
            ?? throw new PdcFormatException($"A {context} must be an object.");

        if (!IsForeignKeyRelationship(map))
            return null;

        var from = ParseReferenceList(GetValue(map, "from"), context, "from", allowMissing: false)!;
        var to = ParseReferenceList(GetValue(map, "to"), context, "to", allowMissing: false)!;

        if (from.Count != to.Count)
        {
            throw new PdcFormatException(
                $"The {context} has {from.Count} 'from' column(s) but {to.Count} 'to' column(s); " +
                "a foreign key must pair columns one-to-one.");
        }

        return BuildForeignKey(context, null, from, to, entitiesByName, entitiesById);
    }

    private static ForeignKeySpec? BuildPropertyRelationship(
        ParsedEntity declaring,
        ParsedProperty property,
        object? raw,
        IReadOnlyDictionary<string, ParsedEntity> entitiesByName,
        IReadOnlyDictionary<string, ParsedEntity> entitiesById)
    {
        var context =
            $"relationship on property '{property.Property.Name}' of ODCS schema object " +
            $"'{declaring.Entity.Name}'";
        var map = AsMap(raw)
            ?? throw new PdcFormatException($"A {context} must be an object.");

        if (!IsForeignKeyRelationship(map))
            return null;

        var to = ParseReferenceList(GetValue(map, "to"), context, "to", allowMissing: false)!;
        if (to.Count != 1)
        {
            throw new PdcFormatException(
                $"The {context} must reference exactly one 'to' column because its 'from' side " +
                "is the declaring property.");
        }

        var dependent = new ResolvedReference(declaring, property);
        return BuildForeignKey(context, dependent, null, to, entitiesByName, entitiesById);
    }

    private static ForeignKeySpec? BuildForeignKey(
        string context,
        ResolvedReference? implicitDependent,
        IReadOnlyList<OdcsReference>? from,
        IReadOnlyList<OdcsReference> to,
        IReadOnlyDictionary<string, ParsedEntity> entitiesByName,
        IReadOnlyDictionary<string, ParsedEntity> entitiesById)
    {
        ParsedEntity? dependentEntity = null;
        ParsedEntity? principalEntity = null;
        var pairs = new List<ForeignKeyPair>();
        var seenProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var index = 0; index < to.Count; index++)
        {
            var dependent = implicitDependent
                ?? ResolveReference(from![index], entitiesByName, entitiesById);
            var principal = ResolveReference(to[index], entitiesByName, entitiesById);

            // External file references and references to skipped or undefined objects are
            // outside this importer's scope; leave the relationship out instead of failing.
            if (dependent is null || principal is null)
                return null;

            if (dependentEntity is null)
            {
                dependentEntity = dependent.Value.Entity;
            }
            else if (!ReferenceEquals(dependentEntity, dependent.Value.Entity))
            {
                throw new PdcFormatException(
                    $"The {context} references columns from more than one dependent schema object.");
            }

            if (principalEntity is null)
            {
                principalEntity = principal.Value.Entity;
            }
            else if (!ReferenceEquals(principalEntity, principal.Value.Entity))
            {
                throw new PdcFormatException(
                    $"The {context} references columns from more than one target schema object.");
            }

            if (!seenProperties.Add(dependent.Value.Property.Property.Name))
            {
                throw new PdcFormatException(
                    $"The {context} lists foreign-key column '{dependent.Value.Property.Property.Name}' " +
                    "more than once.");
            }

            pairs.Add(new ForeignKeyPair(dependent.Value.Property, principal.Value.Property));
        }

        return new ForeignKeySpec
        {
            Context = context,
            Principal = principalEntity!,
            Dependent = dependentEntity!,
            Pairs = pairs,
        };
    }

    private static bool IsForeignKeyRelationship(IReadOnlyDictionary<string, object?> map)
    {
        var type = NormalizeType(AsText(GetValue(map, "type")));
        return type is null or "foreignkey";
    }

    private readonly record struct OdcsReference(
        string? Table,
        string? Column,
        string? EntityId,
        string? PropertyId,
        bool External);

    private readonly record struct ResolvedReference(
        ParsedEntity Entity,
        ParsedProperty Property);

    private static List<OdcsReference>? ParseReferenceList(
        object? raw,
        string context,
        string field,
        bool allowMissing)
    {
        if (raw is null)
        {
            if (allowMissing)
                return null;

            throw new PdcFormatException($"The {context} is missing its '{field}' reference.");
        }

        if (raw is string scalar)
            return new List<OdcsReference> { ParseReference(scalar, context, field) };

        var sequence = AsSequence(raw)
            ?? throw new PdcFormatException(
                $"The {context} has an invalid '{field}' value; expected a string or an array of strings.");

        if (sequence.Count == 0)
        {
            throw new PdcFormatException(
                $"The {context} has an empty '{field}' array; at least one column is required.");
        }

        var references = new List<OdcsReference>(sequence.Count);
        foreach (var item in sequence)
        {
            if (item is not string text)
            {
                throw new PdcFormatException(
                    $"The {context} has a non-string entry in its '{field}' array.");
            }

            references.Add(ParseReference(text, context, field));
        }

        return references;
    }

    private static OdcsReference ParseReference(string raw, string context, string field)
    {
        var text = raw.Trim();
        if (text.Length == 0)
        {
            throw new PdcFormatException(
                $"The {context} has an empty '{field}' reference.");
        }

        // External file references (file.yaml#...) cannot be resolved by this importer.
        if (text.Contains('#', StringComparison.Ordinal))
            return new OdcsReference(null, null, null, null, External: true);

        // Shorthand notation: the last two dot-separated segments are table and column.
        if (!text.Contains('/', StringComparison.Ordinal)
            && text.Contains('.', StringComparison.Ordinal))
        {
            var segments = text.Split('.', StringSplitOptions.None);
            if (segments.Length >= 2 && segments.All(IsReferenceSegment))
            {
                return new OdcsReference(
                    segments[^2],
                    segments[^1],
                    null,
                    null,
                    External: false);
            }
        }

        // Fully qualified notation: section/id/properties/id.
        var parts = text.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var index = 1; index + 1 < parts.Length; index++)
        {
            if (!string.Equals(parts[index], "properties", StringComparison.OrdinalIgnoreCase))
                continue;

            return new OdcsReference(null, null, parts[index - 1], parts[index + 1], External: false);
        }

        throw new PdcFormatException(
            $"The {context} uses unsupported reference '{text}'. Expected 'table.column' " +
            "shorthand or a fully qualified 'section/id/properties/id' reference.");
    }

    private static bool IsReferenceSegment(string value) => ReferenceIdentifier.IsMatch(value);

    private static ResolvedReference? ResolveReference(
        OdcsReference reference,
        IReadOnlyDictionary<string, ParsedEntity> entitiesByName,
        IReadOnlyDictionary<string, ParsedEntity> entitiesById)
    {
        if (reference.External)
            return null;

        if (reference.Table is not null)
        {
            if (!entitiesByName.TryGetValue(reference.Table, out var entity))
                return null;

            if (!entity.PropertiesByName.TryGetValue(reference.Column!, out var property))
                return null;

            return new ResolvedReference(entity, property);
        }

        if (reference.EntityId is null
            || reference.PropertyId is null
            || !entitiesById.TryGetValue(reference.EntityId, out var qualifiedEntity))
        {
            return null;
        }

        // A fully qualified reference names the property by its `id` when one is declared,
        // but official ODCS examples also use the property `name`
        // (for example /schema/products_obj/properties/id). Fall back to the name so those
        // references resolve instead of being dropped without a diagnostic.
        if (qualifiedEntity.PropertiesById.TryGetValue(reference.PropertyId, out var qualifiedProperty)
            || qualifiedEntity.PropertiesByName.TryGetValue(reference.PropertyId, out qualifiedProperty))
        {
            return new ResolvedReference(qualifiedEntity, qualifiedProperty);
        }

        return null;
    }

    private static void ApplyRelationships(List<ParsedEntity> entities, List<ForeignKeySpec> specs)
    {
        var usedNames = new Dictionary<ParsedEntity, HashSet<string>>(ReferenceEqualityComparer.Instance);
        foreach (var entity in entities)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                // A member cannot share its enclosing type's name.
                NameNormalizer.Identifier(entity.Entity.Name),
            };

            foreach (var property in entity.Entity.Properties)
                used.Add(NameNormalizer.Identifier(property.Name));

            usedNames[entity] = used;
        }

        foreach (var spec in specs)
        {
            var foreignKey = spec.Pairs
                .Select(static pair => pair.Dependent.Property.Name)
                .ToList();

            var inverse = AllocateNavigationName(
                usedNames[spec.Dependent],
                spec.Principal.Entity.Name,
                foreignKey);

            var navigation = AllocateNavigationName(
                usedNames[spec.Principal],
                spec.Dependent.Entity.Name,
                foreignKey);

            spec.Principal.Entity.Relationships.Add(new PdcRelationship
            {
                Type = "one-to-many",
                Target = spec.Dependent.Entity.Name,
                Navigation = navigation,
                InverseNavigation = inverse,
                ForeignKey = foreignKey,
                Required = spec.Pairs.All(static pair => pair.Dependent.Property.Required),
            });
        }
    }

    private static string AllocateNavigationName(
        HashSet<string> used,
        string baseName,
        IReadOnlyList<string> foreignKey)
    {
        var identifier = NameNormalizer.Identifier(baseName);
        if (used.Add(identifier))
            return identifier;

        var suffix = foreignKey.Count > 0
            ? NameNormalizer.Identifier(foreignKey[0])
            : string.Empty;

        if (suffix.Length > 0)
        {
            var suffixed = identifier + "Via" + suffix;
            if (used.Add(suffixed))
                return suffixed;
        }

        for (var index = 2; ; index++)
        {
            var candidate = identifier
                + (suffix.Length > 0 ? "Via" + suffix : string.Empty)
                + index.ToString(CultureInfo.InvariantCulture);

            if (used.Add(candidate))
                return candidate;
        }
    }

    private sealed class ParsedEntity
    {
        public PdcEntity Entity { get; init; } = new();
        public string? Id { get; init; }
        public List<ParsedProperty> Properties { get; } = new();
        public Dictionary<string, ParsedProperty> PropertiesByName { get; } =
            new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, ParsedProperty> PropertiesById { get; } =
            new(StringComparer.Ordinal);
        public List<object?> SchemaRelationships { get; } = new();
    }

    private sealed class ParsedProperty
    {
        public PdcProperty Property { get; init; } = new();
        public string? Id { get; init; }
        public bool PrimaryKey { get; init; }
        public int PrimaryKeyPosition { get; init; } = -1;
        public bool Unique { get; init; }
        public List<object?> Relationships { get; } = new();
    }

    private readonly record struct ForeignKeyPair(
        ParsedProperty Dependent,
        ParsedProperty Principal);

    private sealed class ForeignKeySpec
    {
        public string Context { get; init; } = "";
        public ParsedEntity Principal { get; init; } = null!;
        public ParsedEntity Dependent { get; init; } = null!;
        public List<ForeignKeyPair> Pairs { get; init; } = new();

        /// <summary>Order-insensitive identity used to collapse exact duplicate declarations.</summary>
        public string CanonicalKey =>
            Dependent.Entity.Name + "|" + Principal.Entity.Name + "|" +
            string.Join(
                "|",
                Pairs
                    .Select(static pair =>
                        pair.Dependent.Property.Name + "=" + pair.Principal.Property.Name)
                    .OrderBy(static pair => pair, StringComparer.OrdinalIgnoreCase));
    }

    private static List<object?> ReadObjectList(
        IReadOnlyDictionary<string, object?> map,
        string key,
        string context)
    {
        var value = GetValue(map, key);
        if (value is null)
            return new List<object?>();

        return AsSequence(value)
            ?? throw new PdcFormatException($"The '{key}' of {context} must be an array.");
    }

    private static object? GetValue(IReadOnlyDictionary<string, object?> map, string key)
    {
        foreach (var pair in map)
        {
            if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
                return pair.Value;
        }

        return null;
    }

    private static Dictionary<string, object?>? AsMap(object? value)
    {
        if (value is not IDictionary dictionary)
            return null;

        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (DictionaryEntry entry in dictionary)
        {
            var key = entry.Key as string
                ?? Convert.ToString(entry.Key, CultureInfo.InvariantCulture)
                ?? string.Empty;
            result[key] = entry.Value;
        }

        return result;
    }

    private static List<object?>? AsSequence(object? value)
    {
        if (value is null or string or IDictionary)
            return null;

        if (value is not IEnumerable enumerable)
            return null;

        var result = new List<object?>();
        foreach (var item in enumerable)
            result.Add(item);

        return result;
    }

    private static string? AsText(object? value)
        => value switch
        {
            null => null,
            string text => text,
            bool boolean => boolean ? "true" : "false",
            _ => Convert.ToString(value, CultureInfo.InvariantCulture),
        };

    private static bool? AsBool(object? value)
    {
        if (value is bool boolean)
            return boolean;

        if (value is string text)
        {
            if (bool.TryParse(text.Trim(), out var parsed))
                return parsed;

            if (string.Equals(text.Trim(), "1", StringComparison.Ordinal))
                return true;

            if (string.Equals(text.Trim(), "0", StringComparison.Ordinal))
                return false;
        }

        if (value is int integer)
            return integer switch { 1 => true, 0 => false, _ => null };

        return null;
    }

    private static int? AsInt(object? value)
    {
        if (value is int integer)
            return integer;

        if (value is long longValue)
            return longValue is >= int.MinValue and <= int.MaxValue ? (int)longValue : null;

        return value is string text
            && int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }

    private static string? NormalizeType(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();

    private static string? NullIfWhiteSpace(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string RequireText(
        IReadOnlyDictionary<string, object?> map,
        string key,
        string context)
    {
        var value = NullIfWhiteSpace(AsText(GetValue(map, key)));
        if (value is null)
            throw new PdcFormatException($"The {context} is missing a non-empty '{key}'.");

        return value;
    }
}
