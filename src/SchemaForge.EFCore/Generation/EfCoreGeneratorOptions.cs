namespace SchemaForge.EFCore.Generation;

/// <summary>Options controlling <see cref="EfCoreGenerator"/> output.</summary>
public sealed class EfCoreGeneratorOptions
{
    /// <summary>
    /// Whether to emit <c>IEntityTypeConfiguration&lt;T&gt;</c> classes and wire them into
    /// the generated <c>DbContext</c>. Defaults to <c>true</c>.
    /// </summary>
    public bool GenerateConfigurationClasses { get; set; } = true;
}
