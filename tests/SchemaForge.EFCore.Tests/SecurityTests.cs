using SchemaForge.EFCore;
using SchemaForge.EFCore.Generation;
using SchemaForge.EFCore.Model;
using Xunit;

namespace SchemaForge.EFCore.Tests;

/// <summary>
/// Regression tests for code-injection and path-traversal hardening (GOR-29): untrusted PDC
/// values must never escape the generated string literals or the output directory.
/// </summary>
public class SecurityTests
{
    private static PdcDocument DocumentWith(PdcEntity entity)
        => new() { Namespace = "Demo.Domain", Entities = { entity } };

    private static PdcEntity Entity(params PdcProperty[] properties)
    {
        var entity = new PdcEntity
        {
            Name = "Widget",
            PrimaryKey = { "Id" },
        };
        entity.Properties.AddRange(properties);
        return entity;
    }

    [Fact]
    public void Generate_EscapesUntrustedTableSchemaColumnAndIndexNames()
    {
        const string table = "products\"; System.IO.File.WriteAllText(\"pwned\", \"x\"); //";
        const string schema = "dbo\"); DROP TABLE Products; //";
        const string column = "sku\"; } public class Injected { //";
        const string columnType = "nvarchar(40)\"); Injected(); //";
        const string indexName = "IX_products_sku\"); } public class IndexInjected { //";
        const string defaultValue = "x\"); Injected(); //";

        var entity = Entity(
            new PdcProperty { Name = "Id", Type = "int", Required = true },
            new PdcProperty
            {
                Name = "Sku",
                Type = "string",
                Required = true,
                Column = column,
                ColumnType = columnType,
                DefaultValue = defaultValue,
            });
        entity.Table = table;
        entity.Schema = schema;
        entity.Indexes.Add(new PdcIndex { Name = indexName, Properties = { "Sku" }, Unique = true });

        var options = new EfCoreGeneratorOptions { GenerateDataAnnotations = true };
        var result = new EfCoreGenerator(DocumentWith(entity), options).Generate();

        var config = Assert.Single(result.Files, f => f.Name == "WidgetConfiguration.cs");
        var entityFile = Assert.Single(result.Files, f => f.Name == "Widget.cs");

        // Every untrusted value stays inside its literal: quotes and backslashes are escaped.
        Assert.Contains(
            """builder.ToTable("products\"; System.IO.File.WriteAllText(\"pwned\", \"x\"); //", "dbo\"); DROP TABLE Products; //");""",
            config.Content);
        Assert.Contains(
            """builder.Property(x => x.Sku).IsRequired().HasColumnName("sku\"; } public class Injected { //").HasColumnType("nvarchar(40)\"); Injected(); //").HasDefaultValue("x\"); Injected(); //");""",
            config.Content);
        Assert.Contains(
            """builder.HasIndex(x => x.Sku).IsUnique().HasDatabaseName("IX_products_sku\"); } public class IndexInjected { //");""",
            config.Content);
        Assert.Contains(
            """[Column("sku\"; } public class Injected { //", TypeName = "nvarchar(40)\"); Injected(); //")]""",
            entityFile.Content);
        Assert.Contains(
            """[Index(nameof(Sku), IsUnique = true, Name = "IX_products_sku\"); } public class IndexInjected { //")]""",
            entityFile.Content);

        // No unescaped quote survives at any of the interpolation points, so the payloads cannot
        // terminate their literals.
        Assert.DoesNotContain("""ToTable("products";""", config.Content);
        Assert.DoesNotContain("""HasColumnName("sku";""", config.Content);
        Assert.DoesNotContain("""HasDatabaseName("IX_products_sku");""", config.Content);
        Assert.DoesNotContain("""HasDefaultValue("x");""", config.Content);
        Assert.DoesNotContain("""[Column("sku";""", entityFile.Content);
        Assert.DoesNotContain("""[Index(nameof(Sku), IsUnique = true, Name = "IX_products_sku");""", entityFile.Content);
    }

    [Theory]
    [InlineData("Demo; } public class Pwned {")]
    [InlineData("Demo..Domain")]
    [InlineData("Demo.")]
    [InlineData(".Demo")]
    [InlineData("1Demo.Domain")]
    [InlineData("Demo.class")]
    [InlineData("Demo Domain")]
    [InlineData("Demo.Domain\");")]
    public void Generate_InvalidNamespace_IsRejected(string @namespace)
    {
        var document = DocumentWith(Entity(new PdcProperty { Name = "Id", Type = "int", Required = true }));
        document.Namespace = @namespace;

        Assert.Throws<PdcFormatException>(() => new EfCoreGenerator(document));
    }

    [Fact]
    public void Generate_ValidNamespace_IsAccepted()
    {
        var document = DocumentWith(Entity(new PdcProperty { Name = "Id", Type = "int", Required = true }));
        document.Namespace = "Demo._Domain.Ünit";

        var result = new EfCoreGenerator(document).Generate();

        var entityFile = Assert.Single(result.Files, f => f.Name == "Widget.cs");
        Assert.Contains("namespace Demo._Domain.Ünit;", entityFile.Content);
    }

    [Fact]
    public void Generate_UntrustedEnumNamesAndValues_AreNormalizedToIdentifiers()
    {
        const string enumName = "order-status; } public class Pwned {";

        var document = new PdcDocument
        {
            Namespace = "Demo.Domain",
            Enums =
            {
                new PdcEnum
                {
                    Name = enumName,
                    Values =
                    {
                        new PdcEnumValue { Name = "in progress" },
                        new PdcEnumValue { Name = "awaiting; DROP TABLE x" },
                    },
                },
            },
            Entities =
            {
                new PdcEntity
                {
                    Name = "Order",
                    Properties =
                    {
                        new PdcProperty { Name = "Id", Type = "int", Required = true },
                        new PdcProperty { Name = "Status", Type = "enum", EnumType = enumName, Required = true },
                    },
                    PrimaryKey = { "Id" },
                },
            },
        };

        var result = new EfCoreGenerator(document).Generate();

        var enumFile = Assert.Single(result.Files, f => f.Name.EndsWith("OrderStatusPublicClassPwned.cs", StringComparison.Ordinal));
        Assert.Contains("public enum OrderStatusPublicClassPwned", enumFile.Content);
        Assert.Contains("InProgress,", enumFile.Content);
        Assert.Contains("AwaitingDropTableX,", enumFile.Content);
        Assert.DoesNotContain("DROP TABLE", enumFile.Content);

        var order = Assert.Single(result.Files, f => f.Name == "Order.cs");
        Assert.Contains("public OrderStatusPublicClassPwned Status { get; set; }", order.Content);
    }

    [Fact]
    public void WriteTo_RejectsTraversalOutsideOutputDirectory()
    {
        var sandbox = Directory.CreateTempSubdirectory("schemaforge-security-");
        try
        {
            var output = Path.Combine(sandbox.FullName, "out");
            var result = new GenerationResult
            {
                Files = new[] { new GeneratedFile("../evil.cs", "pwned") },
            };

            var ex = Assert.Throws<InvalidOperationException>(() => result.WriteTo(output));

            Assert.Contains("outside the output directory", ex.Message);
            Assert.False(File.Exists(Path.Combine(sandbox.FullName, "evil.cs")));
        }
        finally
        {
            sandbox.Delete(recursive: true);
        }
    }

    [Fact]
    public void WriteTo_RejectsSiblingDirectorySharingTheOutputPrefix()
    {
        var sandbox = Directory.CreateTempSubdirectory("schemaforge-security-");
        try
        {
            var output = Path.Combine(sandbox.FullName, "out");
            var result = new GenerationResult
            {
                Files = new[] { new GeneratedFile($"..{Path.DirectorySeparatorChar}out-evil{Path.DirectorySeparatorChar}evil.cs", "pwned") },
            };

            Assert.Throws<InvalidOperationException>(() => result.WriteTo(output));

            Assert.False(File.Exists(Path.Combine(sandbox.FullName, "out-evil", "evil.cs")));
        }
        finally
        {
            sandbox.Delete(recursive: true);
        }
    }

    [Fact]
    public void WriteTo_RejectsAbsoluteFileName()
    {
        var sandbox = Directory.CreateTempSubdirectory("schemaforge-security-");
        try
        {
            var absolute = Path.Combine(sandbox.FullName, "absolute-evil.cs");
            var result = new GenerationResult
            {
                Files = new[] { new GeneratedFile(absolute, "pwned") },
            };

            Assert.Throws<InvalidOperationException>(() => result.WriteTo(Path.Combine(sandbox.FullName, "out")));

            Assert.False(File.Exists(absolute));
        }
        finally
        {
            sandbox.Delete(recursive: true);
        }
    }

    [Fact]
    public void WriteTo_WritesNamesThatStayInsideTheOutputDirectory()
    {
        var sandbox = Directory.CreateTempSubdirectory("schemaforge-security-");
        try
        {
            var output = Path.Combine(sandbox.FullName, "out");
            var result = new GenerationResult
            {
                Files = new[]
                {
                    new GeneratedFile("Root.cs", "class Root { }"),
                    new GeneratedFile($"nested{Path.DirectorySeparatorChar}Nested.cs", "class Nested { }"),
                },
            };

            result.WriteTo(output);

            Assert.Equal("class Root { }", File.ReadAllText(Path.Combine(output, "Root.cs")));
            Assert.Equal("class Nested { }", File.ReadAllText(Path.Combine(output, "nested", "Nested.cs")));
        }
        finally
        {
            sandbox.Delete(recursive: true);
        }
    }
}
