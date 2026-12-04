namespace SchemaForge.EFCore.Model;

/// <summary>
/// A PDC (Persistence Data Contract) definition: the declarative description of the
/// entities, keys, indexes, and relationships that should become EF Core Code First models.
/// </summary>
public sealed class PdcDocument
{
    /// <summary>The C# namespace emitted into every generated file.</summary>
    public string Namespace { get; set; } = "Generated";

    /// <summary>The name of the generated <c>DbContext</c> class.</summary>
    public string DbContextName { get; set; } = "AppDbContext";

    /// <summary>The entities to generate.</summary>
    public List<PdcEntity> Entities { get; set; } = new();

    /// <summary>The C# enum types to generate, referenced by <see cref="PdcProperty.EnumType"/>.</summary>
    public List<PdcEnum> Enums { get; set; } = new();
}
