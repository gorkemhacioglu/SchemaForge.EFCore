using SchemaForge.EFCore.Generation;
using SchemaForge.EFCore.Model;
using Xunit;

namespace SchemaForge.EFCore.Tests;

public class DataAnnotationTests
{
    private static PdcDocument Document()
    {
        return new PdcDocument
        {
            Namespace = "Demo.Domain",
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
                        new PdcProperty { Name = "Price", Type = "decimal", Required = true, Precision = 18, Scale = 2 },
                        new PdcProperty { Name = "Description", Type = "string", Column = "description" },
                    },
                    PrimaryKey = { "Id" },
                    Indexes = { new PdcIndex { Name = "IX_products_sku", Properties = { "Sku" }, Unique = true } },
                },
            },
        };
    }

    [Fact]
    public void Generate_WithDataAnnotations_EmitsAttributes()
    {
        var options = new EfCoreGeneratorOptions { GenerateDataAnnotations = true };
        var result = new EfCoreGenerator(Document(), options).Generate();
        var product = Assert.Single(result.Files, f => f.Name == "Product.cs");

        Assert.Contains("using System.ComponentModel.DataAnnotations;", product.Content);
        Assert.Contains("using Microsoft.EntityFrameworkCore;", product.Content);
        Assert.Contains("[Key]", product.Content);
        Assert.Contains("[Required]", product.Content);
        Assert.Contains("[MaxLength(40)]", product.Content);
        Assert.Contains("[Precision(18, 2)]", product.Content);
        Assert.Contains("[Column(\"description\")]", product.Content);
        Assert.Contains("[Index(nameof(Sku), IsUnique = true, Name = \"IX_products_sku\")]", product.Content);
    }

    [Fact]
    public void Generate_WithoutDataAnnotations_OmitsAttributes()
    {
        var result = new EfCoreGenerator(Document()).Generate();
        var product = Assert.Single(result.Files, f => f.Name == "Product.cs");

        Assert.DoesNotContain("[Key]", product.Content);
        Assert.DoesNotContain("DataAnnotations", product.Content);
    }

    [Fact]
    public void Generate_CompositeKey_EmitsPrimaryKeyAttribute()
    {
        var doc = new PdcDocument
        {
            Namespace = "Demo.Domain",
            Entities =
            {
                new PdcEntity
                {
                    Name = "Tenant",
                    Properties =
                    {
                        new PdcProperty { Name = "TenantId", Type = "int", Required = true },
                        new PdcProperty { Name = "Id", Type = "int", Required = true },
                    },
                    PrimaryKey = { "TenantId", "Id" },
                },
            },
        };

        var result = new EfCoreGenerator(doc, new EfCoreGeneratorOptions { GenerateDataAnnotations = true }).Generate();
        var tenant = Assert.Single(result.Files, f => f.Name == "Tenant.cs");

        Assert.Contains("[PrimaryKey(nameof(TenantId), nameof(Id))]", tenant.Content);
    }
}
