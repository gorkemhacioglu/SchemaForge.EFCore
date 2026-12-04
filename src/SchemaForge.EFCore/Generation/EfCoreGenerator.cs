using SchemaForge.EFCore.Model;

namespace SchemaForge.EFCore.Generation;

/// <summary>
/// Generates EF Core Code First artifacts — entity classes, a <c>DbContext</c>, and
/// <c>IEntityTypeConfiguration&lt;T&gt;</c> classes — from a <see cref="PdcDocument"/>.
/// </summary>
public sealed class EfCoreGenerator
{
    private readonly PdcDocument _document;
    private readonly EfCoreGeneratorOptions _options;

    /// <summary>Initializes a generator for the supplied document.</summary>
    /// <param name="document">The PDC document to generate from. Must not be null.</param>
    /// <param name="options">Generation options; defaults are used when omitted.</param>
    public EfCoreGenerator(PdcDocument document, EfCoreGeneratorOptions? options = null)
    {
        _document = document ?? throw new ArgumentNullException(nameof(document));
        _options = options ?? new EfCoreGeneratorOptions();
        Validate();
    }

    /// <summary>Generates all source files for the document.</summary>
    public GenerationResult Generate()
    {
        var files = new List<GeneratedFile>();

        foreach (var enumDefinition in _document.Enums)
            files.Add(new GeneratedFile($"{NameNormalizer.Identifier(enumDefinition.Name)}.cs", GenerateEnum(enumDefinition)));

        foreach (var entity in _document.Entities)
            files.Add(new GeneratedFile($"{NameNormalizer.Identifier(entity.Name)}.cs", GenerateEntity(entity)));

        if (_options.GenerateConfigurationClasses)
        {
            foreach (var entity in _document.Entities)
                files.Add(new GeneratedFile($"{NameNormalizer.Identifier(entity.Name)}Configuration.cs", GenerateConfiguration(entity)));
        }

        files.Add(new GeneratedFile($"{NameNormalizer.Identifier(_document.DbContextName)}.cs", GenerateDbContext()));

        return new GenerationResult { Files = files };
    }

    private void Validate()
    {
        if (_document.Entities.Count == 0)
            throw new PdcFormatException("The PDC document defines no entities.");

        var entityNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entity in _document.Entities)
        {
            if (string.IsNullOrWhiteSpace(entity.Name))
                throw new PdcFormatException("An entity is missing a name.");
            if (!entityNames.Add(entity.Name))
                throw new PdcFormatException($"Duplicate entity name '{entity.Name}'.");

            var propertyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in entity.Properties)
            {
                if (string.IsNullOrWhiteSpace(property.Name))
                    throw new PdcFormatException($"A property on entity '{entity.Name}' is missing a name.");
                if (!propertyNames.Add(property.Name))
                    throw new PdcFormatException($"Duplicate property '{property.Name}' on entity '{entity.Name}'.");
            }

            foreach (var key in entity.PrimaryKey)
                if (!propertyNames.Contains(key))
                    throw new PdcFormatException($"Primary key property '{key}' is not defined on entity '{entity.Name}'.");

            foreach (var index in entity.Indexes)
                foreach (var property in index.Properties)
                    if (!propertyNames.Contains(property))
                        throw new PdcFormatException($"Index property '{property}' is not defined on entity '{entity.Name}'.");
        }

        var enumNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var enumDefinition in _document.Enums)
        {
            if (string.IsNullOrWhiteSpace(enumDefinition.Name))
                throw new PdcFormatException("An enum is missing a name.");
            if (!enumNames.Add(enumDefinition.Name))
                throw new PdcFormatException($"Duplicate enum name '{enumDefinition.Name}'.");
            if (entityNames.Contains(enumDefinition.Name))
                throw new PdcFormatException($"Enum name '{enumDefinition.Name}' collides with an entity name.");
            if (enumDefinition.Values.Count == 0)
                throw new PdcFormatException($"Enum '{enumDefinition.Name}' declares no values.");

            var valueNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var value in enumDefinition.Values)
            {
                if (string.IsNullOrWhiteSpace(value.Name))
                    throw new PdcFormatException($"A value on enum '{enumDefinition.Name}' is missing a name.");
                if (!valueNames.Add(value.Name))
                    throw new PdcFormatException($"Duplicate value '{value.Name}' on enum '{enumDefinition.Name}'.");
            }
        }

        foreach (var (source, relationship) in AllRelationships())
        {
            if (!entityNames.Contains(relationship.Target))
                throw new PdcFormatException($"Relationship target '{relationship.Target}' on entity '{source.Name}' is not a defined entity.");

            var type = RelationshipType(relationship);
            if (type is "one-to-many" or "one-to-one")
            {
                var dependent = FindEntity(relationship.Target)!;
                foreach (var foreignKey in relationship.ForeignKey)
                {
                    if (!dependent.Properties.Any(p => string.Equals(p.Name, foreignKey, StringComparison.OrdinalIgnoreCase)))
                        throw new PdcFormatException(
                            $"Foreign key property '{foreignKey}' referenced by '{source.Name} -> {relationship.Target}' is not defined on entity '{relationship.Target}'.");
                }
            }
            else if (type != "many-to-many")
            {
                throw new PdcFormatException($"Unknown relationship type '{relationship.Type}' on entity '{source.Name}'.");
            }
        }
    }

    private string GenerateEntity(PdcEntity entity)
    {
        var className = NameNormalizer.Identifier(entity.Name);
        var members = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var writer = new CodeWriter();

        writer.Line("// <auto-generated />");
        writer.Line("#nullable enable");
        writer.Line("using System;");
        writer.Line("using System.Collections.Generic;");
        if (_options.GenerateDataAnnotations)
        {
            writer.Line("using System.ComponentModel.DataAnnotations;");
            writer.Line("using Microsoft.EntityFrameworkCore;");
        }
        writer.Line();
        writer.Line($"namespace {_document.Namespace};");
        writer.Line();

        if (_options.GenerateDataAnnotations)
            EmitEntityDataAnnotations(writer, entity);

        writer.Open($"public partial class {className}");

        foreach (var property in entity.Properties)
        {
            if (_options.GenerateDataAnnotations)
                EmitPropertyDataAnnotations(writer, entity, property);

            var (valueType, nullableType) = TypeMapper.Map(property);
            var type = property.Required ? valueType : nullableType;
            var name = NameNormalizer.Identifier(property.Name);
            members.Add(name);
            var initializer = property.Required && RequiresNullForgiving(property.Type) ? " = null!;" : string.Empty;
            writer.Line($"public {type} {name} {{ get; set; }}{initializer}");
        }

        if (entity.Properties.Count > 0)
            writer.Line();

        // Incoming relationships: this entity is the dependent/target side.
        foreach (var (source, relationship) in AllRelationships())
        {
            if (!string.Equals(relationship.Target, entity.Name, StringComparison.OrdinalIgnoreCase))
                continue;

            var sourceName = NameNormalizer.Identifier(source.Name);
            var isManyToMany = IsManyToMany(relationship);
            var navigation = NameNormalizer.Identifier(
                string.IsNullOrWhiteSpace(relationship.InverseNavigation)
                    ? (isManyToMany ? Pluralizer.Pluralize(sourceName) : sourceName)
                    : relationship.InverseNavigation);

            if (!members.Add(navigation))
                continue;

            if (isManyToMany)
                writer.Line($"public ICollection<{sourceName}> {navigation} {{ get; set; }} = new List<{sourceName}>();");
            else
                writer.Line($"public {sourceName}? {navigation} {{ get; set; }}");
        }

        // Outgoing relationships: declared on this entity.
        foreach (var relationship in entity.Relationships)
        {
            var targetName = NameNormalizer.Identifier(relationship.Target);
            var isOneToMany = IsOneToMany(relationship);
            var isManyToMany = IsManyToMany(relationship);
            var navigation = NameNormalizer.Identifier(
                string.IsNullOrWhiteSpace(relationship.Navigation)
                    ? (isOneToMany || isManyToMany ? Pluralizer.Pluralize(targetName) : targetName)
                    : relationship.Navigation);

            if (!members.Add(navigation))
                continue;

            if (isOneToMany || isManyToMany)
                writer.Line($"public ICollection<{targetName}> {navigation} {{ get; set; }} = new List<{targetName}>();");
            else
                writer.Line($"public {targetName}? {navigation} {{ get; set; }}");
        }

        writer.Close();
        return writer.ToString();
    }

    private string GenerateEnum(PdcEnum enumDefinition)
    {
        var writer = new CodeWriter();

        writer.Line("// <auto-generated />");
        writer.Line("#nullable enable");
        writer.Line();
        writer.Line($"namespace {_document.Namespace};");
        writer.Line();
        writer.Open($"public enum {NameNormalizer.Identifier(enumDefinition.Name)}");

        foreach (var value in enumDefinition.Values)
        {
            var suffix = value.Value.HasValue ? $" = {value.Value.Value}" : string.Empty;
            writer.Line($"{NameNormalizer.Identifier(value.Name)}{suffix},");
        }

        writer.Close();
        return writer.ToString();
    }

    private void EmitEntityDataAnnotations(CodeWriter writer, PdcEntity entity)
    {
        if (entity.PrimaryKey.Count > 1)
        {
            var keys = string.Join(", ", entity.PrimaryKey.Select(p => $"nameof({NameNormalizer.Identifier(p)})"));
            writer.Line($"[PrimaryKey({keys})]");
        }

        foreach (var index in entity.Indexes)
        {
            var properties = string.Join(", ", index.Properties.Select(p => $"nameof({NameNormalizer.Identifier(p)})"));
            var parts = new List<string> { properties };
            if (index.Unique)
                parts.Add("IsUnique = true");
            if (!string.IsNullOrWhiteSpace(index.Name))
                parts.Add($"Name = \"{index.Name}\"");
            writer.Line($"[Index({string.Join(", ", parts)})]");
        }
    }

    private static void EmitPropertyDataAnnotations(CodeWriter writer, PdcEntity entity, PdcProperty property)
    {
        var name = NameNormalizer.Identifier(property.Name);
        var type = (property.Type ?? "string").Trim().ToLowerInvariant();

        if (entity.PrimaryKey.Count == 1
            && string.Equals(entity.PrimaryKey[0], property.Name, StringComparison.OrdinalIgnoreCase))
        {
            writer.Line("[Key]");
        }

        if (property.Required)
            writer.Line("[Required]");
        if (property.MaxLength.HasValue)
            writer.Line($"[MaxLength({property.MaxLength.Value})]");
        if (!string.IsNullOrWhiteSpace(property.Column))
        {
            writer.Line(string.IsNullOrWhiteSpace(property.ColumnType)
                ? $"[Column(\"{property.Column}\")]"
                : $"[Column(\"{property.Column}\", TypeName = \"{property.ColumnType}\")]");
        }
        else if (!string.IsNullOrWhiteSpace(property.ColumnType))
        {
            writer.Line($"[Column(TypeName = \"{property.ColumnType}\")]");
        }

        if (type == "decimal" && (property.Precision.HasValue || property.Scale.HasValue))
            writer.Line($"[Precision({property.Precision ?? 18}, {property.Scale ?? 2})]");
    }

    private string GenerateConfiguration(PdcEntity entity)
    {
        var className = NameNormalizer.Identifier(entity.Name);
        var writer = new CodeWriter();

        writer.Line("// <auto-generated />");
        writer.Line("#nullable enable");
        writer.Line("using Microsoft.EntityFrameworkCore;");
        writer.Line("using Microsoft.EntityFrameworkCore.Metadata.Builders;");
        writer.Line();
        writer.Line($"namespace {_document.Namespace};");
        writer.Line();
        writer.Open($"public partial class {className}Configuration : IEntityTypeConfiguration<{className}>");
        writer.Open($"public void Configure(EntityTypeBuilder<{className}> builder)");

        var table = string.IsNullOrWhiteSpace(entity.Table) ? entity.Name : entity.Table!;
        if (string.IsNullOrWhiteSpace(entity.Schema))
            writer.Line($"builder.ToTable(\"{table}\");");
        else
            writer.Line($"builder.ToTable(\"{table}\", \"{entity.Schema}\");");

        if (entity.PrimaryKey.Count == 1)
        {
            writer.Line($"builder.HasKey(x => x.{NameNormalizer.Identifier(entity.PrimaryKey[0])});");
        }
        else if (entity.PrimaryKey.Count > 1)
        {
            var keys = string.Join(", ", entity.PrimaryKey.Select(p => $"x.{NameNormalizer.Identifier(p)}"));
            writer.Line($"builder.HasKey(x => new {{ {keys} }});");
        }

        foreach (var property in entity.Properties)
            EmitPropertyConfiguration(writer, property);

        foreach (var index in entity.Indexes)
            EmitIndexConfiguration(writer, index);

        foreach (var relationship in entity.Relationships)
            EmitRelationshipConfiguration(writer, entity, relationship);

        writer.Close();
        writer.Close();
        return writer.ToString();
    }

    private void EmitPropertyConfiguration(CodeWriter writer, PdcProperty property)
    {
        var name = NameNormalizer.Identifier(property.Name);
        var type = (property.Type ?? "string").Trim().ToLowerInvariant();
        var parts = new List<string>();

        if (property.Required)
            parts.Add("IsRequired()");
        if (property.MaxLength.HasValue)
            parts.Add($"HasMaxLength({property.MaxLength.Value})");
        if (type == "decimal" && (property.Precision.HasValue || property.Scale.HasValue))
            parts.Add($"HasPrecision({property.Precision ?? 18}, {property.Scale ?? 2})");
        if (!string.IsNullOrWhiteSpace(property.Column))
            parts.Add($"HasColumnName(\"{property.Column}\")");
        if (!string.IsNullOrWhiteSpace(property.ColumnType))
            parts.Add($"HasColumnType(\"{property.ColumnType}\")");
        if (!string.IsNullOrWhiteSpace(property.DefaultValue))
            parts.Add($"HasDefaultValue({ToCSharpLiteral(property.DefaultValue)})");

        if (parts.Count == 0)
            return;

        writer.Line($"builder.Property(x => x.{name}).{string.Join(".", parts)};");
    }

    private static void EmitIndexConfiguration(CodeWriter writer, PdcIndex index)
    {
        var properties = index.Properties.Count == 1
            ? $"x.{NameNormalizer.Identifier(index.Properties[0])}"
            : $"new {{ {string.Join(", ", index.Properties.Select(p => $"x.{NameNormalizer.Identifier(p)}"))} }}";

        var parts = new List<string>();
        if (index.Unique)
            parts.Add("IsUnique()");
        if (!string.IsNullOrWhiteSpace(index.Name))
            parts.Add($"HasDatabaseName(\"{index.Name}\")");

        var tail = parts.Count > 0 ? "." + string.Join(".", parts) : string.Empty;
        writer.Line($"builder.HasIndex(x => {properties}){tail};");
    }

    private void EmitRelationshipConfiguration(CodeWriter writer, PdcEntity entity, PdcRelationship relationship)
    {
        var targetName = NameNormalizer.Identifier(relationship.Target);
        var navigation = NameNormalizer.Identifier(
            string.IsNullOrWhiteSpace(relationship.Navigation)
                ? (IsOneToMany(relationship) || IsManyToMany(relationship) ? Pluralizer.Pluralize(targetName) : targetName)
                : relationship.Navigation);
        var inverse = NameNormalizer.Identifier(
            string.IsNullOrWhiteSpace(relationship.InverseNavigation) ? entity.Name : relationship.InverseNavigation);

        var deleteBehavior = MapDeleteBehavior(relationship.DeleteBehavior);

        if (IsOneToMany(relationship))
        {
            var foreignKey = ForeignKeyExpression(relationship.ForeignKey);
            var line = $"builder.HasMany(x => x.{navigation}).WithOne(y => y.{inverse}).HasForeignKey(y => {foreignKey})";
            line += relationship.Required
                ? $".OnDelete(DeleteBehavior.{deleteBehavior})"
                : ".OnDelete(DeleteBehavior.SetNull)";
            writer.Line(line + ";");
        }
        else if (IsManyToMany(relationship))
        {
            writer.Line($"builder.HasMany(x => x.{navigation}).WithMany(y => y.{inverse});");
        }
        else // one-to-one
        {
            var foreignKey = ForeignKeyExpression(relationship.ForeignKey);
            var line = $"builder.HasOne(x => x.{navigation}).WithOne(y => y.{inverse}).HasForeignKey<{targetName}>(y => {foreignKey})";
            if (!relationship.Required)
                line += ".OnDelete(DeleteBehavior.SetNull)";
            writer.Line(line + ";");
        }
    }

    private string GenerateDbContext()
    {
        var contextName = NameNormalizer.Identifier(_document.DbContextName);
        var writer = new CodeWriter();

        writer.Line("// <auto-generated />");
        writer.Line("#nullable enable");
        writer.Line("using Microsoft.EntityFrameworkCore;");
        writer.Line();
        writer.Line($"namespace {_document.Namespace};");
        writer.Line();
        writer.Open($"public partial class {contextName} : DbContext");
        writer.Open($"public {contextName}()");
        writer.Close();
        writer.Open($"public {contextName}(DbContextOptions<{contextName}> options) : base(options)");
        writer.Close();
        writer.Line();

        foreach (var entity in _document.Entities)
        {
            var set = Pluralizer.Pluralize(NameNormalizer.Identifier(entity.Name));
            writer.Line($"public DbSet<{NameNormalizer.Identifier(entity.Name)}> {set} {{ get; set; }} = null!;");
        }

        writer.Line();
        writer.Open("protected override void OnModelCreating(ModelBuilder modelBuilder)");
        writer.Line("base.OnModelCreating(modelBuilder);");

        if (_options.GenerateConfigurationClasses)
        {
            foreach (var entity in _document.Entities)
                writer.Line($"modelBuilder.ApplyConfiguration(new {NameNormalizer.Identifier(entity.Name)}Configuration());");
        }

        writer.Close();
        writer.Close();
        return writer.ToString();
    }

    private IEnumerable<(PdcEntity Source, PdcRelationship Relationship)> AllRelationships()
    {
        foreach (var entity in _document.Entities)
            foreach (var relationship in entity.Relationships)
                yield return (entity, relationship);
    }

    private PdcEntity? FindEntity(string name)
        => _document.Entities.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));

    private static string RelationshipType(PdcRelationship relationship)
        => (relationship.Type ?? "one-to-many").Trim().ToLowerInvariant();

    private static bool IsOneToMany(PdcRelationship relationship)
        => RelationshipType(relationship) == "one-to-many";

    private static bool IsManyToMany(PdcRelationship relationship)
        => RelationshipType(relationship) == "many-to-many";

    private static string ForeignKeyExpression(IReadOnlyList<string> foreignKeys)
        => foreignKeys.Count == 1
            ? $"y.{NameNormalizer.Identifier(foreignKeys[0])}"
            : $"new {{ {string.Join(", ", foreignKeys.Select(k => $"y.{NameNormalizer.Identifier(k)}"))} }}";

    private static string MapDeleteBehavior(string? behavior)
        => (behavior ?? "Cascade").Trim().ToLowerInvariant() switch
        {
            "cascade" => "Cascade",
            "restrict" => "Restrict",
            "noaction" => "NoAction",
            "setnull" => "SetNull",
            "clientcascade" => "ClientCascade",
            "clientsetnull" => "ClientSetNull",
            _ => "Cascade",
        };

    private static bool RequiresNullForgiving(string? pdcType)
    {
        var type = (pdcType ?? "string").Trim().ToLowerInvariant();
        return type is "string" or "byte[]" or "bytes" or "binary";
    }

    private static string ToCSharpLiteral(string value)
    {
        if (value is "true" or "false")
            return value;
        if (long.TryParse(value, out _) || double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _))
            return value;
        return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }
}
