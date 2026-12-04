using SchemaForge.EFCore.Model;

namespace SchemaForge.EFCore.Generation;

/// <summary>Maps PDC property types to CLR type names.</summary>
internal static class TypeMapper
{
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
                return ("byte[]", "byte[]");
            case "enum":
                var enumType = property.EnumType;
                if (string.IsNullOrWhiteSpace(enumType))
                    throw new PdcFormatException($"Property '{property.Name}' declares type 'enum' but no 'enumType' was supplied.");
                return (enumType, enumType + "?");
            default:
                throw new PdcFormatException($"Unknown property type '{property.Type}' on property '{property.Name}'.");
        }
    }
}
