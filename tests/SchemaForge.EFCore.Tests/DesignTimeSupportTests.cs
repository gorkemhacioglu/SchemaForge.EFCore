using SchemaForge.EFCore.Generation;
using SchemaForge.EFCore.Model;
using Xunit;

namespace SchemaForge.EFCore.Tests;

public class DesignTimeSupportTests
{
    private static PdcDocument Document() => new()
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
                    new PdcProperty { Name = "Name", Type = "string", Required = true },
                },
                PrimaryKey = { "Id" },
            },
        },
    };

    [Fact]
    public void Generate_EmitsOnModelCreatingPartialHook()
    {
        var context = Assert.Single(new EfCoreGenerator(Document()).Generate().Files, f => f.Name == "DemoDbContext.cs");

        Assert.Contains("OnModelCreatingPartial(modelBuilder);", context.Content);
        Assert.Contains("partial void OnModelCreatingPartial(ModelBuilder modelBuilder);", context.Content);
    }

    [Fact]
    public void Generate_EmitsOnConfiguringWithPartialHook()
    {
        var context = Assert.Single(new EfCoreGenerator(Document()).Generate().Files, f => f.Name == "DemoDbContext.cs");

        Assert.Contains("protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)", context.Content);
        Assert.Contains("OnConfiguringPartial(optionsBuilder);", context.Content);
        Assert.Contains("partial void OnConfiguringPartial(DbContextOptionsBuilder optionsBuilder);", context.Content);
    }

    [Fact]
    public void Generate_DoesNotEmitDesignTimeFactoryByDefault()
    {
        var result = new EfCoreGenerator(Document()).Generate();

        Assert.DoesNotContain(result.Files, f => f.Name == "DemoDbContextFactory.cs");
    }

    [Fact]
    public void Generate_EmitsDesignTimeFactoryWhenEnabled()
    {
        var options = new EfCoreGeneratorOptions { GenerateDesignTimeFactory = true };
        var factory = Assert.Single(new EfCoreGenerator(Document(), options).Generate().Files, f => f.Name == "DemoDbContextFactory.cs");

        Assert.Contains("public partial class DemoDbContextFactory : IDesignTimeDbContextFactory<DemoDbContext>", factory.Content);
        Assert.Contains("public DemoDbContext CreateDbContext(string[] args)", factory.Content);
        Assert.Contains("return new DemoDbContext();", factory.Content);
    }
}
