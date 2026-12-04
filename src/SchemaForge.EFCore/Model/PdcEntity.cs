namespace SchemaForge.EFCore.Model;

/// <summary>An entity (table) definition within a <see cref="PdcDocument"/>.</summary>
public sealed class PdcEntity
{
    /// <summary>The C# class name of the entity.</summary>
    public string Name { get; set; } = "";

    /// <summary>The SQL table name. Defaults to the entity name.</summary>
    public string? Table { get; set; }

    /// <summary>The SQL schema (for example <c>dbo</c>).</summary>
    public string? Schema { get; set; }

    /// <summary>The scalar properties of the entity.</summary>
    public List<PdcProperty> Properties { get; set; } = new();

    /// <summary>Property names forming the primary key.</summary>
    public List<string> PrimaryKey { get; set; } = new();

    /// <summary>Indexes on the entity.</summary>
    public List<PdcIndex> Indexes { get; set; } = new();

    /// <summary>Relationships declared from this entity.</summary>
    public List<PdcRelationship> Relationships { get; set; } = new();
}
