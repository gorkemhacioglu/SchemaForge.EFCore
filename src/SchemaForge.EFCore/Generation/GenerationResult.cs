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
    public void WriteTo(string outputDirectory)
    {
        ArgumentNullException.ThrowIfNull(outputDirectory);
        Directory.CreateDirectory(outputDirectory);

        foreach (var file in Files)
        {
            var fullPath = Path.GetFullPath(Path.Combine(outputDirectory, file.Name));
            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            File.WriteAllText(fullPath, file.Content);
        }
    }
}
