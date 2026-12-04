using System.Text;
using SchemaForge.EFCore;
using Xunit;

namespace SchemaForge.EFCore.Tests;

public class SchemaForgeApiTests
{
    private const string ValidJson = """
        {
          "version": "1.0",
          "namespace": "Demo.Domain",
          "dbContextName": "DemoDbContext",
          "entities": [
            {
              "name": "Product",
              "properties": [
                { "name": "Id", "type": "guid", "required": true },
                { "name": "Name", "type": "string", "required": true }
              ],
              "primaryKey": ["Id"]
            }
          ]
        }
        """;

    [Fact]
    public void Validate_ValidDocument_DoesNotThrow()
    {
        SchemaForgeGenerator.Validate(ValidJson);
    }

    [Fact]
    public void Validate_SemanticallyInvalidDocument_Throws()
    {
        var json = """{ "version": "1.0", "entities": [] }""";

        Assert.Throws<PdcFormatException>(() => SchemaForgeGenerator.Validate(json));
    }

    [Fact]
    public async Task GenerateAsync_FromStream_GeneratesFiles()
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(ValidJson));

        var result = await SchemaForgeGenerator.GenerateAsync(stream);

        Assert.Contains(result.Files, f => f.Name == "Product.cs");
        Assert.Contains(result.Files, f => f.Name == "DemoDbContext.cs");
    }

    [Fact]
    public async Task GenerateAsync_FromString_GeneratesFiles()
    {
        var result = await SchemaForgeGenerator.GenerateAsync(ValidJson);

        Assert.Contains(result.Files, f => f.Name == "DemoDbContext.cs");
    }

    [Fact]
    public void Generate_EmitsLfOnlyContent()
    {
        var result = SchemaForgeGenerator.Generate(ValidJson);

        Assert.All(result.Files, file => Assert.DoesNotContain('\r', file.Content));
        Assert.All(result.Files, file => Assert.EndsWith("\n", file.Content));
    }

    [Fact]
    public async Task WriteToAsync_WritesLfOnlyFiles()
    {
        var result = SchemaForgeGenerator.Generate(ValidJson);
        var directory = Path.Combine(Path.GetTempPath(), "schemaforge-" + Guid.NewGuid().ToString("N"));

        try
        {
            await result.WriteToAsync(directory);

            foreach (var file in result.Files)
            {
                var path = Path.Combine(directory, file.Name);
                Assert.True(File.Exists(path), $"Expected generated file '{file.Name}'.");
                var bytes = await File.ReadAllBytesAsync(path);
                Assert.DoesNotContain((byte)'\r', bytes);
            }
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }
}
