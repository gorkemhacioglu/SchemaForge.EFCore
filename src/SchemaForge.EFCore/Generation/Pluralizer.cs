namespace SchemaForge.EFCore.Generation;

/// <summary>A small, best-effort English pluralizer for default <c>DbSet</c> and collection names.</summary>
internal static class Pluralizer
{
    private static readonly Dictionary<string, string> Irregular = new(StringComparer.OrdinalIgnoreCase)
    {
        ["person"] = "People",
        ["child"] = "Children",
        ["mouse"] = "Mice",
        ["goose"] = "Geese",
        ["foot"] = "Feet",
        ["tooth"] = "Teeth",
        ["man"] = "Men",
        ["woman"] = "Women",
        ["datum"] = "Data",
        ["criterion"] = "Criteria",
        ["index"] = "Indices",
        ["analysis"] = "Analyses",
    };

    /// <summary>Returns the plural form of <paramref name="singular"/>, preserving its casing.</summary>
    public static string Pluralize(string? singular)
    {
        if (string.IsNullOrEmpty(singular))
            return singular ?? string.Empty;

        if (Irregular.TryGetValue(singular, out var irregular))
            return irregular;

        if (singular.Length > 1
            && singular.EndsWith("y", StringComparison.OrdinalIgnoreCase)
            && !"aeiou".Contains(singular[singular.Length - 2], StringComparison.OrdinalIgnoreCase))
        {
            return singular.Substring(0, singular.Length - 1) + "ies";
        }

        if (singular.EndsWith("s", StringComparison.OrdinalIgnoreCase)
            || singular.EndsWith("x", StringComparison.OrdinalIgnoreCase)
            || singular.EndsWith("z", StringComparison.OrdinalIgnoreCase)
            || singular.EndsWith("ch", StringComparison.OrdinalIgnoreCase)
            || singular.EndsWith("sh", StringComparison.OrdinalIgnoreCase))
        {
            return singular + "es";
        }

        return singular + "s";
    }
}
