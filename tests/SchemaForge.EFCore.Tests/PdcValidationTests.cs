using SchemaForge.EFCore;
using SchemaForge.EFCore.Cli;
using SchemaForge.EFCore.Generation;
using SchemaForge.EFCore.Model;
using Xunit;

namespace SchemaForge.EFCore.Tests;

public class PdcValidationTests
{
    private static PdcEntity Entity(string name = "Product") => new()
    {
        Name = name,
        Properties = { new PdcProperty { Name = "Id", Type = "guid", Required = true } },
        PrimaryKey = { "Id" },
    };

    private static PdcDocument Document(params PdcEntity[] entities)
    {
        var document = new PdcDocument
        {
            Namespace = "Demo.Domain",
            DbContextName = "DemoDbContext",
        };
        document.Entities.AddRange(entities);
        return document;
    }

    private static PdcFormatException AssertInvalid(PdcDocument document)
        => Assert.Throws<PdcFormatException>(() => new EfCoreGenerator(document));

    [Fact]
    public void Validate_EntityWithoutPrimaryKey_Throws()
    {
        var entity = Entity();
        entity.PrimaryKey.Clear();

        var exception = AssertInvalid(Document(entity));

        Assert.Contains("primary key", exception.Message);
        Assert.Contains("Product", exception.Message);
    }

    [Fact]
    public void Validate_DuplicatePrimaryKeyEntry_Throws()
    {
        var entity = Entity();
        entity.PrimaryKey.Add("Id");

        var exception = AssertInvalid(Document(entity));

        Assert.Contains("Duplicate primary-key entry", exception.Message);
    }

    [Fact]
    public void Validate_EmptyIndex_Throws()
    {
        var entity = Entity();
        entity.Indexes.Add(new PdcIndex { Name = "IX_products_empty" });

        var exception = AssertInvalid(Document(entity));

        Assert.Contains("IX_products_empty", exception.Message);
        Assert.Contains("does not define any properties", exception.Message);
    }

    [Fact]
    public void Validate_EntityNamesThatNormalizeTogether_Throws()
    {
        var exception = AssertInvalid(Document(Entity("order_item"), Entity("OrderItem")));

        Assert.Contains("normalize", exception.Message);
        Assert.Contains("OrderItem", exception.Message);
    }

    [Fact]
    public void Validate_PropertiesThatNormalizeTogether_Throws()
    {
        var entity = Entity();
        entity.Properties.Add(new PdcProperty { Name = "first_name", Type = "string" });
        entity.Properties.Add(new PdcProperty { Name = "FirstName", Type = "string" });

        var exception = AssertInvalid(Document(entity));

        Assert.Contains("normalize", exception.Message);
        Assert.Contains("FirstName", exception.Message);
    }

    [Fact]
    public void Validate_EntityAndEnumThatNormalizeTogether_Throws()
    {
        var document = Document(Entity("OrderStatus"));
        document.Enums.Add(new PdcEnum
        {
            Name = "order_status",
            Values = { new PdcEnumValue { Name = "Pending" } },
        });

        var exception = AssertInvalid(document);

        Assert.Contains("normalize", exception.Message);
        Assert.Contains("OrderStatus", exception.Message);
    }

    [Fact]
    public void Validate_GeneratedFileNamesThatCollide_Throws()
    {
        // "Foo" emits FooConfiguration.cs for its configuration class, which would overwrite
        // the entity file generated for an entity literally named "FooConfiguration".
        var exception = AssertInvalid(Document(Entity("Foo"), Entity("FooConfiguration")));

        Assert.Contains("Generated file", exception.Message);
        Assert.Contains("FooConfiguration.cs", exception.Message);
    }

    [Fact]
    public void Validate_DbSetNamesThatCollide_Throws()
    {
        var exception = AssertInvalid(Document(Entity("Index"), Entity("Indice")));

        Assert.Contains("DbSet", exception.Message);
        Assert.Contains("Indices", exception.Message);
    }

    [Fact]
    public void Validate_PropertyAndNavigationCollision_Throws()
    {
        var product = new PdcEntity
        {
            Name = "Product",
            Properties =
            {
                new PdcProperty { Name = "Id", Type = "guid", Required = true },
                new PdcProperty { Name = "OrderItems", Type = "string" },
            },
            PrimaryKey = { "Id" },
            Relationships =
            {
                new PdcRelationship
                {
                    Type = "one-to-many",
                    Target = "OrderItem",
                    Navigation = "OrderItems",
                    InverseNavigation = "Product",
                    ForeignKey = { "ProductId" },
                },
            },
        };

        var orderItem = new PdcEntity
        {
            Name = "OrderItem",
            Properties =
            {
                new PdcProperty { Name = "Id", Type = "guid", Required = true },
                new PdcProperty { Name = "ProductId", Type = "guid", Required = true },
            },
            PrimaryKey = { "Id" },
        };

        var exception = AssertInvalid(Document(product, orderItem));

        Assert.Contains("collision", exception.Message);
        Assert.Contains("OrderItems", exception.Message);
    }

    [Fact]
    public void Generate_ManyToManyDefaultInverseNavigation_ConfigurationReferencesEmittedMember()
    {
        var product = Entity();
        product.Relationships.Add(new PdcRelationship { Type = "many-to-many", Target = "OrderItem" });
        var orderItem = Entity("OrderItem");

        var result = new EfCoreGenerator(Document(product, orderItem)).Generate();

        var orderItemFile = Assert.Single(result.Files, f => f.Name == "OrderItem.cs");
        Assert.Contains("public ICollection<Product> Products { get; set; }", orderItemFile.Content);

        var configuration = Assert.Single(result.Files, f => f.Name == "ProductConfiguration.cs");
        Assert.Contains("builder.HasMany(x => x.OrderItems).WithMany(y => y.Products)", configuration.Content);
    }

    [Fact]
    public void Validate_UndefinedEnumType_Throws()
    {
        var entity = Entity();
        entity.Properties.Add(new PdcProperty { Name = "Status", Type = "enum", EnumType = "OrderStatus" });

        var exception = AssertInvalid(Document(entity));

        Assert.Contains("OrderStatus", exception.Message);
        Assert.Contains("undefined enum", exception.Message);
    }

    [Fact]
    public void Generate_EnumTypeReference_IsNormalized()
    {
        var document = new PdcDocument
        {
            Namespace = "Demo.Domain",
            DbContextName = "DemoDbContext",
            Enums =
            {
                new PdcEnum
                {
                    Name = "OrderStatus",
                    Values = { new PdcEnumValue { Name = "Pending" } },
                },
            },
            Entities =
            {
                new PdcEntity
                {
                    Name = "Order",
                    Properties =
                    {
                        new PdcProperty { Name = "Id", Type = "guid", Required = true },
                        new PdcProperty { Name = "Status", Type = "enum", EnumType = "order_status", Required = true },
                    },
                    PrimaryKey = { "Id" },
                },
            },
        };

        var order = Assert.Single(new EfCoreGenerator(document).Generate().Files, f => f.Name == "Order.cs");

        Assert.Contains("public OrderStatus Status { get; set; }", order.Content);
    }

    [Theory]
    [InlineData("""{ "entities": null }""", "entities")]
    [InlineData("""{ "entities": [ null ] }""", "entities")]
    [InlineData("""{ "entities": [ { "name": "Product", "properties": null } ] }""", "properties")]
    [InlineData("""{ "entities": [ { "name": "Product", "primaryKey": null } ] }""", "primaryKey")]
    [InlineData("""{ "entities": [ { "name": "Product", "indexes": [ { "properties": null } ] } ] }""", "properties")]
    [InlineData("""{ "entities": [ { "name": "Product", "relationships": [ { "foreignKey": null } ] } ] }""", "foreignKey")]
    [InlineData("""{ "entities": [], "enums": [ { "name": "Status", "values": null } ] }""", "values")]
    public void Parse_NullCollection_ThrowsClearError(string json, string expected)
    {
        var exception = Assert.Throws<PdcFormatException>(() => PdcParser.Parse(json));

        Assert.Contains(expected, exception.Message);
    }

    [Fact]
    public void Validate_ProgrammaticNullProperties_ThrowsClearError()
    {
        var entity = Entity();
        entity.Properties = null!;

        var exception = AssertInvalid(Document(entity));

        Assert.Contains("properties", exception.Message);
    }

    [Theory]
    [InlineData(-5)]
    [InlineData(0)]
    public void Validate_MaxLengthOutOfRange_Throws(int maxLength)
    {
        var entity = Entity("Item");
        entity.Properties.Add(new PdcProperty { Name = "Code", Type = "string", MaxLength = maxLength });

        var exception = AssertInvalid(Document(entity));

        Assert.Contains("maxLength", exception.Message);
        Assert.Contains("Code", exception.Message);
    }

    [Theory]
    [InlineData(-5, 2)]
    [InlineData(0, 2)]
    public void Validate_PrecisionOutOfRange_Throws(int precision, int scale)
    {
        var entity = Entity("Item");
        entity.Properties.Add(new PdcProperty { Name = "Price", Type = "decimal", Precision = precision, Scale = scale });

        var exception = AssertInvalid(Document(entity));

        Assert.Contains("precision", exception.Message);
        Assert.Contains("Price", exception.Message);
    }

    [Fact]
    public void Validate_NegativeScale_Throws()
    {
        var entity = Entity("Item");
        entity.Properties.Add(new PdcProperty { Name = "Price", Type = "decimal", Precision = 18, Scale = -1 });

        var exception = AssertInvalid(Document(entity));

        Assert.Contains("scale", exception.Message);
        Assert.Contains("Price", exception.Message);
    }

    [Fact]
    public void Validate_ScaleGreaterThanPrecision_Throws()
    {
        var entity = Entity("Item");
        entity.Properties.Add(new PdcProperty { Name = "Price", Type = "decimal", Precision = 5, Scale = 6 });

        var exception = AssertInvalid(Document(entity));

        Assert.Contains("scale", exception.Message);
        Assert.Contains("precision", exception.Message);
        Assert.Contains("Price", exception.Message);
    }

    [Theory]
    [InlineData("string[]", null, "a")]
    [InlineData("enum[]", "Status", "Pending")]
    public void Validate_CollectionDefaultValue_Throws(string type, string? enumType, string defaultValue)
    {
        var entity = Entity("Item");
        entity.Properties.Add(new PdcProperty
        {
            Name = "Values",
            Type = type,
            EnumType = enumType,
            DefaultValue = defaultValue,
        });

        var document = Document(entity);
        if (enumType is not null)
        {
            document.Enums.Add(new PdcEnum
            {
                Name = enumType,
                Values = { new PdcEnumValue { Name = defaultValue } },
            });
        }

        var exception = AssertInvalid(document);

        Assert.Contains("defaultValue", exception.Message);
        Assert.Contains("collection", exception.Message);
    }

    [Theory]
    [InlineData("Set Null")]
    [InlineData("bogus")]
    public void Validate_UnknownDeleteBehavior_Throws(string behavior)
    {
        var exception = AssertInvalid(Document(
            OrderWithDeleteBehavior("Order", behavior),
            OrderItem()));

        Assert.Contains("deleteBehavior", exception.Message);
        Assert.Contains(behavior, exception.Message);
        Assert.Contains("ClientSetNull", exception.Message);
    }

    [Theory]
    [InlineData("cascade")]
    [InlineData("NoAction")]
    [InlineData(" setnull ")]
    [InlineData("CLIENTSETNULL")]
    public void Validate_KnownDeleteBehavior_AcceptsCaseAndWhitespace(string behavior)
    {
        var result = new EfCoreGenerator(Document(
            OrderWithDeleteBehavior("Order", behavior),
            OrderItem())).Generate();

        Assert.NotEmpty(result.Files);
    }

    private static PdcEntity OrderWithDeleteBehavior(string name, string behavior) => new()
    {
        Name = name,
        Properties = { new PdcProperty { Name = "Id", Type = "guid", Required = true } },
        PrimaryKey = { "Id" },
        Relationships =
        {
            new PdcRelationship
            {
                Type = "one-to-many",
                Target = "OrderItem",
                ForeignKey = { "OrderId" },
                DeleteBehavior = behavior,
            },
        },
    };

    private static PdcEntity OrderItem() => new()
    {
        Name = "OrderItem",
        Properties =
        {
            new PdcProperty { Name = "Id", Type = "guid", Required = true },
            new PdcProperty { Name = "OrderId", Type = "guid", Required = true },
        },
        PrimaryKey = { "Id" },
    };

    [Theory]
    [InlineData("""{ "entities": [ { "name": "Product", "properties": [ { "name": "Id", "type": "guid" } ] } ] }""", "primary key")]
    [InlineData("""{ "entities": [ { "name": "Product", "properties": null } ] }""", "properties")]
    [InlineData("""{ "entities": [ { "name": "Item", "properties": [ { "name": "Id", "type": "guid" }, { "name": "Code", "type": "string", "maxLength": -5 } ], "primaryKey": ["Id"] } ] }""", "maxLength")]
    [InlineData("""{ "entities": [ { "name": "Item", "properties": [ { "name": "Id", "type": "guid" }, { "name": "Tags", "type": "string[]", "defaultValue": "a" } ], "primaryKey": ["Id"] } ] }""", "defaultValue")]
    [InlineData("""{ "entities": [ { "name": "Order", "properties": [ { "name": "Id", "type": "guid" } ], "primaryKey": ["Id"], "relationships": [ { "target": "OrderItem", "foreignKey": ["OrderId"], "deleteBehavior": "bogus" } ] }, { "name": "OrderItem", "properties": [ { "name": "Id", "type": "guid" }, { "name": "OrderId", "type": "guid" } ], "primaryKey": ["Id"] } ] }""", "deleteBehavior")]
    public async Task Cli_InvalidPdc_ReturnsCleanErrorWithoutStackTrace(string json, string expected)
    {
        var directory = Path.Combine(Path.GetTempPath(), "schemaforge-validation-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            var input = Path.Combine(directory, "pdc.json");
            await File.WriteAllTextAsync(input, json);

            var stdout = new StringWriter();
            var stderr = new StringWriter();
            var exitCode = await Program.RunAsync(
                new[] { "generate", "--input", input, "--output", Path.Combine(directory, "out") },
                stdout,
                stderr);

            var error = stderr.ToString();
            Assert.Equal(1, exitCode);
            Assert.StartsWith("Error:", error);
            Assert.Contains(expected, error);
            Assert.DoesNotContain("   at ", error);
            Assert.DoesNotContain("Unhandled exception", error);
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // Best-effort cleanup of the temporary directory.
            }
            catch (UnauthorizedAccessException)
            {
                // Best-effort cleanup of the temporary directory.
            }
        }
    }
}
