using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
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
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true,
    };

    /// <summary>Parses a PDC definition from a JSON string.</summary>
    public static PdcDocument Parse(string json)
    {
        try
        {
            var document = JsonSerializer.Deserialize<PdcDocument>(json, Options)
                ?? throw new PdcFormatException("The PDC document is empty or null.");
            PdcValidation.RejectNullCollections(document);
            ValidateVersion(document);
            return document;
        }
        catch (JsonException ex)
        {
            throw InvalidJson(ex);
        }
    }

    /// <summary>Parses a PDC definition from a JSON stream.</summary>
    public static async Task<PdcDocument> ParseAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        try
        {
            var document = await JsonSerializer.DeserializeAsync<PdcDocument>(stream, Options, cancellationToken).ConfigureAwait(false)
                ?? throw new PdcFormatException("The PDC document is empty or null.");
            PdcValidation.RejectNullCollections(document);
            ValidateVersion(document);
            return document;
        }
        catch (JsonException ex)
        {
            throw InvalidJson(ex);
        }
    }

    /// <summary>
    /// Validates that <paramref name="json"/> is a well-formed PDC document without
    /// generating any code. Format-level problems throw <see cref="PdcFormatException"/>.
    /// </summary>
    public static void Validate(string json) => _ = Parse(json);

    /// <summary>
    /// Validates that <paramref name="stream"/> contains a well-formed PDC document without
    /// generating any code. Format-level problems throw <see cref="PdcFormatException"/>.
    /// </summary>
    public static async Task ValidateAsync(Stream stream, CancellationToken cancellationToken = default)
        => _ = await ParseAsync(stream, cancellationToken).ConfigureAwait(false);

    /// <summary>Serializes a PDC definition to indented JSON.</summary>
    public static string Serialize(PdcDocument document)
        => JsonSerializer.Serialize(document, Options);

    private static PdcFormatException InvalidJson(JsonException ex)
    {
        var location = string.IsNullOrEmpty(ex.Path) ? string.Empty : $" at '{ex.Path}'";
        return new PdcFormatException($"The PDC document contains invalid JSON{location}: {ex.Message}", ex);
    }

    private static void ValidateVersion(PdcDocument document)
    {
        if (string.IsNullOrWhiteSpace(document.Version))
            throw new PdcFormatException(
                $"The PDC document must declare a 'version' (for example \"{PdcDocument.CurrentVersion}\").");

        var major = document.Version.Split('.')[0];
        if (!int.TryParse(major, NumberStyles.None, CultureInfo.InvariantCulture, out var majorVersion)
            || majorVersion != 1)
        {
            throw new PdcFormatException(
                $"Unsupported PDC version '{document.Version}'. This library supports PDC version 1.x.");
        }
    }
}
