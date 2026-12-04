using System.Globalization;
using System.Text;

namespace SchemaForge.EFCore.Generation;

/// <summary>
/// Produces text that is safe to embed in generated C# source. Values that originate from a
/// PDC document (table, schema, column, column type, index name, default value, ...) must pass
/// through here before they are interpolated into a string literal.
/// </summary>
internal static class CSharpLiteral
{
    /// <summary>
    /// Returns <paramref name="value"/> as a double-quoted C# string literal with every
    /// character that is special inside a literal escaped. Untrusted input can therefore never
    /// terminate the literal, start a comment, or inject statements.
    /// </summary>
    public static string String(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        var builder = new StringBuilder(value.Length + 2);
        builder.Append('"');

        foreach (var c in value)
        {
            switch (c)
            {
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\0':
                    builder.Append("\\0");
                    break;
                case '\a':
                    builder.Append("\\a");
                    break;
                case '\b':
                    builder.Append("\\b");
                    break;
                case '\f':
                    builder.Append("\\f");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                case '\v':
                    builder.Append("\\v");
                    break;
                default:
                    // Escape the remaining control characters and the Unicode line/paragraph
                    // separators so a value can never break out of the line it is emitted on.
                    var category = CharUnicodeInfo.GetUnicodeCategory(c);
                    if (char.IsControl(c)
                        || category is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                    {
                        builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        builder.Append(c);
                    }

                    break;
            }
        }

        builder.Append('"');
        return builder.ToString();
    }
}
