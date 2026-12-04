using SchemaForge.EFCore.Generation;
using Xunit;

namespace SchemaForge.EFCore.Tests;

public class NameNormalizerTests
{
    [Theory]
    [InlineData("product", "Product")]
    [InlineData("order_item", "OrderItem")]
    [InlineData("createdAt", "CreatedAt")]
    [InlineData("snake_case_name", "SnakeCaseName")]
    [InlineData("kebab-case", "KebabCase")]
    [InlineData("2faToken", "_2faToken")]
    [InlineData("", "_")]
    public void PascalCase_Normalizes(string input, string expected)
    {
        Assert.Equal(expected, NameNormalizer.PascalCase(input));
    }
}
