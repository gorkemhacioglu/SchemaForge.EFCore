using SchemaForge.EFCore.Generation;
using SchemaForge.EFCore.Model;

namespace SchemaForge.EFCore;

/// <summary>Entry point for generating EF Core Code First models from PDC definitions.</summary>
public static class SchemaForge
{
    /// <summary>Generates models from a PDC definition supplied as JSON.</summary>
    public static GenerationResult Generate(string pdcJson, EfCoreGeneratorOptions? options = null)
    {
        var document = PdcParser.Parse(pdcJson);
        return Generate(document, options);
    }

    /// <summary>Generates models from a <see cref="PdcDocument"/>.</summary>
    public static GenerationResult Generate(PdcDocument document, EfCoreGeneratorOptions? options = null)
        => new EfCoreGenerator(document, options).Generate();

    /// <summary>Generates models from a PDC definition stored in a file.</summary>
    public static async Task<GenerationResult> GenerateFromPdcFileAsync(
        string path,
        EfCoreGeneratorOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(path);
        var document = await PdcParser.ParseAsync(stream, cancellationToken).ConfigureAwait(false);
        return Generate(document, options);
    }
}
