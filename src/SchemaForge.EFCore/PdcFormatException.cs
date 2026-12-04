namespace SchemaForge.EFCore;

/// <summary>
/// Thrown when a PDC (Persistence Data Contract) definition is malformed or violates
/// the documented schema.
/// </summary>
public sealed class PdcFormatException : Exception
{
    /// <summary>Initializes a new instance with the specified error message.</summary>
    public PdcFormatException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance with the specified error message and inner exception.</summary>
    public PdcFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
