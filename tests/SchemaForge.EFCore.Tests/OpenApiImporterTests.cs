using SchemaForge.EFCore.Import;
using Xunit;

namespace SchemaForge.EFCore.Tests;

public class OpenApiImporterTests
{
    [Fact]
    public async Task Import_MapsObjectSchemasToEntities()
    {
        const string json = """
            {
              "openapi": "3.0.0",
              "info": { "title": "Shop", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Product": {
                    "type": "object",
                    "required": ["id", "name"],
                    "properties": {
                      "id": { "type": "string", "format": "uuid" },
                      "name": { "type": "string", "maxLength": 200 },
                      "price": { "type": "number" },
                      "createdAt": { "type": "string", "format": "date-time" }
                    }
                  }
                }
              }
            }
            """;

        var doc = await OpenApiImporter.ImportAsync(json, "Demo");

        var product = Assert.Single(doc.Entities);
        Assert.Equal("Product", product.Name);
        Assert.Equal(4, product.Properties.Count);
        Assert.Contains(product.Properties, p => p.Name == "name" && p.Required && p.MaxLength == 200);
        Assert.Contains(product.Properties, p => p.Name == "price" && p.Type == "decimal");
        Assert.Contains(product.Properties, p => p.Name == "createdAt" && p.Type == "dateTime");
    }
}
