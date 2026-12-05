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
    public async Task Import_MarksConventionalKeyRequiredWhenAbsentFromRequired()
    {
        // Regression: an `id` selected as the key was emitted as `Guid?` when the schema
        // omitted it from `required`, even though EF Core treats key values as non-nullable.
        const string json = """
            {
              "openapi": "3.0.0",
              "info": { "title": "Pets", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": {
                    "type": "object",
                    "properties": {
                      "id": { "type": "string", "format": "uuid" },
                      "visits": { "type": "array", "items": { "$ref": "#/components/schemas/Visit" } }
                    }
                  },
                  "Visit": {
                    "type": "object",
                    "properties": {
                      "id": { "type": "string", "format": "uuid" },
                      "visitedAt": { "type": "string", "format": "date-time" }
                    }
                  }
                }
              }
            }
            """;

        var doc = await OpenApiImporter.ImportAsync(json, "Pets.Domain");

        var visit = Assert.Single(doc.Entities, e => e.Name == "Visit");
        Assert.Equal(new[] { "id" }, visit.PrimaryKey);
        Assert.True(Assert.Single(visit.Properties, p => p.Name == "id").Required);

        var code = Assert.Single(new EfCoreGenerator(doc).Generate().Files, f => f.Name == "Visit.cs").Content;
        Assert.Contains("public Guid Id { get; set; }", code);
        Assert.DoesNotContain("public Guid? Id", code);
    }

    [Fact]
    public async Task Import_MarksXKeyPropertyRequiredWhenAbsentFromRequired()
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
        Assert.True(Assert.Single(product.Properties, p => p.Name == "sku").Required);

        var code = Assert.Single(new EfCoreGenerator(doc).Generate().Files, f => f.Name == "Product.cs").Content;
        Assert.Contains("public string Sku { get; set; } = null!;", code);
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

    [Fact]
    public async Task Import_MapsUuidDateAndByteFormats()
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
                    "required": ["id", "releasedOn", "thumbnail"],
                    "properties": {
                      "id": { "type": "string", "format": "uuid" },
                      "createdAt": { "type": "string", "format": "date-time" },
                      "releasedOn": { "type": "string", "format": "date" },
                      "thumbnail": { "type": "string", "format": "byte" },
                      "notes": { "type": "string" }
                    }
                  }
                }
              }
            }
            """;

        var doc = await OpenApiImporter.ImportAsync(json);

        var product = Assert.Single(doc.Entities);
        Assert.Equal("guid", Assert.Single(product.Properties, p => p.Name == "id").Type);
        Assert.Equal("dateTime", Assert.Single(product.Properties, p => p.Name == "createdAt").Type);
        Assert.Equal("dateTime", Assert.Single(product.Properties, p => p.Name == "releasedOn").Type);
        Assert.Equal("byte[]", Assert.Single(product.Properties, p => p.Name == "thumbnail").Type);
        Assert.True(Assert.Single(product.Properties, p => p.Name == "releasedOn").Required);

        var result = new EfCoreGenerator(doc).Generate();
        var code = Assert.Single(result.Files, f => f.Name == "Product.cs").Content;
        Assert.Contains("public Guid Id", code);
        Assert.Contains("public DateTime ReleasedOn", code);
        Assert.Contains("public byte[] Thumbnail", code);
    }

    [Fact]
    public async Task Import_MapsPrimitiveArraysToCollectionTypes()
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
                    "required": ["id", "tags"],
                    "properties": {
                      "id": { "type": "string", "format": "uuid" },
                      "tags": { "type": "array", "items": { "type": "string" } },
                      "scores": { "type": "array", "items": { "type": "integer", "format": "int32" } },
                      "relatedIds": { "type": "array", "items": { "type": "string", "format": "uuid" } },
                      "flags": { "type": "array", "items": { "type": "boolean" } },
                      "ratings": { "type": "array", "items": { "type": "number", "format": "double" } },
                      "releaseDays": { "type": "array", "items": { "type": "string", "format": "date" } }
                    }
                  }
                }
              }
            }
            """;

        var doc = await OpenApiImporter.ImportAsync(json);
        var product = Assert.Single(doc.Entities);

        Assert.Equal("string[]", Assert.Single(product.Properties, p => p.Name == "tags").Type);
        Assert.Equal("int[]", Assert.Single(product.Properties, p => p.Name == "scores").Type);
        Assert.Equal("guid[]", Assert.Single(product.Properties, p => p.Name == "relatedIds").Type);
        Assert.Equal("bool[]", Assert.Single(product.Properties, p => p.Name == "flags").Type);
        Assert.Equal("double[]", Assert.Single(product.Properties, p => p.Name == "ratings").Type);
        Assert.Equal("dateTime[]", Assert.Single(product.Properties, p => p.Name == "releaseDays").Type);
        Assert.True(Assert.Single(product.Properties, p => p.Name == "tags").Required);

        // Array types must survive generation rather than being rejected as unknown.
        var result = new EfCoreGenerator(doc).Generate();
        var code = Assert.Single(result.Files, f => f.Name == "Product.cs").Content;
        Assert.Contains("public string[] Tags { get; set; } = null!;", code);
        Assert.Contains("public int[]? Scores", code);
        Assert.Contains("public DateTime[]? ReleaseDays", code);
    }

    [Fact]
    public async Task Import_PreservesEnumTypedRefProperties()
    {
        const string json = """
            {
              "openapi": "3.0.0",
              "info": { "title": "Shop", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "ArticleStatus": { "type": "string", "enum": ["Draft", "Published"] },
                  "Article": {
                    "type": "object",
                    "required": ["id", "status"],
                    "properties": {
                      "id": { "type": "string", "format": "uuid" },
                      "status": { "$ref": "#/components/schemas/ArticleStatus" }
                    }
                  }
                }
              }
            }
            """;

        var doc = await OpenApiImporter.ImportAsync(json);

        var status = Assert.Single(doc.Entities, e => e.Name == "Article");
        var statusProperty = Assert.Single(status.Properties, p => p.Name == "status");
        Assert.Equal("enum", statusProperty.Type);
        Assert.Equal("ArticleStatus", statusProperty.EnumType);

        var enumDefinition = Assert.Single(doc.Enums);
        Assert.Equal("ArticleStatus", enumDefinition.Name);
        Assert.Equal(new[] { "Draft", "Published" }, enumDefinition.Values.Select(v => v.Name));

        var result = new EfCoreGenerator(doc).Generate();
        Assert.Contains(result.Files, f => f.Name == "ArticleStatus.cs");
        Assert.Contains("public ArticleStatus Status", Assert.Single(result.Files, f => f.Name == "Article.cs").Content);
    }

    [Fact]
    public async Task Import_DetectsPropertyLevelXKey()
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
                      "sku": { "type": "string", "x-key": true },
                      "name": { "type": "string" }
                    }
                  }
                }
              }
            }
            """;

        var doc = await OpenApiImporter.ImportAsync(json);

        Assert.Equal(new[] { "sku" }, Assert.Single(doc.Entities).PrimaryKey);
    }

    [Fact]
    public async Task Import_SynthesizesConventionalEntityIdAndFallbackKeys()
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
                      "customerId": { "type": "integer", "format": "int32" },
                      "name": { "type": "string" }
                    }
                  },
                  "AuditLog": {
                    "type": "object",
                    "properties": { "message": { "type": "string" } }
                  }
                }
              }
            }
            """;

        var doc = await OpenApiImporter.ImportAsync(json);

        var customer = Assert.Single(doc.Entities, e => e.Name == "Customer");
        Assert.Equal(new[] { "customerId" }, customer.PrimaryKey);

        var auditLog = Assert.Single(doc.Entities, e => e.Name == "AuditLog");
        Assert.Equal(new[] { "Id" }, auditLog.PrimaryKey);
        var synthesizedKey = Assert.Single(auditLog.Properties, p => p.Name == "Id");
        Assert.Equal("guid", synthesizedKey.Type);
        Assert.True(synthesizedKey.Required);

        // Both entities must be generatable with their derived keys.
        var result = new EfCoreGenerator(doc).Generate();
        Assert.Contains(result.Files, f => f.Name == "Customer.cs");
        Assert.Contains(result.Files, f => f.Name == "AuditLog.cs");
    }

    [Fact]
    public async Task Import_SupportsYamlInput()
    {
        const string yaml = """
            openapi: 3.0.0
            info:
              title: Shop
              version: 1.0.0
            paths: {}
            components:
              schemas:
                Product:
                  type: object
                  required:
                    - id
                  properties:
                    id:
                      type: string
                      format: uuid
                    name:
                      type: string
            """;

        var doc = await OpenApiImporter.ImportAsync(yaml, "YamlDemo");

        Assert.Equal("YamlDemo", doc.Namespace);
        var product = Assert.Single(doc.Entities);
        Assert.Equal("Product", product.Name);
        Assert.Equal("guid", Assert.Single(product.Properties, p => p.Name == "id").Type);
        Assert.Equal(new[] { "id" }, product.PrimaryKey);
    }

    [Fact]
    public async Task ImportFromFile_SupportsYamlFiles()
    {
        const string yaml = """
            openapi: 3.0.0
            info:
              title: Shop
              version: 1.0.0
            paths: {}
            components:
              schemas:
                Widget:
                  type: object
                  properties:
                    id:
                      type: string
                      format: uuid
            """;

        var path = Path.Combine(
            Path.GetTempPath(),
            "schemaforge-openapi-" + Guid.NewGuid().ToString("N") + ".yaml");

        try
        {
            await File.WriteAllTextAsync(path, yaml);
            var doc = await OpenApiImporter.ImportFromFileAsync(path);

            Assert.Equal("Widget", Assert.Single(doc.Entities).Name);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Import_SupportsSwagger20()
    {
        const string json = """
            {
              "swagger": "2.0",
              "info": { "title": "Shop", "version": "1.0.0" },
              "paths": {},
              "definitions": {
                "Product": {
                  "type": "object",
                  "required": ["id"],
                  "properties": {
                    "id": { "type": "string", "format": "uuid" },
                    "price": { "type": "number" },
                    "releasedOn": { "type": "string", "format": "date" }
                  }
                }
              }
            }
            """;

        var doc = await OpenApiImporter.ImportAsync(json);

        var product = Assert.Single(doc.Entities);
        Assert.Equal("Product", product.Name);
        Assert.Equal("guid", Assert.Single(product.Properties, p => p.Name == "id").Type);
        Assert.Equal("decimal", Assert.Single(product.Properties, p => p.Name == "price").Type);
        Assert.Equal("dateTime", Assert.Single(product.Properties, p => p.Name == "releasedOn").Type);
        Assert.Equal(new[] { "id" }, product.PrimaryKey);
        Assert.Contains(new EfCoreGenerator(doc).Generate().Files, f => f.Name == "Product.cs");
    }

    [Fact]
    public async Task Import_FlattensAllOfAndMaterializesInlineObjects()
    {
        const string json = """
            {
              "openapi": "3.0.0",
              "info": { "title": "Shop", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Auditable": {
                    "type": "object",
                    "properties": {
                      "id": { "type": "string", "format": "uuid" },
                      "createdAt": { "type": "string", "format": "date-time" }
                    }
                  },
                  "Order": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Auditable" },
                      {
                        "type": "object",
                        "required": ["shippingAddress"],
                        "properties": {
                          "total": { "type": "number" },
                          "shippingAddress": {
                            "type": "object",
                            "properties": {
                              "street": { "type": "string" },
                              "city": { "type": "string" }
                            }
                          }
                        }
                      }
                    ]
                  }
                }
              }
            }
            """;

        var doc = await OpenApiImporter.ImportAsync(json);

        var order = Assert.Single(doc.Entities, e => e.Name == "Order");
        Assert.Contains(order.Properties, p => p.Name == "id" && p.Type == "guid");
        Assert.Contains(order.Properties, p => p.Name == "createdAt" && p.Type == "dateTime");
        Assert.Contains(order.Properties, p => p.Name == "total" && p.Type == "decimal");
        Assert.Equal(new[] { "id" }, order.PrimaryKey);

        var relationship = Assert.Single(order.Relationships);
        Assert.Equal("one-to-one", relationship.Type);
        Assert.Equal("OrderShippingAddress", relationship.Target);
        Assert.True(relationship.Required);

        var nested = Assert.Single(doc.Entities, e => e.Name == "OrderShippingAddress");
        Assert.Contains(nested.Properties, p => p.Name == "street" && p.Type == "string");
        Assert.Contains(nested.Properties, p => p.Name == "city" && p.Type == "string");
        Assert.Contains(nested.Properties, p => p.Name == "OrderId" && p.Required);

        Assert.Contains(new EfCoreGenerator(doc).Generate().Files, f => f.Name == "OrderShippingAddress.cs");
    }

    [Fact]
    public async Task ImportFromUrl_DownloadsAndParsesDocument()
    {
        const string yaml = """
            openapi: 3.0.0
            info:
              title: Shop
              version: 1.0.0
            paths: {}
            components:
              schemas:
                RemoteThing:
                  type: object
                  properties:
                    id:
                      type: string
                      format: uuid
            """;

        var handler = new StaticHttpMessageHandler(yaml);
        using var client = new HttpClient(handler);

        var doc = await OpenApiImporter.ImportFromUrlAsync("https://example.test/openapi.yaml", "Remote", client);

        Assert.Equal("https://example.test/openapi.yaml", handler.LastRequestUri?.ToString());
        Assert.Equal("RemoteThing", Assert.Single(doc.Entities).Name);
    }

    [Fact]
    public async Task ImportFromUrl_RejectsNonHttpUrls()
    {
        await Assert.ThrowsAsync<PdcFormatException>(
            () => OpenApiImporter.ImportFromUrlAsync("ftp://example.test/openapi.yaml"));
    }

    [Theory]
    [InlineData("this is not an OpenAPI document")]
    [InlineData("{ \"openapi\": \"3.0.0\", \"components\": { \"schemas\": { \"Product\": ")]
    public async Task Import_InvalidDocument_ThrowsFormatExceptionWithoutStackTrace(string invalid)
    {
        var ex = await Assert.ThrowsAsync<PdcFormatException>(() => OpenApiImporter.ImportAsync(invalid));

        Assert.Contains("OpenAPI", ex.Message);
        Assert.DoesNotContain("   at ", ex.Message);
    }

    [Fact]
    public async Task Import_EmptyDocument_ThrowsFormatException()
    {
        await Assert.ThrowsAsync<PdcFormatException>(() => OpenApiImporter.ImportAsync("   "));
    }

    private sealed class StaticHttpMessageHandler : HttpMessageHandler
    {
        private readonly string _content;

        public StaticHttpMessageHandler(string content) => _content = content;

        public Uri? LastRequestUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            LastRequestUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(_content),
            });
        }
    }
}
