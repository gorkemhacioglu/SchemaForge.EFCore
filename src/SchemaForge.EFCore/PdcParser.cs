using System.Text.Json;
using SchemaForge.EFCore.Model;

namespace SchemaForge.EFCore;

/// <summary>Reads and writes PDC (Persistence Data Contract) definitions as JSON.</summary>
public static class PdcParser
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
    };

    /// <summary>Parses a PDC definition from a JSON string.</summary>
    public static PdcDocument Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<PdcDocument>(json, Options)
                ?? throw new PdcFormatException("The PDC document is empty or null.");
        }
        catch (JsonException ex)
        {
            throw new PdcFormatException("The PDC document contains invalid JSON.", ex);
        }
    }

    /// <summary>Parses a PDC definition from a JSON stream.</summary>
    public static async Task<PdcDocument> ParseAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        try
        {
            return await JsonSerializer.DeserializeAsync<PdcDocument>(stream, Options, cancellationToken).ConfigureAwait(false)
                ?? throw new PdcFormatException("The PDC document is empty or null.");
        }
        catch (JsonException ex)
        {
            throw new PdcFormatException("The PDC document contains invalid JSON.", ex);
        }
    }

    /// <summary>Serializes a PDC definition to indented JSON.</summary>
    public static string Serialize(PdcDocument document)
        => JsonSerializer.Serialize(document, Options);
}
