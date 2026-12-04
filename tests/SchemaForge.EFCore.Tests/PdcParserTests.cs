using SchemaForge.EFCore;
using SchemaForge.EFCore.Model;
using Xunit;

namespace SchemaForge.EFCore.Tests;

public class PdcParserTests
{
    [Fact]
    public void Parse_ReadsDocumentAndEntities()
    {
        const string json = """
            {
              "namespace": "Demo.Domain",
              "dbContextName": "DemoDbContext",
              "entities": [
                {
                  "name": "Product",
                  "table": "products",
                  "properties": [
                    { "name": "Id", "type": "guid", "required": true },
                    { "name": "Name", "type": "string", "required": true, "maxLength": 200 }
                  ],
                  "primaryKey": ["Id"]
                }
              ]
            }
            """;

        var doc = PdcParser.Parse(json);

        Assert.Equal("Demo.Domain", doc.Namespace);
        Assert.Equal("DemoDbContext", doc.DbContextName);
        var product = Assert.Single(doc.Entities);
        Assert.Equal("Product", product.Name);
        Assert.Equal("products", product.Table);
        Assert.Equal(2, product.Properties.Count);
        Assert.Equal(new[] { "Id" }, product.PrimaryKey);
    }

    [Fact]
    public void Parse_InvalidJson_Throws()
    {
        Assert.Throws<PdcFormatException>(() => PdcParser.Parse("{ not json"));
    }

    [Fact]
    public void Parse_ReadsVersionAndSchema()
    {
        const string json = """
            {
              "$schema": "https://example.test/pdc.schema.json",
              "version": "1.0",
              "entities": []
            }
            """;

        var doc = PdcParser.Parse(json);

        Assert.Equal("1.0", doc.Version);
        Assert.Equal("https://example.test/pdc.schema.json", doc.SchemaUri);
    }

    [Fact]
    public void Parse_MissingVersion_UsesCurrentVersion()
    {
        var doc = PdcParser.Parse("""{ "entities": [] }""");

        Assert.Equal(PdcDocument.CurrentVersion, doc.Version);
    }

    [Theory]
    [InlineData("2.0")]
    [InlineData("next")]
    [InlineData("")]
    public void Parse_UnsupportedVersion_Throws(string version)
    {
        var json = $$"""{ "version": "{{version}}", "entities": [] }""";

        var ex = Assert.Throws<PdcFormatException>(() => PdcParser.Parse(json));

        Assert.Contains("version", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Parse_UnknownTopLevelMember_Throws()
    {
        var ex = Assert.Throws<PdcFormatException>(() =>
            PdcParser.Parse("""{ "entities": [], "bogus": true }"""));

        Assert.Contains("bogus", ex.Message);
    }

    [Fact]
    public void Parse_UnknownEntityMember_Throws()
    {
        var ex = Assert.Throws<PdcFormatException>(() => PdcParser.Parse("""
            { "entities": [ { "name": "Product", "bogus": 1 } ] }
            """));

        Assert.Contains("bogus", ex.Message);
    }

    [Fact]
    public void Parse_UnknownEnumValueMember_Throws()
    {
        var ex = Assert.Throws<PdcFormatException>(() => PdcParser.Parse("""
            { "enums": [ { "name": "Status", "values": [ { "name": "Open", "bogus": 1 } ] } ] }
            """));

        Assert.Contains("bogus", ex.Message);
    }

    [Fact]
    public void Serialize_EmitsVersionAndSchema()
    {
        var document = new PdcDocument { SchemaUri = "https://example.test/pdc.schema.json" };

        var json = PdcParser.Serialize(document);

        Assert.Contains("\"version\": \"1.0\"", json);
        Assert.Contains("\"$schema\": \"https://example.test/pdc.schema.json\"", json);
    }

    [Fact]
    public void Validate_ValidDocument_DoesNotThrow()
    {
        PdcParser.Validate("""{ "version": "1.0", "entities": [] }""");
    }

    [Fact]
    public void Validate_InvalidDocument_Throws()
    {
        Assert.Throws<PdcFormatException>(() => PdcParser.Validate("{ not json"));
    }
}
