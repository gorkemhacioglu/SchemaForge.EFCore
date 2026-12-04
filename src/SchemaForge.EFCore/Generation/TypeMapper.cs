using SchemaForge.EFCore.Model;

namespace SchemaForge.EFCore.Generation;

/// <summary>Maps PDC property types to CLR type names.</summary>
internal static class TypeMapper
{
    /// <summary>Returns whether <paramref name="type"/> (already trimmed and lower-cased) is a supported PDC type.</summary>
    public static bool IsKnownScalarType(string type)
    {
        if (type is "string" or
            "int" or "int32" or
            "long" or "int64" or
            "short" or "int16" or
            "guid" or "uuid" or
            "bool" or "boolean" or
            "decimal" or
            "double" or
            "float" or "single" or
            "datetime" or
            "datetimeoffset" or
            "byte[]" or "bytes" or "binary" or
            "enum")
        {
            return true;
        }

        // Collection types use a trailing [] (byte[] is already handled above).
        return type.EndsWith("[]", StringComparison.Ordinal)
            && (type[..^2] == "enum" || IsKnownScalarType(type[..^2]));
    }

    /// <summary>
    /// Returns the non-nullable and nullable CLR type names for a property.
    /// </summary>
    public static (string ValueType, string NullableType) Map(PdcProperty property)
    {
        var type = (property.Type ?? "string").Trim().ToLowerInvariant();

        switch (type)
        {
            case "string":
                return ("string", "string?");
            case "int":
            case "int32":
                return ("int", "int?");
            case "long":
            case "int64":
                return ("long", "long?");
            case "short":
            case "int16":
                return ("short", "short?");
            case "guid":
            case "uuid":
                return ("Guid", "Guid?");
            case "bool":
            case "boolean":
                return ("bool", "bool?");
            case "decimal":
                return ("decimal", "decimal?");
            case "double":
                return ("double", "double?");
            case "float":
            case "single":
                return ("float", "float?");
            case "datetime":
                return ("DateTime", "DateTime?");
            case "datetimeoffset":
                return ("DateTimeOffset", "DateTimeOffset?");
            case "byte[]":
            case "bytes":
            case "binary":
                return ("byte[]", "byte[]?");
            case "enum":
                var enumType = property.EnumType;
                if (string.IsNullOrWhiteSpace(enumType))
                    throw new PdcFormatException($"Property '{property.Name}' declares type 'enum' but no 'enumType' was supplied.");
                var enumIdentifier = NameNormalizer.Identifier(enumType);
                return (enumIdentifier, enumIdentifier + "?");
            default:
                // Collections: map the element type (enum[] uses EnumType) and append [].
                if (type.EndsWith("[]", StringComparison.Ordinal))
                {
                    var elementType = type[..^2];
                    var element = elementType == "enum"
                        ? Map(new PdcProperty { Name = property.Name, Type = "enum", EnumType = property.EnumType })
                        : Map(new PdcProperty { Name = property.Name, Type = elementType });
                    return (element.ValueType + "[]", element.ValueType + "[]?");
                }

                throw new PdcFormatException($"Unknown property type '{property.Type}' on property '{property.Name}'.");
        }
    }
}
