using System.Globalization;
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

    /// <summary>
    /// Data annotations are the fallback representation of the model when configuration classes
    /// are disabled, so they must be emitted even if the caller did not request them explicitly.
    /// </summary>
    private bool EmitAnnotations => _options.GenerateDataAnnotations || !_options.GenerateConfigurationClasses;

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

        if (_options.GenerateDesignTimeFactory)
            files.Add(new GeneratedFile($"{NameNormalizer.Identifier(_document.DbContextName)}Factory.cs", GenerateDesignTimeFactory()));

        return new GenerationResult { Files = files };
    }

    private void Validate()
    {
        PdcValidation.RejectNullCollections(_document);

        if (string.IsNullOrWhiteSpace(_document.Namespace))
            throw new PdcFormatException("The PDC document must define a non-empty 'namespace'.");
        NameNormalizer.NamespaceName(_document.Namespace);
        if (string.IsNullOrWhiteSpace(_document.DbContextName))
            throw new PdcFormatException("The PDC document must define a non-empty 'dbContextName'.");
        if (_document.Entities.Count == 0)
            throw new PdcFormatException("The PDC document defines no entities.");

        var enumNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var enumDefinition in _document.Enums)
        {
            if (string.IsNullOrWhiteSpace(enumDefinition.Name))
                throw new PdcFormatException("An enum is missing a name.");

            var enumName = NameNormalizer.Identifier(enumDefinition.Name);
            if (enumNames.TryGetValue(enumName, out var existingEnum))
                throw new PdcFormatException($"Enums '{existingEnum}' and '{enumDefinition.Name}' both normalize to '{enumName}'. Rename one.");
            enumNames[enumName] = enumDefinition.Name;

            if (enumDefinition.Values.Count == 0)
                throw new PdcFormatException($"Enum '{enumDefinition.Name}' declares no values.");

            var valueNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var value in enumDefinition.Values)
            {
                if (string.IsNullOrWhiteSpace(value.Name))
                    throw new PdcFormatException($"A value on enum '{enumDefinition.Name}' is missing a name.");

                var valueName = NameNormalizer.Identifier(value.Name);
                if (valueNames.TryGetValue(valueName, out var existingValue))
                    throw new PdcFormatException($"Values '{existingValue}' and '{value.Name}' on enum '{enumDefinition.Name}' both normalize to '{valueName}'. Rename one.");
                valueNames[valueName] = value.Name;
            }
        }

        var entityNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entity in _document.Entities)
        {
            if (string.IsNullOrWhiteSpace(entity.Name))
                throw new PdcFormatException("An entity is missing a name.");

            var className = NameNormalizer.Identifier(entity.Name);
            if (entityNames.TryGetValue(className, out var existingEntity))
                throw new PdcFormatException($"Entities '{existingEntity}' and '{entity.Name}' both normalize to '{className}'. Rename one.");
            entityNames[className] = entity.Name;

            if (enumNames.TryGetValue(className, out var collidingEnum))
                throw new PdcFormatException($"Entity '{entity.Name}' and enum '{collidingEnum}' both normalize to '{className}'. Rename one.");

            var propertyNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in entity.Properties)
            {
                if (string.IsNullOrWhiteSpace(property.Name))
                    throw new PdcFormatException($"A property on entity '{entity.Name}' is missing a name.");

                var memberName = NameNormalizer.Identifier(property.Name);
                if (propertyNames.TryGetValue(memberName, out var existingProperty))
                    throw new PdcFormatException($"Properties '{existingProperty}' and '{property.Name}' on entity '{entity.Name}' both normalize to '{memberName}'. Rename one.");
                propertyNames[memberName] = property.Name;

                var type = (property.Type ?? "string").Trim().ToLowerInvariant();
                if (!TypeMapper.IsKnownScalarType(type))
                    throw new PdcFormatException($"Unknown property type '{property.Type}' on property '{property.Name}' of entity '{entity.Name}'.");

                ValidatePropertyMetadata(entity, property, type);

                if (type is "enum" or "enum[]")
                {
                    if (string.IsNullOrWhiteSpace(property.EnumType))
                        throw new PdcFormatException($"Property '{property.Name}' on entity '{entity.Name}' declares type 'enum' but no 'enumType' was supplied.");
                    if (!enumNames.ContainsKey(NameNormalizer.Identifier(property.EnumType)))
                        throw new PdcFormatException($"Property '{property.Name}' on entity '{entity.Name}' references undefined enum type '{property.EnumType}'.");
                }
            }

            if (entity.PrimaryKey.Count == 0)
                throw new PdcFormatException($"Entity '{entity.Name}' does not define a primary key. Add at least one property name to 'primaryKey'.");

            var keyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var key in entity.PrimaryKey)
            {
                if (string.IsNullOrWhiteSpace(key))
                    throw new PdcFormatException($"Entity '{entity.Name}' has an empty primary-key entry.");
                if (!propertyNames.ContainsKey(NameNormalizer.Identifier(key)))
                    throw new PdcFormatException($"Primary key property '{key}' is not defined on entity '{entity.Name}'.");
                if (!keyNames.Add(NameNormalizer.Identifier(key)))
                    throw new PdcFormatException($"Duplicate primary-key entry '{key}' on entity '{entity.Name}'.");
            }

            foreach (var index in entity.Indexes)
            {
                if (index.Properties.Count == 0)
                    throw new PdcFormatException($"Index '{index.Name ?? "(unnamed)"}' on entity '{entity.Name}' does not define any properties.");

                var indexProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var property in index.Properties)
                {
                    if (string.IsNullOrWhiteSpace(property))
                        throw new PdcFormatException($"Index '{index.Name ?? "(unnamed)"}' on entity '{entity.Name}' has an empty property name.");
                    if (!propertyNames.ContainsKey(NameNormalizer.Identifier(property)))
                        throw new PdcFormatException($"Index property '{property}' is not defined on entity '{entity.Name}'.");
                    if (!indexProperties.Add(NameNormalizer.Identifier(property)))
                        throw new PdcFormatException($"Index '{index.Name ?? "(unnamed)"}' on entity '{entity.Name}' lists property '{property}' more than once.");
                }
            }
        }

        ValidateGeneratedNames();

        foreach (var (source, relationship) in AllRelationships())
        {
            if (string.IsNullOrWhiteSpace(relationship.Target))
                throw new PdcFormatException($"A relationship on entity '{source.Name}' is missing a target entity.");
            if (!entityNames.ContainsKey(NameNormalizer.Identifier(relationship.Target)))
                throw new PdcFormatException($"Relationship target '{relationship.Target}' on entity '{source.Name}' is not a defined entity.");

            _ = MapDeleteBehavior(relationship.DeleteBehavior, $"{source.Name} -> {relationship.Target}");

            var type = RelationshipType(relationship);
            if (type is "one-to-many" or "one-to-one")
            {
                if (relationship.ForeignKey.Count == 0)
                    throw new PdcFormatException($"Relationship '{source.Name} -> {relationship.Target}' must declare at least one foreign-key property.");

                var dependent = FindEntity(relationship.Target)!;
                var dependentProperties = new HashSet<string>(
                    dependent.Properties.Select(p => NameNormalizer.Identifier(p.Name)),
                    StringComparer.OrdinalIgnoreCase);
                foreach (var foreignKey in relationship.ForeignKey)
                {
                    if (!dependentProperties.Contains(NameNormalizer.Identifier(foreignKey)))
                        throw new PdcFormatException(
                            $"Foreign key property '{foreignKey}' referenced by '{source.Name} -> {relationship.Target}' is not defined on entity '{dependent.Name}'.");
                }
            }
            else if (type != "many-to-many")
            {
                throw new PdcFormatException($"Unknown relationship type '{relationship.Type}' on entity '{source.Name}'.");
            }
        }

        ValidateMemberNames();

        if (!_options.GenerateConfigurationClasses)
            ValidateAnnotationFallback();

        ValidateCollectionDefaultValues();
    }

    private static void ValidatePropertyMetadata(PdcEntity entity, PdcProperty property, string type)
    {
        if (property.MaxLength is { } maxLength && maxLength < 1)
        {
            throw new PdcFormatException(
                $"Property '{property.Name}' on entity '{entity.Name}' has invalid maxLength {maxLength}; " +
                "maxLength must be a positive integer (>= 1).");
        }

        if (type != "decimal")
            return;

        if (property.Precision is { } precision && precision < 1)
        {
            throw new PdcFormatException(
                $"Property '{property.Name}' on entity '{entity.Name}' has invalid precision {precision}; " +
                "precision must be a positive integer (>= 1).");
        }

        if (property.Scale is { } scale && scale < 0)
        {
            throw new PdcFormatException(
                $"Property '{property.Name}' on entity '{entity.Name}' has invalid scale {scale}; " +
                "scale must be greater than or equal to 0.");
        }

        // EF accepts scale > precision, but the resulting decimal(p,s) type is not valid SQL.
        var effectivePrecision = property.Precision ?? 18;
        var effectiveScale = property.Scale ?? 2;
        if (effectiveScale > effectivePrecision)
        {
            throw new PdcFormatException(
                $"Property '{property.Name}' on entity '{entity.Name}' has invalid scale {effectiveScale}; " +
                $"scale must be less than or equal to precision {effectivePrecision}.");
        }
    }

    /// <summary>
    /// Default values are emitted as scalar C# literals. Collections have no matching scalar
    /// literal, and EF rejects a scalar default on a collection property when the model is built.
    /// </summary>
    private void ValidateCollectionDefaultValues()
    {
        foreach (var entity in _document.Entities)
        {
            foreach (var property in entity.Properties)
            {
                if (property.DefaultValue is null)
                    continue;

                var type = (property.Type ?? "string").Trim().ToLowerInvariant();
                if (!IsCollectionType(type))
                    continue;

                throw new PdcFormatException(
                    $"Property '{property.Name}' on entity '{entity.Name}' declares a defaultValue, " +
                    $"but its type '{property.Type}' is a collection. " +
                    "defaultValue is not supported on collection properties.");
            }
        }
    }

    private static bool IsCollectionType(string type)
        => type.EndsWith("[]", StringComparison.Ordinal)
            && type is not "byte[]" and not "bytes" and not "binary";

    /// <summary>
    /// Configuration classes are the only place some model metadata can be expressed. When they
    /// are disabled the model is carried by data annotations instead, so reject documents that
    /// need metadata annotations cannot represent rather than silently dropping it.
    /// </summary>
    private void ValidateAnnotationFallback()
    {
        foreach (var entity in _document.Entities)
        {
            foreach (var property in entity.Properties)
            {
                if (property.DefaultValue is not null)
                {
                    throw new PdcFormatException(
                        $"Property '{property.Name}' on entity '{entity.Name}' declares a defaultValue, " +
                        "which data annotations cannot express. Enable configuration classes or remove the default value.");
                }
            }

            foreach (var relationship in entity.Relationships)
            {
                var type = RelationshipType(relationship);
                if (type is "one-to-many" or "one-to-one" && relationship.ForeignKey.Count > 1)
                {
                    throw new PdcFormatException(
                        $"Relationship '{entity.Name} -> {relationship.Target}' uses a composite foreign key, " +
                        "which data annotations cannot express. Enable configuration classes or use a single foreign-key property.");
                }

                if (type == "many-to-many" && !string.IsNullOrWhiteSpace(relationship.JoinTable))
                {
                    throw new PdcFormatException(
                        $"Relationship '{entity.Name} -> {relationship.Target}' declares a joinTable, " +
                        "which data annotations cannot express. Enable configuration classes or remove the join table name.");
                }

                if (type == "many-to-many" && MapDeleteBehavior(relationship.DeleteBehavior) != "Cascade")
                {
                    throw new PdcFormatException(
                        $"Relationship '{entity.Name} -> {relationship.Target}' declares a non-default deleteBehavior, " +
                        "which data annotations cannot express for a many-to-many relationship. Enable configuration classes or use 'Cascade'.");
                }
            }
        }
    }

    private void ValidateGeneratedNames()
    {
        var generatedFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        void AddFile(string fileName, string owner)
        {
            if (generatedFiles.TryGetValue(fileName, out var existing))
                throw new PdcFormatException($"Generated file '{fileName}' would be produced by both {existing} and {owner}. Rename one.");
            generatedFiles[fileName] = owner;
        }

        foreach (var enumDefinition in _document.Enums)
            AddFile($"{NameNormalizer.Identifier(enumDefinition.Name)}.cs", $"enum '{enumDefinition.Name}'");

        foreach (var entity in _document.Entities)
        {
            AddFile($"{NameNormalizer.Identifier(entity.Name)}.cs", $"entity '{entity.Name}'");
            if (_options.GenerateConfigurationClasses)
                AddFile($"{NameNormalizer.Identifier(entity.Name)}Configuration.cs", $"the configuration for entity '{entity.Name}'");
        }

        AddFile($"{NameNormalizer.Identifier(_document.DbContextName)}.cs", $"the DbContext '{_document.DbContextName}'");
        if (_options.GenerateDesignTimeFactory)
            AddFile($"{NameNormalizer.Identifier(_document.DbContextName)}Factory.cs", $"the design-time factory for the DbContext '{_document.DbContextName}'");

        var dbSets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entity in _document.Entities)
        {
            var dbSet = Pluralizer.Pluralize(NameNormalizer.Identifier(entity.Name));
            if (dbSets.TryGetValue(dbSet, out var existing))
                throw new PdcFormatException($"DbSet property '{dbSet}' would be generated for both entity '{existing}' and entity '{entity.Name}'.");
            dbSets[dbSet] = entity.Name;
        }
    }

    private void ValidateMemberNames()
    {
        foreach (var entity in _document.Entities)
        {
            var normalizedEntityName = NameNormalizer.Identifier(entity.Name);
            var members = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            void AddMember(string memberName, string description)
            {
                if (members.TryGetValue(memberName, out var existing))
                    throw new PdcFormatException(
                        $"Entity '{entity.Name}' has a member name collision: {existing} and {description} both map to '{memberName}'. Rename one.");
                members[memberName] = description;
            }

            foreach (var property in entity.Properties)
                AddMember(NameNormalizer.Identifier(property.Name), $"property '{property.Name}'");

            foreach (var (source, relationship) in AllRelationships())
            {
                if (!TargetsEntity(relationship, normalizedEntityName))
                    continue;
                AddMember(
                    IncomingNavigationName(source, relationship),
                    $"the inverse navigation generated by relationship '{source.Name} -> {relationship.Target}'");
            }

            foreach (var relationship in entity.Relationships)
                AddMember(
                    OutgoingNavigationName(relationship),
                    $"the navigation generated by relationship '{entity.Name} -> {relationship.Target}'");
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
        if (EmitAnnotations)
        {
            writer.Line("using System.ComponentModel.DataAnnotations;");
            writer.Line("using System.ComponentModel.DataAnnotations.Schema;");
            writer.Line("using Microsoft.EntityFrameworkCore;");
        }
        writer.Line();
        writer.Line($"namespace {_document.Namespace};");
        writer.Line();

        if (EmitAnnotations)
            EmitEntityDataAnnotations(writer, entity);

        writer.Open($"public partial class {className}");

        foreach (var property in entity.Properties)
        {
            if (EmitAnnotations)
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
            if (!TargetsEntity(relationship, className))
                continue;

            var sourceName = NameNormalizer.Identifier(source.Name);
            var isManyToMany = IsManyToMany(relationship);
            var navigation = IncomingNavigationName(source, relationship);

            if (!members.Add(navigation))
                continue;

            if (EmitAnnotations)
                EmitDependentRelationshipAnnotations(writer, sourceName, relationship, isManyToMany);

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
            var navigation = OutgoingNavigationName(relationship);

            if (!members.Add(navigation))
                continue;

            if (EmitAnnotations)
                writer.Line($"[InverseProperty(nameof({targetName}.{IncomingNavigationName(entity, relationship)}))]");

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
        // Emit the table name even when it matches the class name: EF's default table name
        // comes from the DbSet property (pluralized), which would silently rename the table.
        var table = string.IsNullOrWhiteSpace(entity.Table) ? entity.Name : entity.Table!;
        if (string.IsNullOrWhiteSpace(entity.Schema))
            writer.Line($"[Table({CSharpLiteral.String(table)})]");
        else
            writer.Line($"[Table({CSharpLiteral.String(table)}, Schema = {CSharpLiteral.String(entity.Schema!)})]");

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
                parts.Add($"Name = {CSharpLiteral.String(index.Name!)}");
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
        var columnName = !string.IsNullOrWhiteSpace(property.Column) ? property.Column! : property.Name;
        var needsColumnAttribute = !string.IsNullOrWhiteSpace(property.Column)
            || !string.Equals(columnName, name, StringComparison.Ordinal);

        if (needsColumnAttribute)
        {
            var column = CSharpLiteral.String(columnName);
            writer.Line(string.IsNullOrWhiteSpace(property.ColumnType)
                ? $"[Column({column})]"
                : $"[Column({column}, TypeName = {CSharpLiteral.String(property.ColumnType)})]");
        }
        else if (!string.IsNullOrWhiteSpace(property.ColumnType))
        {
            writer.Line($"[Column(TypeName = {CSharpLiteral.String(property.ColumnType)})]");
        }

        if (type == "decimal")
            writer.Line($"[Precision({property.Precision ?? 18}, {property.Scale ?? 2})]");
    }

    /// <summary>
    /// Relationship annotations for the dependent navigation. EF's conventions can infer some
    /// of this, but the inverse navigation, foreign key, requiredness, and delete behavior must
    /// be spelled out when there are no configuration classes to carry them.
    /// </summary>
    private static void EmitDependentRelationshipAnnotations(
        CodeWriter writer, string sourceName, PdcRelationship relationship, bool isManyToMany)
    {
        writer.Line($"[InverseProperty(nameof({sourceName}.{OutgoingNavigationName(relationship)}))]");

        if (isManyToMany)
            return;

        if (relationship.ForeignKey.Count == 1)
            writer.Line($"[ForeignKey(nameof({NameNormalizer.Identifier(relationship.ForeignKey[0])}))]");

        if (relationship.Required)
            writer.Line("[Required]");

        writer.Line($"[DeleteBehavior(DeleteBehavior.{MapDeleteBehavior(relationship.DeleteBehavior)})]");
    }

    private string GenerateConfiguration(PdcEntity entity)
    {
        var className = NameNormalizer.Identifier(entity.Name);
        var writer = new CodeWriter();

        writer.Line("// <auto-generated />");
        writer.Line("#nullable enable");
        writer.Line("using System;");
        writer.Line("using System.Collections.Generic;");
        writer.Line("using Microsoft.EntityFrameworkCore;");
        writer.Line("using Microsoft.EntityFrameworkCore.Metadata.Builders;");
        writer.Line();
        writer.Line($"namespace {_document.Namespace};");
        writer.Line();
        writer.Open($"public partial class {className}Configuration : IEntityTypeConfiguration<{className}>");
        writer.Open($"public void Configure(EntityTypeBuilder<{className}> builder)");

        var table = string.IsNullOrWhiteSpace(entity.Table) ? entity.Name : entity.Table!;
        if (string.IsNullOrWhiteSpace(entity.Schema))
            writer.Line($"builder.ToTable({CSharpLiteral.String(table)});");
        else
            writer.Line($"builder.ToTable({CSharpLiteral.String(table)}, {CSharpLiteral.String(entity.Schema!)});");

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
        if (type == "decimal")
            parts.Add($"HasPrecision({property.Precision ?? 18}, {property.Scale ?? 2})");

        // The PDC property name is the default column name. Emit it explicitly so EF's
        // convention cannot silently rename the column when the generated C# identifier
        // differs from the PDC name (for example `sku_code` -> `SkuCode`). An explicit
        // `column` always wins.
        var columnName = !string.IsNullOrWhiteSpace(property.Column) ? property.Column! : property.Name;
        parts.Add($"HasColumnName({CSharpLiteral.String(columnName)})");
        if (!string.IsNullOrWhiteSpace(property.ColumnType))
            parts.Add($"HasColumnType({CSharpLiteral.String(property.ColumnType)})");
        if (property.DefaultValue is not null)
            parts.Add($"HasDefaultValue({ToCSharpLiteral(property)})");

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
            parts.Add($"HasDatabaseName({CSharpLiteral.String(index.Name!)})");

        var tail = parts.Count > 0 ? "." + string.Join(".", parts) : string.Empty;
        writer.Line($"builder.HasIndex(x => {properties}){tail};");
    }

    private void EmitRelationshipConfiguration(CodeWriter writer, PdcEntity entity, PdcRelationship relationship)
    {
        var targetName = NameNormalizer.Identifier(relationship.Target);
        var navigation = OutgoingNavigationName(relationship);
        var inverse = IncomingNavigationName(entity, relationship);

        var deleteBehavior = MapDeleteBehavior(relationship.DeleteBehavior);

        if (IsOneToMany(relationship))
        {
            var foreignKey = ForeignKeyExpression(relationship.ForeignKey);
            var line = $"builder.HasMany(x => x.{navigation}).WithOne(y => y.{inverse}).HasForeignKey(y => {foreignKey})";
            if (relationship.Required)
                line += ".IsRequired()";
            line += $".OnDelete(DeleteBehavior.{deleteBehavior})";
            writer.Line(line + ";");
        }
        else if (IsManyToMany(relationship))
        {
            // Configure the implicit join entity explicitly so an optional `joinTable` name is
            // emitted instead of being silently ignored. `deleteBehavior` applies to both join
            // foreign keys; that is the only place EF Core honors delete behavior for a
            // many-to-many relationship.
            var className = NameNormalizer.Identifier(entity.Name);
            var joinName = string.IsNullOrWhiteSpace(relationship.JoinTable)
                ? className + targetName
                : relationship.JoinTable!;
            var line = $"builder.HasMany(x => x.{navigation}).WithMany(y => y.{inverse})"
                + $".UsingEntity<Dictionary<string, object>>({CSharpLiteral.String(joinName)}, "
                + $"j => j.HasOne<{targetName}>().WithMany().OnDelete(DeleteBehavior.{deleteBehavior}), "
                + $"j => j.HasOne<{className}>().WithMany().OnDelete(DeleteBehavior.{deleteBehavior}));";
            writer.Line(line);
        }
        else // one-to-one
        {
            var foreignKey = ForeignKeyExpression(relationship.ForeignKey);
            var line = $"builder.HasOne(x => x.{navigation}).WithOne(y => y.{inverse}).HasForeignKey<{targetName}>(y => {foreignKey})";
            if (relationship.Required)
                line += ".IsRequired()";
            line += $".OnDelete(DeleteBehavior.{deleteBehavior})";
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
        writer.Line("/// <summary>");
        writer.Line("/// Configures the provider when the context is created without <see cref=\"DbContextOptions\"/>,");
        writer.Line("/// including by the design-time tools. Implement <c>OnConfiguringPartial</c> in your own");
        writer.Line("/// partial-class file to call the provider's <c>Use...</c> method.");
        writer.Line("/// </summary>");
        writer.Open("protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)");
        writer.Line("base.OnConfiguring(optionsBuilder);");
        writer.Line("OnConfiguringPartial(optionsBuilder);");
        writer.Close();
        writer.Line();
        writer.Line("partial void OnConfiguringPartial(DbContextOptionsBuilder optionsBuilder);");
        writer.Line();
        writer.Open("protected override void OnModelCreating(ModelBuilder modelBuilder)");
        writer.Line("base.OnModelCreating(modelBuilder);");

        if (_options.GenerateConfigurationClasses)
        {
            foreach (var entity in _document.Entities)
                writer.Line($"modelBuilder.ApplyConfiguration(new {NameNormalizer.Identifier(entity.Name)}Configuration());");
        }

        writer.Line("OnModelCreatingPartial(modelBuilder);");
        writer.Close();
        writer.Line();
        writer.Line("partial void OnModelCreatingPartial(ModelBuilder modelBuilder);");
        writer.Close();
        return writer.ToString();
    }

    private string GenerateDesignTimeFactory()
    {
        var contextName = NameNormalizer.Identifier(_document.DbContextName);
        var writer = new CodeWriter();

        writer.Line("// <auto-generated />");
        writer.Line("#nullable enable");
        writer.Line("using Microsoft.EntityFrameworkCore.Design;");
        writer.Line();
        writer.Line($"namespace {_document.Namespace};");
        writer.Line();
        writer.Line("/// <summary>");
        writer.Line($"/// Creates a <see cref=\"{contextName}\"/> for the <c>dotnet ef</c> design-time tools.");
        writer.Line("/// </summary>");
        writer.Line("/// <remarks>");
        writer.Line($"/// The factory uses the parameterless <see cref=\"{contextName}\"/> constructor, so configure");
        writer.Line("/// the relational provider by implementing <c>OnConfiguringPartial</c> in a separate");
        writer.Line("/// partial-class file.");
        writer.Line("/// </remarks>");
        writer.Open($"public partial class {contextName}Factory : IDesignTimeDbContextFactory<{contextName}>");
        writer.Open($"public {contextName} CreateDbContext(string[] args)");
        writer.Line($"return new {contextName}();");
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
    {
        var normalized = NameNormalizer.Identifier(name);
        return _document.Entities.FirstOrDefault(e =>
            string.Equals(NameNormalizer.Identifier(e.Name), normalized, StringComparison.OrdinalIgnoreCase));
    }

    private static bool TargetsEntity(PdcRelationship relationship, string normalizedEntityName)
        => string.Equals(NameNormalizer.Identifier(relationship.Target), normalizedEntityName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The navigation property emitted on the dependent (target) side for a relationship.
    /// Shared by generation and validation so configuration can never reference a name the
    /// entity class did not emit.
    /// </summary>
    private static string IncomingNavigationName(PdcEntity source, PdcRelationship relationship)
    {
        var sourceName = NameNormalizer.Identifier(source.Name);
        var name = string.IsNullOrWhiteSpace(relationship.InverseNavigation)
            ? (IsManyToMany(relationship) ? Pluralizer.Pluralize(sourceName) : sourceName)
            : relationship.InverseNavigation;
        return NameNormalizer.Identifier(name);
    }

    /// <summary>The navigation property emitted on the declaring (principal) side for a relationship.</summary>
    private static string OutgoingNavigationName(PdcRelationship relationship)
    {
        var targetName = NameNormalizer.Identifier(relationship.Target);
        var name = string.IsNullOrWhiteSpace(relationship.Navigation)
            ? (IsOneToMany(relationship) || IsManyToMany(relationship) ? Pluralizer.Pluralize(targetName) : targetName)
            : relationship.Navigation;
        return NameNormalizer.Identifier(name);
    }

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

    private static readonly string[] AllowedDeleteBehaviors =
    {
        "Cascade", "Restrict", "NoAction", "SetNull", "ClientCascade", "ClientSetNull",
    };

    private static string MapDeleteBehavior(string? behavior, string? relationship = null)
    {
        var normalized = (behavior ?? "Cascade").Trim();
        switch (normalized.ToLowerInvariant())
        {
            case "cascade":
                return "Cascade";
            case "restrict":
                return "Restrict";
            case "noaction":
                return "NoAction";
            case "setnull":
                return "SetNull";
            case "clientcascade":
                return "ClientCascade";
            case "clientsetnull":
                return "ClientSetNull";
            default:
                var context = relationship is null
                    ? string.Empty
                    : $" on relationship '{relationship}'";
                throw new PdcFormatException(
                    $"Unknown deleteBehavior '{behavior}'{context}. Allowed values are: " +
                    string.Join(", ", AllowedDeleteBehaviors) + ".");
        }
    }

    private static bool RequiresNullForgiving(string? pdcType)
    {
        var type = (pdcType ?? "string").Trim().ToLowerInvariant();
        return type is "string" or "byte[]" or "bytes" or "binary"
            || type.EndsWith("[]", StringComparison.Ordinal);
    }

    private string ToCSharpLiteral(PdcProperty property)
    {
        var raw = property.DefaultValue!;
        var value = raw.Trim();
        var type = (property.Type ?? "string").Trim().ToLowerInvariant();

        switch (type)
        {
            case "string":
                return ToStringLiteral(raw);

            case "bool":
            case "boolean":
                if (bool.TryParse(value, out var boolean))
                    return boolean ? "true" : "false";
                throw InvalidDefault(property, "a boolean ('true' or 'false')");

            case "int":
            case "int32":
                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
                    return integer.ToString(CultureInfo.InvariantCulture);
                throw InvalidDefault(property, "a 32-bit integer");

            case "long":
            case "int64":
                if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var longInteger))
                    return longInteger.ToString(CultureInfo.InvariantCulture) + "L";
                throw InvalidDefault(property, "a 64-bit integer");

            case "short":
            case "int16":
                if (short.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var shortInteger))
                    return "(short)" + shortInteger.ToString(CultureInfo.InvariantCulture);
                throw InvalidDefault(property, "a 16-bit integer");

            case "decimal":
                if (decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var decimalNumber))
                    return decimalNumber.ToString(CultureInfo.InvariantCulture) + "m";
                throw InvalidDefault(property, "a decimal number");

            case "double":
                if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var doubleNumber)
                    && double.IsFinite(doubleNumber))
                {
                    return doubleNumber.ToString("R", CultureInfo.InvariantCulture) + "d";
                }
                throw InvalidDefault(property, "a finite double-precision number");

            case "float":
            case "single":
                if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var floatNumber)
                    && float.IsFinite(floatNumber))
                {
                    return floatNumber.ToString("R", CultureInfo.InvariantCulture) + "f";
                }
                throw InvalidDefault(property, "a finite single-precision number");

            case "guid":
            case "uuid":
                if (Guid.TryParse(value, out var guid))
                    return $"new Guid(\"{guid:D}\")";
                throw InvalidDefault(property, "a GUID");

            case "datetime":
                if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dateTime))
                    return ToDateTimeLiteral(dateTime);
                throw InvalidDefault(property, "a valid date/time");

            case "datetimeoffset":
                if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dateTimeOffset))
                    return ToDateTimeOffsetLiteral(dateTimeOffset);
                throw InvalidDefault(property, "a valid date/time with an offset");

            case "byte[]":
            case "bytes":
            case "binary":
                try
                {
                    _ = Convert.FromBase64String(raw);
                    return $"Convert.FromBase64String({ToStringLiteral(raw)})";
                }
                catch (FormatException)
                {
                    throw InvalidDefault(property, "a base64-encoded value");
                }

            case "enum":
                return ToEnumLiteral(property, value);

            default:
                return ToStringLiteral(raw);
        }
    }

    private string ToEnumLiteral(PdcProperty property, string value)
    {
        var enumType = NameNormalizer.Identifier(property.EnumType);
        var definition = _document.Enums.FirstOrDefault(e =>
            string.Equals(NameNormalizer.Identifier(e.Name), enumType, StringComparison.OrdinalIgnoreCase));

        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numeric))
            return $"({enumType}){numeric.ToString(CultureInfo.InvariantCulture)}";

        if (definition is not null)
        {
            var member = definition.Values.FirstOrDefault(v =>
                string.Equals(NameNormalizer.Identifier(v.Name), NameNormalizer.Identifier(value), StringComparison.OrdinalIgnoreCase));

            if (member is null)
            {
                var allowed = string.Join(", ", definition.Values.Select(v => NameNormalizer.Identifier(v.Name)));
                throw new PdcFormatException(
                    $"Default value '{value}' on property '{property.Name}' is not a member of enum '{definition.Name}'. " +
                    $"Expected one of: {allowed}.");
            }

            return $"{enumType}.{NameNormalizer.Identifier(member.Name)}";
        }

        // The enum may be declared outside this document; treat the value as a member name.
        var identifier = NameNormalizer.Identifier(value);
        if (identifier == "_")
            throw InvalidDefault(property, "an enum member name");
        return $"{enumType}.{identifier}";
    }

    private static string ToDateTimeLiteral(DateTime value)
    {
        var kind = value.Kind switch
        {
            DateTimeKind.Utc => "DateTimeKind.Utc",
            DateTimeKind.Local => "DateTimeKind.Local",
            _ => "DateTimeKind.Unspecified",
        };

        return value.Millisecond > 0
            ? $"new DateTime({value.Year}, {value.Month}, {value.Day}, {value.Hour}, {value.Minute}, {value.Second}, {value.Millisecond}, {kind})"
            : $"new DateTime({value.Year}, {value.Month}, {value.Day}, {value.Hour}, {value.Minute}, {value.Second}, {kind})";
    }

    private static string ToDateTimeOffsetLiteral(DateTimeOffset value)
    {
        var offset = $"TimeSpan.FromMinutes({(int)value.Offset.TotalMinutes})";

        return value.Millisecond > 0
            ? $"new DateTimeOffset({value.Year}, {value.Month}, {value.Day}, {value.Hour}, {value.Minute}, {value.Second}, {value.Millisecond}, {offset})"
            : $"new DateTimeOffset({value.Year}, {value.Month}, {value.Day}, {value.Hour}, {value.Minute}, {value.Second}, {offset})";
    }

    private static string ToStringLiteral(string value) => CSharpLiteral.String(value);

    private static PdcFormatException InvalidDefault(PdcProperty property, string expectation)
        => new($"Default value '{property.DefaultValue}' on property '{property.Name}' is not {expectation}.");
}
