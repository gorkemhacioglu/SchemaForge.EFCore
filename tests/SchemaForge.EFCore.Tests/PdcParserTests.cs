using SchemaForge.EFCore;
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
}
