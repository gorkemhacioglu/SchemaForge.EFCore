using System.Globalization;
using System.Text.RegularExpressions;

namespace SchemaForge.EFCore.Generation;

/// <summary>
/// Normalizes arbitrary names into valid C# PascalCase identifiers. Unicode letters, marks,
/// and digits are preserved; every other character is treated as a word separator.
/// </summary>
internal static class NameNormalizer
{
    private static readonly Regex WordSeparator = new(@"[^\p{L}\p{M}\p{N}]+", RegexOptions.Compiled);

    /// <summary>C# reserved keywords, which cannot appear unescaped in a namespace segment.</summary>
    private static readonly HashSet<string> ReservedKeywords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
        "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
        "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
        "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
        "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
        "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
        "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true",
        "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual",
        "void", "volatile", "while",
    };

    /// <summary>Converts a name (snake_case, kebab-case, camelCase) to PascalCase.</summary>
    public static string PascalCase(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "_";

        var words = WordSeparator.Split(name)
            .Where(static s => s.Length > 0)
            .SelectMany(SplitCamelCase)
            .Where(static s => s.Length > 0)
            .Select(static w => char.ToUpperInvariant(w[0]) + w.Substring(1).ToLowerInvariant());

        var result = string.Concat(words);
        if (result.Length == 0)
            return "_";

        // A C# identifier must start with a letter or underscore. Names that start with a
        // digit (or a combining mark) get an underscore prefix instead of being rejected.
        var first = result[0];
        if (!char.IsLetter(first) && first != '_')
            return "_" + result;
        return result;
    }

    /// <summary>Converts a name to a valid C# identifier (PascalCase).</summary>
    public static string Identifier(string? name) => PascalCase(name);

    /// <summary>
    /// Validates that <paramref name="name"/> is a dotted C# namespace whose every segment is a
    /// legal, non-reserved identifier, and returns it unchanged. Validating (rather than
    /// rewriting) keeps a PDC namespace stable while guaranteeing it cannot inject code.
    /// </summary>
    /// <exception cref="PdcFormatException">
    /// The namespace is empty or any of its segments is not a valid C# identifier.
    /// </exception>
    public static string NamespaceName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new PdcFormatException("The namespace must be a non-empty dotted C# identifier.");

        foreach (var segment in name.Split('.'))
        {
            if (!IsValidIdentifier(segment) || ReservedKeywords.Contains(segment))
                throw new PdcFormatException(
                    $"Namespace '{name}' contains an invalid C# identifier segment '{segment}'.");
        }

        return name;
    }

    private static bool IsValidIdentifier(string value)
    {
        if (value.Length == 0)
            return false;
        if (!char.IsLetter(value[0]) && value[0] != '_')
            return false;

        for (var i = 1; i < value.Length; i++)
        {
            var c = value[i];
            if (char.IsLetterOrDigit(c) || c == '_')
                continue;

            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category is not (UnicodeCategory.NonSpacingMark
                or UnicodeCategory.SpacingCombiningMark
                or UnicodeCategory.ConnectorPunctuation
                or UnicodeCategory.Format))
            {
                return false;
            }
        }

        return true;
    }

    private static IEnumerable<string> SplitCamelCase(string word)
    {
        if (word.Length == 0)
            yield break;

        var start = 0;
        for (var i = 1; i < word.Length; i++)
        {
            var prevUpper = char.IsUpper(word[i - 1]);
            var currUpper = char.IsUpper(word[i]);
            var nextLower = i + 1 < word.Length && char.IsLower(word[i + 1]);

            if (currUpper && !prevUpper)
            {
                yield return word.Substring(start, i - start);
                start = i;
            }
            else if (currUpper && prevUpper && nextLower)
            {
                yield return word.Substring(start, i - start);
                start = i;
            }
        }

        yield return word.Substring(start);
    }
}
