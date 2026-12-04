namespace SchemaForge.EFCore.Generation;

/// <summary>Options controlling <see cref="EfCoreGenerator"/> output.</summary>
public sealed class EfCoreGeneratorOptions
{
    /// <summary>
    /// Whether to emit <c>IEntityTypeConfiguration&lt;T&gt;</c> classes and wire them into
    /// the generated <c>DbContext</c>. Defaults to <c>true</c>.
    /// </summary>
    /// <remarks>
    /// When disabled, the generator emits the equivalent data annotations on the entity classes
    /// (keys, indexes, table and column names, lengths, precision, relationships, and delete
    /// behavior) so no model metadata is lost. Metadata that data annotations cannot express —
    /// a <c>defaultValue</c>, a composite foreign key, or a many-to-many <c>joinTable</c> — causes
    /// the generator to throw <see cref="PdcFormatException"/> instead of silently dropping it.
    /// </remarks>
    public bool GenerateConfigurationClasses { get; set; } = true;

    /// <summary>
    /// Whether to also emit data annotations (<c>[Key]</c>, <c>[Required]</c>,
    /// <c>[MaxLength]</c>, <c>[Column]</c>, <c>[Precision]</c>, <c>[Index]</c>, and
    /// <c>[PrimaryKey]</c>) on the generated entity classes. Fluent configuration is still
    /// emitted and remains authoritative when both are present. Data annotations are emitted
    /// regardless of this setting when <see cref="GenerateConfigurationClasses"/> is <c>false</c>
    /// because they are then the model's only representation. Defaults to <c>false</c>.
    /// </summary>
    public bool GenerateDataAnnotations { get; set; }

    /// <summary>
    /// Whether to emit an <c>IDesignTimeDbContextFactory&lt;TContext&gt;</c> implementation so
    /// that <c>dotnet ef</c> can create the context for migrations without extra setup.
    /// The generated factory uses the parameterless constructor, so the consuming project must
    /// configure the relational provider by implementing the generated
    /// <c>OnConfiguringPartial</c> hook in its own partial-class file. The project must also
    /// reference <c>Microsoft.EntityFrameworkCore.Design</c>. Defaults to <c>false</c>.
    /// </summary>
    public bool GenerateDesignTimeFactory { get; set; }
}
