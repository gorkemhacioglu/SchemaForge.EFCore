using System.Text.Json.Serialization;

namespace SchemaForge.EFCore.Model;

/// <summary>
/// A PDC (Persistence Data Contract) definition: the declarative description of the
/// entities, keys, indexes, and relationships that should become EF Core Code First models.
/// </summary>
public sealed class PdcDocument
{
    /// <summary>The PDC format version emitted and accepted by this library.</summary>
    public const string CurrentVersion = "1.0";

    /// <summary>
    /// The PDC format version (for example <c>"1.0"</c>). Defaults to
    /// <see cref="CurrentVersion"/> when omitted. Only major version 1 is supported.
    /// </summary>
    public string Version { get; set; } = CurrentVersion;

    /// <summary>
    /// Optional URI of the JSON Schema that describes PDC documents, emitted as
    /// <c>$schema</c> in serialized output.
    /// </summary>
    [JsonPropertyName("$schema")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SchemaUri { get; set; }

    /// <summary>The C# namespace emitted into every generated file.</summary>
    public string Namespace { get; set; } = "Generated";

    /// <summary>The name of the generated <c>DbContext</c> class.</summary>
    public string DbContextName { get; set; } = "AppDbContext";

    /// <summary>The entities to generate.</summary>
    public List<PdcEntity> Entities { get; set; } = new();

    /// <summary>The C# enum types to generate, referenced by <see cref="PdcProperty.EnumType"/>.</summary>
    public List<PdcEnum> Enums { get; set; } = new();
}
