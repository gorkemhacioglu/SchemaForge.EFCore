using SchemaForge.EFCore;
using SchemaForge.EFCore.Generation;
using SchemaForge.EFCore.Model;
using Xunit;

namespace SchemaForge.EFCore.Tests;

public class EfCoreGeneratorTests
{
    private static PdcDocument SampleDocument()
    {
        var product = new PdcEntity
        {
            Name = "Product",
            Table = "products",
            Properties =
            {
                new PdcProperty { Name = "Id", Type = "guid", Required = true },
                new PdcProperty { Name = "Sku", Type = "string", Required = true, MaxLength = 40 },
                new PdcProperty { Name = "Price", Type = "decimal", Required = true, Precision = 18, Scale = 2 },
                new PdcProperty { Name = "Description", Type = "string" },
            },
            PrimaryKey = { "Id" },
            Indexes = { new PdcIndex { Name = "IX_products_sku", Properties = { "Sku" }, Unique = true } },
            Relationships =
            {
                new PdcRelationship { Type = "one-to-many", Target = "OrderItem", Navigation = "OrderItems", InverseNavigation = "Product", ForeignKey = { "ProductId" } },
            },
        };

        var orderItem = new PdcEntity
        {
            Name = "OrderItem",
            Table = "order_items",
            Properties =
            {
                new PdcProperty { Name = "Id", Type = "guid", Required = true },
                new PdcProperty { Name = "ProductId", Type = "guid", Required = true },
                new PdcProperty { Name = "Quantity", Type = "int", Required = true },
            },
            PrimaryKey = { "Id" },
        };

        return new PdcDocument
        {
            Namespace = "Demo.Domain",
            DbContextName = "DemoDbContext",
            Entities = { product, orderItem },
        };
    }

    [Fact]
    public void Generate_EmitsEntityClasses()
    {
        var result = new EfCoreGenerator(SampleDocument()).Generate();
        var product = Assert.Single(result.Files, f => f.Name == "Product.cs");

        Assert.Contains("public partial class Product", product.Content);
        Assert.Contains("public Guid Id { get; set; }", product.Content);
        Assert.Contains("public decimal Price { get; set; }", product.Content);
        Assert.Contains("public string? Description { get; set; }", product.Content);
        Assert.Contains("public ICollection<OrderItem> OrderItems { get; set; } = new List<OrderItem>();", product.Content);
    }

    [Fact]
    public void Generate_EmitsInverseNavigationOnDependent()
    {
        var result = new EfCoreGenerator(SampleDocument()).Generate();
        var orderItem = Assert.Single(result.Files, f => f.Name == "OrderItem.cs");

        Assert.Contains("public Product? Product { get; set; }", orderItem.Content);
    }

    [Fact]
    public void Generate_EmitsDbContextWithSetsAndConfiguration()
    {
        var result = new EfCoreGenerator(SampleDocument()).Generate();
        var context = Assert.Single(result.Files, f => f.Name == "DemoDbContext.cs");

        Assert.Contains("public partial class DemoDbContext : DbContext", context.Content);
        Assert.Contains("public DbSet<Product> Products { get; set; } = null!;", context.Content);
        Assert.Contains("public DbSet<OrderItem> OrderItems { get; set; } = null!;", context.Content);
        Assert.Contains("modelBuilder.ApplyConfiguration(new ProductConfiguration());", context.Content);
    }

    [Fact]
    public void Generate_EmitsFluentConfiguration()
    {
        var result = new EfCoreGenerator(SampleDocument()).Generate();
        var config = Assert.Single(result.Files, f => f.Name == "ProductConfiguration.cs");

        Assert.Contains("public partial class ProductConfiguration : IEntityTypeConfiguration<Product>", config.Content);
        Assert.Contains("builder.ToTable(\"products\");", config.Content);
        Assert.Contains("builder.HasKey(x => x.Id);", config.Content);
        Assert.Contains("builder.Property(x => x.Sku).IsRequired().HasMaxLength(40).HasColumnName(\"Sku\");", config.Content);
        Assert.Contains("builder.Property(x => x.Price).IsRequired().HasPrecision(18, 2).HasColumnName(\"Price\");", config.Content);
        Assert.Contains("builder.HasIndex(x => x.Sku).IsUnique().HasDatabaseName(\"IX_products_sku\");", config.Content);
        Assert.Contains("builder.HasMany(x => x.OrderItems).WithOne(y => y.Product).HasForeignKey(y => y.ProductId).IsRequired().OnDelete(DeleteBehavior.Cascade);", config.Content);
    }

    [Fact]
    public void Generate_EmptyDocument_Throws()
    {
        Assert.Throws<PdcFormatException>(() => new EfCoreGenerator(new PdcDocument()));
    }

    [Fact]
    public void Generate_MissingForeignKey_Throws()
    {
        var doc = SampleDocument();
        doc.Entities[0].Relationships[0].ForeignKey[0] = "MissingId";

        Assert.Throws<PdcFormatException>(() => new EfCoreGenerator(doc));
    }
}
