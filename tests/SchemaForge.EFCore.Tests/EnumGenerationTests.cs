using SchemaForge.EFCore;
using SchemaForge.EFCore.Generation;
using SchemaForge.EFCore.Model;
using Xunit;

namespace SchemaForge.EFCore.Tests;

public class EnumGenerationTests
{
    private static PdcDocument Document()
    {
        return new PdcDocument
        {
            Namespace = "Demo.Domain",
            Enums =
            {
                new PdcEnum
                {
                    Name = "OrderStatus",
                    Values =
                    {
                        new PdcEnumValue { Name = "Pending" },
                        new PdcEnumValue { Name = "Shipped", Value = 10 },
                        new PdcEnumValue { Name = "Delivered", Value = 20 },
                    },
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
                        new PdcProperty { Name = "Status", Type = "enum", EnumType = "OrderStatus", Required = true },
                    },
                    PrimaryKey = { "Id" },
                },
            },
        };
    }

    [Fact]
    public void Generate_EmitsEnumType()
    {
        var result = new EfCoreGenerator(Document()).Generate();
        var enumFile = Assert.Single(result.Files, f => f.Name == "OrderStatus.cs");

        Assert.Contains("public enum OrderStatus", enumFile.Content);
        Assert.Contains("Pending,", enumFile.Content);
        Assert.Contains("Shipped = 10,", enumFile.Content);
        Assert.Contains("Delivered = 20,", enumFile.Content);
    }

    [Fact]
    public void Generate_UsesEnumAsPropertyType()
    {
        var result = new EfCoreGenerator(Document()).Generate();
        var order = Assert.Single(result.Files, f => f.Name == "Order.cs");

        Assert.Contains("public OrderStatus Status { get; set; }", order.Content);
    }

    [Fact]
    public void Parse_ReadsEnumDefinitionsFromJson()
    {
        const string json = """
            {
              "namespace": "Demo.Domain",
              "enums": [
                { "name": "OrderStatus", "values": [ "Pending", { "name": "Shipped", "value": 10 } ] }
              ],
              "entities": [
                { "name": "Order", "properties": [ { "name": "Id", "type": "guid", "required": true } ], "primaryKey": ["Id"] }
              ]
            }
            """;

        var doc = PdcParser.Parse(json);

        var status = Assert.Single(doc.Enums);
        Assert.Equal("OrderStatus", status.Name);
        Assert.Equal(2, status.Values.Count);
        Assert.Equal("Pending", status.Values[0].Name);
        Assert.Null(status.Values[0].Value);
        Assert.Equal("Shipped", status.Values[1].Name);
        Assert.Equal(10, status.Values[1].Value);
    }

    [Fact]
    public void Generate_EnumWithoutValues_Throws()
    {
        var doc = new PdcDocument
        {
            Enums = { new PdcEnum { Name = "Empty" } },
            Entities =
            {
                new PdcEntity
                {
                    Name = "Thing",
                    Properties = { new PdcProperty { Name = "Id", Type = "int", Required = true } },
                },
            },
        };

        Assert.Throws<PdcFormatException>(() => new EfCoreGenerator(doc));
    }
}
