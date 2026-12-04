namespace SchemaForge.EFCore.Model;

/// <summary>A relationship between two entities, declared from the principal side.</summary>
public sealed class PdcRelationship
{
    /// <summary>
    /// One of: <c>one-to-many</c>, <c>one-to-one</c>, or <c>many-to-many</c>.
    /// </summary>
    public string Type { get; set; } = "one-to-many";

    /// <summary>The related (dependent) entity name.</summary>
    public string Target { get; set; } = "";

    /// <summary>Navigation property name on this (principal) entity.</summary>
    public string? Navigation { get; set; }

    /// <summary>Navigation property name on the related (dependent) entity.</summary>
    public string? InverseNavigation { get; set; }

    /// <summary>Foreign key property names on the dependent entity.</summary>
    public List<string> ForeignKey { get; set; } = new();

    /// <summary>Optional join-table name for <c>many-to-many</c> relationships.</summary>
    public string? JoinTable { get; set; }

    /// <summary>Whether the relationship is required (dependent must reference a principal).</summary>
    public bool Required { get; set; } = true;

    /// <summary>
    /// Delete behavior: <c>Cascade</c>, <c>Restrict</c>, <c>NoAction</c>, <c>SetNull</c>,
    /// <c>ClientCascade</c>, or <c>ClientSetNull</c>.
    /// </summary>
    public string DeleteBehavior { get; set; } = "Cascade";
}
