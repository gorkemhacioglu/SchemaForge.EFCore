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
    [InlineData("naïve", "Naïve")]
    [InlineData("über_code", "ÜberCode")]
    [InlineData("order_πρώτο", "OrderΠρώτο")]
    [InlineData("日本語", "日本語")]
    [InlineData("", "_")]
    public void PascalCase_Normalizes(string input, string expected)
    {
        Assert.Equal(expected, NameNormalizer.PascalCase(input));
    }
}
