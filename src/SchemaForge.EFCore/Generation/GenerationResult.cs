namespace SchemaForge.EFCore.Generation;

/// <summary>A single generated source file.</summary>
/// <param name="Name">The file path relative to the output directory.</param>
/// <param name="Content">The generated C# source text.</param>
public sealed record GeneratedFile(string Name, string Content);

/// <summary>The result of a generation run: the set of generated source files.</summary>
public sealed class GenerationResult
{
    /// <summary>The generated source files, keyed by relative output path.</summary>
    public IReadOnlyList<GeneratedFile> Files { get; init; } = Array.Empty<GeneratedFile>();

    /// <summary>Writes every generated file under <paramref name="outputDirectory"/>.</summary>
    /// <exception cref="InvalidOperationException">
    /// A generated file name is empty, absolute, or resolves outside
    /// <paramref name="outputDirectory"/>.
    /// </exception>
    public void WriteTo(string outputDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);

        var root = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(root);

        var rootPrefix = Path.TrimEndingDirectorySeparator(root);
        if (!Path.EndsInDirectorySeparator(rootPrefix))
            rootPrefix += Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        foreach (var file in Files)
        {
            var fullPath = ResolvePath(root, rootPrefix, comparison, file.Name);

            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            File.WriteAllText(fullPath, file.Content);
        }
    }

    /// <summary>Writes every generated file under <paramref name="outputDirectory"/> asynchronously.</summary>
    /// <exception cref="InvalidOperationException">
    /// A generated file name is empty, absolute, or resolves outside
    /// <paramref name="outputDirectory"/>.
    /// </exception>
    public async Task WriteToAsync(string outputDirectory, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);

        var root = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(root);

        var rootPrefix = Path.TrimEndingDirectorySeparator(root);
        if (!Path.EndsInDirectorySeparator(rootPrefix))
            rootPrefix += Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        foreach (var file in Files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fullPath = ResolvePath(root, rootPrefix, comparison, file.Name);

            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            await File.WriteAllTextAsync(fullPath, file.Content, cancellationToken).ConfigureAwait(false);
        }
    }

    private static string ResolvePath(string root, string rootPrefix, StringComparison comparison, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("A generated file has an empty name.");

        if (Path.IsPathRooted(name))
            throw new InvalidOperationException(
                $"Generated file name '{name}' must be relative to the output directory.");

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(Path.Combine(root, name));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new InvalidOperationException(
                $"Generated file name '{name}' is not a valid relative path.", ex);
        }

        // Compare the fully resolved path against the output root (with a trailing separator, so
        // a sibling like "output-evil" is not mistaken for a child of "output").
        if (string.Equals(fullPath, Path.TrimEndingDirectorySeparator(root), comparison)
            || !fullPath.StartsWith(rootPrefix, comparison))
        {
            throw new InvalidOperationException(
                $"Generated file name '{name}' resolves outside the output directory '{root}'.");
        }

        return fullPath;
    }
}
