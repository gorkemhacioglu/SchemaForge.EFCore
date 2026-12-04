using SchemaForge.EFCore.Generation;
using SchemaForge.EFCore.Model;

namespace SchemaForge.EFCore;

/// <summary>
/// Entry point for generating EF Core Code First models from PDC definitions.
/// Named <c>SchemaForgeGenerator</c> rather than <c>SchemaForge</c> so that the type does not
/// collide with the root <c>SchemaForge</c> namespace when consumers import
/// <c>using SchemaForge.EFCore;</c>.
/// </summary>
public static class SchemaForgeGenerator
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

    /// <summary>Generates models from a PDC definition supplied as JSON, asynchronously.</summary>
    public static Task<GenerationResult> GenerateAsync(
        string pdcJson,
        EfCoreGeneratorOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Generate(pdcJson, options));
    }

    /// <summary>Generates models from a PDC definition read from a stream, asynchronously.</summary>
    public static async Task<GenerationResult> GenerateAsync(
        Stream pdcJson,
        EfCoreGeneratorOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pdcJson);
        var document = await PdcParser.ParseAsync(pdcJson, cancellationToken).ConfigureAwait(false);
        return Generate(document, options);
    }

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

    /// <summary>
    /// Validates a PDC definition supplied as JSON without generating any code. Throws
    /// <see cref="PdcFormatException"/> when the document is malformed or semantically invalid.
    /// </summary>
    public static void Validate(string pdcJson, EfCoreGeneratorOptions? options = null)
        => Validate(PdcParser.Parse(pdcJson), options);

    /// <summary>
    /// Validates a <see cref="PdcDocument"/> without generating any code. Throws
    /// <see cref="PdcFormatException"/> when the document is semantically invalid.
    /// </summary>
    public static void Validate(PdcDocument document, EfCoreGeneratorOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        _ = new EfCoreGenerator(document, options);
    }
}
