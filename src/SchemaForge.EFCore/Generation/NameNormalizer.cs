using System.Text.RegularExpressions;

namespace SchemaForge.EFCore.Generation;

/// <summary>Normalizes arbitrary names into valid C# PascalCase identifiers.</summary>
public static class NameNormalizer
{
    private static readonly Regex WordSeparator = new(@"[^A-Za-z0-9]+", RegexOptions.Compiled);
    private static readonly Regex StartsWithDigit = new(@"^\d", RegexOptions.Compiled);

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
        if (StartsWithDigit.IsMatch(result))
            return "_" + result;
        return result;
    }

    /// <summary>Converts a name to a valid C# identifier (PascalCase).</summary>
    public static string Identifier(string? name) => PascalCase(name);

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
