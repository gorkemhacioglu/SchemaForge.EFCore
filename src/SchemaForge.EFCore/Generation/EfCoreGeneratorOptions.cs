namespace SchemaForge.EFCore.Generation;

/// <summary>Options controlling <see cref="EfCoreGenerator"/> output.</summary>
public sealed class EfCoreGeneratorOptions
{
    /// <summary>
    /// Whether to emit <c>IEntityTypeConfiguration&lt;T&gt;</c> classes and wire them into
    /// the generated <c>DbContext</c>. Defaults to <c>true</c>.
    /// </summary>
    public bool GenerateConfigurationClasses { get; set; } = true;

    /// <summary>
    /// Whether to also emit data annotations (<c>[Key]</c>, <c>[Required]</c>,
    /// <c>[MaxLength]</c>, <c>[Column]</c>, <c>[Precision]</c>, <c>[Index]</c>, and
    /// <c>[PrimaryKey]</c>) on the generated entity classes. Fluent configuration is still
    /// emitted and remains authoritative when both are present. Defaults to <c>false</c>.
    /// </summary>
    public bool GenerateDataAnnotations { get; set; }
}
