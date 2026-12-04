namespace SchemaForge.EFCore.Model;

/// <summary>A scalar property of an entity.</summary>
public sealed class PdcProperty
{
    /// <summary>The property (and default column) name.</summary>
    public string Name { get; set; } = "";

    /// <summary>
    /// The property type. One of: <c>string</c>, <c>int</c>, <c>long</c>, <c>short</c>,
    /// <c>guid</c>, <c>bool</c>, <c>decimal</c>, <c>double</c>, <c>float</c>, <c>dateTime</c>,
    /// <c>dateTimeOffset</c>, <c>byte[]</c>, or <c>enum</c>. A collection is expressed by
    /// appending <c>[]</c> to a scalar type (for example <c>string[]</c> or <c>int[]</c>);
    /// <c>enum[]</c> additionally requires <see cref="EnumType"/>.
    /// </summary>
    public string Type { get; set; } = "string";

    /// <summary>Whether the property is non-nullable.</summary>
    public bool Required { get; set; }

    /// <summary>Maximum string length (maps to <c>HasMaxLength</c>).</summary>
    public int? MaxLength { get; set; }

    /// <summary>Decimal precision (maps to <c>HasPrecision</c>).</summary>
    public int? Precision { get; set; }

    /// <summary>Decimal scale (maps to <c>HasPrecision</c>).</summary>
    public int? Scale { get; set; }

    /// <summary>Explicit SQL column name.</summary>
    public string? Column { get; set; }

    /// <summary>Explicit SQL column type (maps to <c>HasColumnType</c>).</summary>
    public string? ColumnType { get; set; }

    /// <summary>Default value literal (maps to <c>HasDefaultValue</c>).</summary>
    public string? DefaultValue { get; set; }

    /// <summary>The C# enum type name when <see cref="Type"/> is <c>enum</c>.</summary>
    public string? EnumType { get; set; }
}
