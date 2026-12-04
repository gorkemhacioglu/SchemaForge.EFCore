using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using SchemaForge.EFCore;
using SchemaForge.EFCore.Generation;
using SchemaForge.EFCore.Model;
using Xunit;

namespace SchemaForge.EFCore.Tests;

public class GeneratorHardeningTests
{
    private static PdcDocument DocumentWith(PdcProperty property, params PdcEnum[] enums)
    {
        var document = new PdcDocument
        {
            Namespace = "Demo.Domain",
            Entities =
            {
                new PdcEntity
                {
                    Name = "Widget",
                    Properties =
                    {
                        new PdcProperty { Name = "Id", Type = "guid", Required = true },
                        property,
                    },
                    PrimaryKey = { "Id" },
                },
            },
        };

        document.Enums.AddRange(enums);
        return document;
    }

    private static string Configuration(PdcProperty property, params PdcEnum[] enums)
    {
        var result = new EfCoreGenerator(DocumentWith(property, enums)).Generate();
        return Assert.Single(result.Files, f => f.Name == "WidgetConfiguration.cs").Content;
    }

    private static string Entity(PdcProperty property, EfCoreGeneratorOptions? options = null)
    {
        var result = new EfCoreGenerator(DocumentWith(property), options).Generate();
        return Assert.Single(result.Files, f => f.Name == "Widget.cs").Content;
    }

    private static PdcEnum OrderStatus() => new()
    {
        Name = "OrderStatus",
        Values =
        {
            new PdcEnumValue { Name = "Pending" },
            new PdcEnumValue { Name = "Shipped", Value = 10 },
        },
    };

    [Theory]
    [InlineData("bool", "true", "HasDefaultValue(true)")]
    [InlineData("bool", "False", "HasDefaultValue(false)")]
    [InlineData("int", "42", "HasDefaultValue(42)")]
    [InlineData("long", "9000000000", "HasDefaultValue(9000000000L)")]
    [InlineData("short", "-7", "HasDefaultValue((short)-7)")]
    [InlineData("decimal", "12.50", "HasDefaultValue(12.50m)")]
    [InlineData("double", "1.5", "HasDefaultValue(1.5d)")]
    [InlineData("float", "1.5", "HasDefaultValue(1.5f)")]
    [InlineData("guid", "6F9619FF-8B86-D011-B42D-00C04FC964FF", "HasDefaultValue(new Guid(\"6f9619ff-8b86-d011-b42d-00c04fc964ff\"))")]
    public void Generate_DefaultValue_UsesTypedLiteral(string type, string value, string expected)
    {
        var config = Configuration(new PdcProperty { Name = "Value", Type = type, DefaultValue = value });

        Assert.Contains(expected, config);
    }

    [Fact]
    public void Generate_StringDefault_QuotesAndEscapesSpecialCharacters()
    {
        var config = Configuration(new PdcProperty
        {
            Name = "Label",
            Type = "string",
            DefaultValue = "line1\nline2 \"quoted\" \\ path\ttab",
        });

        Assert.Contains("HasDefaultValue(\"line1\\nline2 \\\"quoted\\\" \\\\ path\\ttab\")", config);
    }

    [Fact]
    public void Generate_StringDefault_ThatLooksNumeric_StaysQuoted()
    {
        var config = Configuration(new PdcProperty { Name = "Code", Type = "string", DefaultValue = "007" });

        Assert.Contains("HasDefaultValue(\"007\")", config);
    }

    [Fact]
    public void Generate_EmptyStringDefault_IsEmitted()
    {
        var config = Configuration(new PdcProperty { Name = "Note", Type = "string", DefaultValue = "" });

        Assert.Contains("HasDefaultValue(\"\")", config);
    }

    [Theory]
    [InlineData("2024-01-02T03:04:05Z", "HasDefaultValue(new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc))")]
    [InlineData("2024-01-02T03:04:05", "HasDefaultValue(new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Unspecified))")]
    [InlineData("2024-01-02T03:04:05.250Z", "HasDefaultValue(new DateTime(2024, 1, 2, 3, 4, 5, 250, DateTimeKind.Utc))")]
    public void Generate_DateTimeDefault_UsesTypedLiteral(string value, string expected)
    {
        var config = Configuration(new PdcProperty { Name = "When", Type = "dateTime", DefaultValue = value });

        Assert.Contains(expected, config);
    }

    [Fact]
    public void Generate_DateTimeOffsetDefault_UsesTypedLiteral()
    {
        var config = Configuration(new PdcProperty
        {
            Name = "When",
            Type = "dateTimeOffset",
            DefaultValue = "2024-01-02T03:04:05+02:00",
        });

        Assert.Contains("HasDefaultValue(new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.FromMinutes(120)))", config);
    }

    [Fact]
    public void Generate_EnumDefault_ResolvesMemberName()
    {
        var config = Configuration(
            new PdcProperty { Name = "Status", Type = "enum", EnumType = "OrderStatus", DefaultValue = "shipped" },
            OrderStatus());

        Assert.Contains("HasDefaultValue(OrderStatus.Shipped)", config);
    }

    [Fact]
    public void Generate_EnumDefault_AllowsNumericValue()
    {
        var config = Configuration(
            new PdcProperty { Name = "Status", Type = "enum", EnumType = "OrderStatus", DefaultValue = "10" },
            OrderStatus());

        Assert.Contains("HasDefaultValue((OrderStatus)10)", config);
    }

    [Fact]
    public void Generate_EnumDefault_UnknownMember_Throws()
    {
        var document = DocumentWith(
            new PdcProperty { Name = "Status", Type = "enum", EnumType = "OrderStatus", DefaultValue = "Bogus" },
            OrderStatus());

        var exception = Assert.Throws<PdcFormatException>(() => new EfCoreGenerator(document).Generate());

        Assert.Contains("Status", exception.Message);
        Assert.Contains("OrderStatus", exception.Message);
    }

    [Theory]
    [InlineData("int", "abc")]
    [InlineData("bool", "yes")]
    [InlineData("double", "NaN")]
    [InlineData("guid", "not-a-guid")]
    [InlineData("dateTime", "not-a-date")]
    public void Generate_InvalidDefault_Throws(string type, string value)
    {
        var document = DocumentWith(new PdcProperty { Name = "Value", Type = type, DefaultValue = value });

        var exception = Assert.Throws<PdcFormatException>(() => new EfCoreGenerator(document).Generate());

        Assert.Contains("Value", exception.Message);
    }

    [Fact]
    public void Generate_ByteArrayDefault_UsesBase64Literal()
    {
        var config = Configuration(new PdcProperty { Name = "Payload", Type = "byte[]", DefaultValue = "AQID" });

        Assert.Contains("HasDefaultValue(Convert.FromBase64String(\"AQID\"))", config);
    }

    [Fact]
    public void Generate_DecimalWithoutPrecision_AppliesDocumentedDefaults()
    {
        var config = Configuration(new PdcProperty { Name = "Amount", Type = "decimal" });

        Assert.Contains("HasPrecision(18, 2)", config);
    }

    [Theory]
    [InlineData(10, null, "HasPrecision(10, 2)")]
    [InlineData(null, 4, "HasPrecision(18, 4)")]
    [InlineData(20, 6, "HasPrecision(20, 6)")]
    public void Generate_DecimalWithPartialPrecision_FillsMissingDefaults(int? precision, int? scale, string expected)
    {
        var config = Configuration(new PdcProperty
        {
            Name = "Amount",
            Type = "decimal",
            Precision = precision,
            Scale = scale,
        });

        Assert.Contains(expected, config);
    }

    [Fact]
    public void Generate_DataAnnotations_DecimalUsesDocumentedDefaults()
    {
        var entity = Entity(
            new PdcProperty { Name = "Amount", Type = "decimal" },
            new EfCoreGeneratorOptions { GenerateDataAnnotations = true });

        Assert.Contains("[Precision(18, 2)]", entity);
    }

    [Fact]
    public void Generate_OptionalByteArray_IsNullable()
    {
        var entity = Entity(new PdcProperty { Name = "Payload", Type = "byte[]" });

        Assert.Contains("public byte[]? Payload { get; set; }", entity);
        Assert.DoesNotContain("public byte[] Payload { get; set; }", entity);
    }

    [Fact]
    public void Generate_RequiredByteArray_UsesNullForgivingInitializer()
    {
        var entity = Entity(new PdcProperty { Name = "Payload", Type = "byte[]", Required = true });

        Assert.Contains("public byte[] Payload { get; set; } = null!;", entity);
    }

    [Fact]
    public void Generate_WithoutConfigurationClasses_EmitsAnnotationsInstead()
    {
        var document = new PdcDocument
        {
            Namespace = "Demo.Domain",
            DbContextName = "DemoDbContext",
            Entities =
            {
                new PdcEntity
                {
                    Name = "Product",
                    Table = "products",
                    Properties =
                    {
                        new PdcProperty { Name = "Id", Type = "guid", Required = true },
                        new PdcProperty { Name = "Sku", Type = "string", Required = true, MaxLength = 40 },
                        new PdcProperty { Name = "SkuCode", Type = "string", Column = "sku_code" },
                        new PdcProperty { Name = "Price", Type = "decimal", Required = true, Precision = 10, Scale = 4 },
                    },
                    PrimaryKey = { "Id" },
                    Indexes = { new PdcIndex { Name = "IX_products_sku", Properties = { "Sku" }, Unique = true } },
                },
            },
        };

        var result = new EfCoreGenerator(document, new EfCoreGeneratorOptions { GenerateConfigurationClasses = false }).Generate();

        Assert.DoesNotContain(result.Files, f => f.Name == "ProductConfiguration.cs");

        var product = Assert.Single(result.Files, f => f.Name == "Product.cs").Content;
        Assert.Contains("using System.ComponentModel.DataAnnotations;", product);
        Assert.Contains("[Table(\"products\")]", product);
        Assert.Contains("[Key]", product);
        Assert.Contains("[MaxLength(40)]", product);
        Assert.Contains("[Column(\"sku_code\")]", product);
        Assert.Contains("[Precision(10, 4)]", product);
        Assert.Contains("[Index(nameof(Sku), IsUnique = true, Name = \"IX_products_sku\")]", product);

        var context = Assert.Single(result.Files, f => f.Name == "DemoDbContext.cs").Content;
        Assert.DoesNotContain("ApplyConfiguration", context);
    }

    [Fact]
    public void Generate_WithoutConfigurationClasses_EmitsRelationshipAnnotations()
    {
        var document = new PdcDocument
        {
            Namespace = "Demo.Domain",
            Entities =
            {
                new PdcEntity
                {
                    Name = "Order",
                    Properties = { new PdcProperty { Name = "Id", Type = "guid", Required = true } },
                    PrimaryKey = { "Id" },
                    Relationships =
                    {
                        new PdcRelationship
                        {
                            Type = "one-to-many",
                            Target = "OrderItem",
                            Navigation = "Items",
                            InverseNavigation = "Order",
                            ForeignKey = { "OrderId" },
                            Required = true,
                            DeleteBehavior = "Restrict",
                        },
                    },
                },
                new PdcEntity
                {
                    Name = "OrderItem",
                    Properties =
                    {
                        new PdcProperty { Name = "Id", Type = "guid", Required = true },
                        new PdcProperty { Name = "OrderId", Type = "guid", Required = true },
                    },
                    PrimaryKey = { "Id" },
                },
            },
        };

        var result = new EfCoreGenerator(document, new EfCoreGeneratorOptions { GenerateConfigurationClasses = false }).Generate();

        var order = Assert.Single(result.Files, f => f.Name == "Order.cs").Content;
        Assert.Contains("[InverseProperty(nameof(OrderItem.Order))]", order);
        Assert.Contains("public ICollection<OrderItem> Items", order);

        var item = Assert.Single(result.Files, f => f.Name == "OrderItem.cs").Content;
        Assert.Contains(
            "    [InverseProperty(nameof(Order.Items))]\n" +
            "    [ForeignKey(nameof(OrderId))]\n" +
            "    [Required]\n" +
            "    [DeleteBehavior(DeleteBehavior.Restrict)]\n" +
            "    public Order? Order",
            item);

        Assert.Empty(Compile(order, item).Select(diagnostic => diagnostic.ToString()));
    }

    [Fact]
    public void Generate_WithoutConfigurationClasses_RejectsDefaultValue()
    {
        var document = DocumentWith(new PdcProperty { Name = "Label", Type = "string", DefaultValue = "draft" });

        var exception = Assert.Throws<PdcFormatException>(() =>
            new EfCoreGenerator(document, new EfCoreGeneratorOptions { GenerateConfigurationClasses = false }));

        Assert.Contains("defaultValue", exception.Message);
        Assert.Contains("annotations", exception.Message);
        Assert.Contains("Label", exception.Message);
    }

    [Fact]
    public void Generate_WithoutConfigurationClasses_RejectsCompositeForeignKey()
    {
        var document = new PdcDocument
        {
            Namespace = "Demo.Domain",
            Entities =
            {
                new PdcEntity
                {
                    Name = "Order",
                    Properties = { new PdcProperty { Name = "Id", Type = "guid", Required = true } },
                    PrimaryKey = { "Id" },
                    Relationships =
                    {
                        new PdcRelationship
                        {
                            Target = "OrderItem",
                            ForeignKey = { "OrderId", "TenantId" },
                        },
                    },
                },
                new PdcEntity
                {
                    Name = "OrderItem",
                    Properties =
                    {
                        new PdcProperty { Name = "Id", Type = "guid", Required = true },
                        new PdcProperty { Name = "OrderId", Type = "guid", Required = true },
                        new PdcProperty { Name = "TenantId", Type = "guid", Required = true },
                    },
                    PrimaryKey = { "Id" },
                },
            },
        };

        var exception = Assert.Throws<PdcFormatException>(() =>
            new EfCoreGenerator(document, new EfCoreGeneratorOptions { GenerateConfigurationClasses = false }));

        Assert.Contains("composite foreign key", exception.Message);
        Assert.Contains("annotations", exception.Message);
    }

    [Fact]
    public void Generate_WithoutConfigurationClasses_ManyToManyUsesInversePropertyAnnotations()
    {
        var document = new PdcDocument
        {
            Namespace = "Demo.Domain",
            Entities =
            {
                new PdcEntity
                {
                    Name = "Post",
                    Properties = { new PdcProperty { Name = "Id", Type = "guid", Required = true } },
                    PrimaryKey = { "Id" },
                    Relationships = { new PdcRelationship { Type = "many-to-many", Target = "Tag" } },
                },
                new PdcEntity
                {
                    Name = "Tag",
                    Properties = { new PdcProperty { Name = "Id", Type = "guid", Required = true } },
                    PrimaryKey = { "Id" },
                },
            },
        };

        var result = new EfCoreGenerator(document, new EfCoreGeneratorOptions { GenerateConfigurationClasses = false }).Generate();

        var post = Assert.Single(result.Files, f => f.Name == "Post.cs").Content;
        Assert.Contains("[InverseProperty(nameof(Tag.Posts))]", post);

        var tag = Assert.Single(result.Files, f => f.Name == "Tag.cs").Content;
        Assert.Contains("[InverseProperty(nameof(Post.Tags))]", tag);

        Assert.Empty(Compile(post, tag).Select(diagnostic => diagnostic.ToString()));
    }

    [Fact]
    public void Generate_WithoutConfigurationClasses_RejectsManyToManyJoinTable()
    {
        var document = new PdcDocument
        {
            Namespace = "Demo.Domain",
            Entities =
            {
                new PdcEntity
                {
                    Name = "Post",
                    Properties = { new PdcProperty { Name = "Id", Type = "guid", Required = true } },
                    PrimaryKey = { "Id" },
                    Relationships =
                    {
                        new PdcRelationship
                        {
                            Type = "many-to-many",
                            Target = "Tag",
                            JoinTable = "PostTags",
                        },
                    },
                },
                new PdcEntity
                {
                    Name = "Tag",
                    Properties = { new PdcProperty { Name = "Id", Type = "guid", Required = true } },
                    PrimaryKey = { "Id" },
                },
            },
        };

        var exception = Assert.Throws<PdcFormatException>(() =>
            new EfCoreGenerator(document, new EfCoreGeneratorOptions { GenerateConfigurationClasses = false }));

        Assert.Contains("joinTable", exception.Message);
        Assert.Contains("annotations", exception.Message);
    }

    private static IReadOnlyList<Diagnostic> Compile(params string[] sources)
    {
        var references = new Dictionary<string, MetadataReference>(StringComparer.OrdinalIgnoreCase);

        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string trustedAssemblies)
        {
            foreach (var path in trustedAssemblies.Split(Path.PathSeparator))
                references[path] = MetadataReference.CreateFromFile(path);
        }

        // [Table]/[Column] come from the shared framework; [Index], [Precision], and
        // [DeleteBehavior] come from EF Core, which is not in the test host's trusted assemblies.
        foreach (var assembly in new[]
                 {
                     typeof(System.ComponentModel.DataAnnotations.Schema.ColumnAttribute).Assembly,
                     typeof(Microsoft.EntityFrameworkCore.IndexAttribute).Assembly,
                 })
        {
            references[assembly.Location] = MetadataReference.CreateFromFile(assembly.Location);
        }

        var compilation = CSharpCompilation.Create(
            assemblyName: "GeneratedEntities",
            syntaxTrees: sources.Select(source =>
                CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))),
            references: references.Values,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        return compilation.GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToList();
    }
}
