using SchemaForge.EFCore.Model;

namespace SchemaForge.EFCore;

/// <summary>
/// Structural checks shared by <see cref="PdcParser"/> and <see cref="Generation.EfCoreGenerator"/>.
/// Rejects documents that deserialize with null collections or null entries so callers get a
/// clear <see cref="PdcFormatException"/> instead of a <see cref="NullReferenceException"/>.
/// </summary>
internal static class PdcValidation
{
    /// <summary>Throws when a collection required for generation is null or contains a null entry.</summary>
    public static void RejectNullCollections(PdcDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document.Entities is null)
            throw new PdcFormatException("The PDC document is missing the required 'entities' array.");
        if (document.Enums is null)
            throw new PdcFormatException("The PDC document 'enums' collection must be an array when present, not null.");

        for (var i = 0; i < document.Entities.Count; i++)
        {
            var entity = document.Entities[i];
            if (entity is null)
                throw new PdcFormatException($"The 'entities' array contains a null entry at index {i}.");

            var label = string.IsNullOrWhiteSpace(entity.Name) ? $"entity at index {i}" : $"entity '{entity.Name}'";

            if (entity.Properties is null)
                throw new PdcFormatException($"The {label} has a null 'properties' collection; use an array of property definitions.");
            if (entity.PrimaryKey is null)
                throw new PdcFormatException($"The {label} has a null 'primaryKey' collection; use an array of property names.");
            if (entity.Indexes is null)
                throw new PdcFormatException($"The {label} has a null 'indexes' collection; use an array of index definitions.");
            if (entity.Relationships is null)
                throw new PdcFormatException($"The {label} has a null 'relationships' collection; use an array of relationship definitions.");

            foreach (var property in entity.Properties)
                if (property is null)
                    throw new PdcFormatException($"The 'properties' collection on {label} contains a null entry.");

            foreach (var index in entity.Indexes)
            {
                if (index is null)
                    throw new PdcFormatException($"The 'indexes' collection on {label} contains a null entry.");
                if (index.Properties is null)
                    throw new PdcFormatException($"An index on {label} has a null 'properties' collection; use an array of property names.");
            }

            foreach (var relationship in entity.Relationships)
            {
                if (relationship is null)
                    throw new PdcFormatException($"The 'relationships' collection on {label} contains a null entry.");
                if (relationship.ForeignKey is null)
                    throw new PdcFormatException($"A relationship on {label} has a null 'foreignKey' collection; use an array of property names.");
            }
        }

        for (var i = 0; i < document.Enums.Count; i++)
        {
            var enumDefinition = document.Enums[i];
            if (enumDefinition is null)
                throw new PdcFormatException($"The 'enums' array contains a null entry at index {i}.");

            var label = string.IsNullOrWhiteSpace(enumDefinition.Name) ? $"enum at index {i}" : $"enum '{enumDefinition.Name}'";
            if (enumDefinition.Values is null)
                throw new PdcFormatException($"The {label} has a null 'values' collection; use an array of enum members.");

            foreach (var value in enumDefinition.Values)
                if (value is null)
                    throw new PdcFormatException($"The 'values' collection on {label} contains a null entry.");
        }
    }
}
