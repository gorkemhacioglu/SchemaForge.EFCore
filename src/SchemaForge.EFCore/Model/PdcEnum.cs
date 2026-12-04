namespace SchemaForge.EFCore.Model;

/// <summary>A C# enum type declared at the top level of a <see cref="PdcDocument"/>.</summary>
public sealed class PdcEnum
{
    /// <summary>The C# enum type name.</summary>
    public string Name { get; set; } = "";

    /// <summary>The enum members, in declaration order.</summary>
    public List<PdcEnumValue> Values { get; set; } = new();
}
