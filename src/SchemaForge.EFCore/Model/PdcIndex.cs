namespace SchemaForge.EFCore.Model;

/// <summary>An index on an entity.</summary>
public sealed class PdcIndex
{
    /// <summary>Explicit database index name.</summary>
    public string? Name { get; set; }

    /// <summary>Property names that form the index (order matters).</summary>
    public List<string> Properties { get; set; } = new();

    /// <summary>Whether the index is unique.</summary>
    public bool Unique { get; set; }
}
