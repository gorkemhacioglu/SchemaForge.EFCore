using SchemaForge.EFCore;
using SchemaForge.EFCore.Generation;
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

    [Fact]
    public async Task Import_DetectsConventionalIdPrimaryKey()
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
                    "properties": {
                      "id": { "type": "string", "format": "uuid" },
                      "name": { "type": "string" }
                    }
                  }
                }
              }
            }
            """;

        var doc = await OpenApiImporter.ImportAsync(json);

        var product = Assert.Single(doc.Entities);
        Assert.Equal(new[] { "id" }, product.PrimaryKey);
    }

    [Fact]
    public async Task Import_DetectsPrimaryKeyFromXKey()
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
                    "x-key": "sku",
                    "properties": {
                      "sku": { "type": "string" },
                      "name": { "type": "string" }
                    }
                  }
                }
              }
            }
            """;

        var doc = await OpenApiImporter.ImportAsync(json);

        var product = Assert.Single(doc.Entities);
        Assert.Equal(new[] { "sku" }, product.PrimaryKey);
    }

    [Fact]
    public async Task Import_DetectsCompositePrimaryKeyFromXKeyArray()
    {
        const string json = """
            {
              "openapi": "3.0.0",
              "info": { "title": "Shop", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Tenant": {
                    "type": "object",
                    "x-key": ["tenantId", "id"],
                    "properties": {
                      "tenantId": { "type": "string" },
                      "id": { "type": "string" }
                    }
                  }
                }
              }
            }
            """;

        var doc = await OpenApiImporter.ImportAsync(json);

        var tenant = Assert.Single(doc.Entities);
        Assert.Equal(new[] { "tenantId", "id" }, tenant.PrimaryKey);
    }

    [Fact]
    public async Task Import_EmitsUniqueIndexesFromXUnique()
    {
        const string json = """
            {
              "openapi": "3.0.0",
              "info": { "title": "Shop", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Customer": {
                    "type": "object",
                    "properties": {
                      "id": { "type": "string", "format": "uuid" },
                      "email": { "type": "string", "x-unique": true }
                    }
                  }
                }
              }
            }
            """;

        var doc = await OpenApiImporter.ImportAsync(json);

        var customer = Assert.Single(doc.Entities);
        var index = Assert.Single(customer.Indexes);
        Assert.True(index.Unique);
        Assert.Equal(new[] { "email" }, index.Properties);
    }

    [Fact]
    public async Task Import_MapsArrayOfRefToOneToManyRelationship()
    {
        const string json = """
            {
              "openapi": "3.0.0",
              "info": { "title": "Shop", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Customer": {
                    "type": "object",
                    "properties": { "id": { "type": "string", "format": "uuid" } }
                  },
                  "Order": {
                    "type": "object",
                    "properties": {
                      "id": { "type": "string", "format": "uuid" },
                      "items": { "type": "array", "items": { "$ref": "#/components/schemas/OrderItem" } }
                    }
                  },
                  "OrderItem": {
                    "type": "object",
                    "properties": { "id": { "type": "string", "format": "uuid" } }
                  }
                }
              }
            }
            """;

        var doc = await OpenApiImporter.ImportAsync(json);

        var order = Assert.Single(doc.Entities, e => e.Name == "Order");
        var relationship = Assert.Single(order.Relationships);
        Assert.Equal("one-to-many", relationship.Type);
        Assert.Equal("OrderItem", relationship.Target);
        Assert.Equal("items", relationship.Navigation);
        Assert.Equal(new[] { "OrderId" }, relationship.ForeignKey);

        var orderItem = Assert.Single(doc.Entities, e => e.Name == "OrderItem");
        Assert.Contains(orderItem.Properties, p => p.Name == "OrderId" && p.Required);

        // The synthesized foreign key makes the imported document valid for generation.
        var result = new EfCoreGenerator(doc).Generate();
        Assert.Contains(result.Files, f => f.Name == "Order.cs");
    }
}
