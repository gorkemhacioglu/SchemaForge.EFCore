using SchemaForge.EFCore.Generation;
using SchemaForge.EFCore.Model;
using Xunit;

namespace SchemaForge.EFCore.Tests;

public class RelationshipAndColumnNameTests
{
    [Fact]
    public void RequiredOneToMany_EmitsIsRequiredAndConfiguredDeleteBehavior()
    {
        var doc = Document(new PdcRelationship
        {
            Type = "one-to-many",
            Target = "Book",
            Navigation = "Books",
            InverseNavigation = "Author",
            ForeignKey = { "AuthorId" },
            Required = true,
            DeleteBehavior = "Restrict",
        });

        var config = Configuration(doc, "Author");

        Assert.Contains(
            "builder.HasMany(x => x.Books).WithOne(y => y.Author).HasForeignKey(y => y.AuthorId).IsRequired().OnDelete(DeleteBehavior.Restrict);",
            config);
    }

    [Fact]
    public void OptionalOneToMany_HonorsConfiguredDeleteBehavior()
    {
        var doc = Document(new PdcRelationship
        {
            Type = "one-to-many",
            Target = "Book",
            Navigation = "Books",
            InverseNavigation = "Author",
            ForeignKey = { "AuthorId" },
            Required = false,
            DeleteBehavior = "NoAction",
        }, foreignKeyRequired: false);

        var config = Configuration(doc, "Author");

        Assert.Contains(
            "builder.HasMany(x => x.Books).WithOne(y => y.Author).HasForeignKey(y => y.AuthorId).OnDelete(DeleteBehavior.NoAction);",
            config);
        Assert.DoesNotContain("DeleteBehavior.SetNull", config);
        Assert.DoesNotContain("HasForeignKey(y => y.AuthorId).IsRequired()", config);
    }

    [Fact]
    public void RequiredOneToOne_EmitsIsRequiredAndConfiguredDeleteBehavior()
    {
        var doc = Document(new PdcRelationship
        {
            Type = "one-to-one",
            Target = "Profile",
            Navigation = "Profile",
            InverseNavigation = "Author",
            ForeignKey = { "AuthorId" },
            Required = true,
            DeleteBehavior = "Restrict",
        });

        var config = Configuration(doc, "Author");

        Assert.Contains(
            "builder.HasOne(x => x.Profile).WithOne(y => y.Author).HasForeignKey<Profile>(y => y.AuthorId).IsRequired().OnDelete(DeleteBehavior.Restrict);",
            config);
    }

    [Fact]
    public void OptionalOneToOne_HonorsConfiguredDeleteBehavior()
    {
        var doc = Document(new PdcRelationship
        {
            Type = "one-to-one",
            Target = "Profile",
            Navigation = "Profile",
            InverseNavigation = "Author",
            ForeignKey = { "AuthorId" },
            Required = false,
            DeleteBehavior = "NoAction",
        }, foreignKeyRequired: false);

        var config = Configuration(doc, "Author");

        Assert.Contains(
            "builder.HasOne(x => x.Profile).WithOne(y => y.Author).HasForeignKey<Profile>(y => y.AuthorId).OnDelete(DeleteBehavior.NoAction);",
            config);
        Assert.DoesNotContain("DeleteBehavior.SetNull", config);
        Assert.DoesNotContain(".IsRequired().OnDelete", config);
    }

    [Fact]
    public void ColumnName_DefaultsToPdcName()
    {
        var doc = Document(
            new PdcRelationship
            {
                Type = "one-to-many",
                Target = "Book",
                Navigation = "Books",
                InverseNavigation = "Author",
                ForeignKey = { "AuthorId" },
            },
            extraBookProperty: new PdcProperty { Name = "sku_code", Type = "string", Required = true });

        var result = new EfCoreGenerator(doc).Generate();
        var config = Assert.Single(result.Files, f => f.Name == "BookConfiguration.cs").Content;
        var book = Assert.Single(result.Files, f => f.Name == "Book.cs").Content;

        Assert.Contains("public string SkuCode { get; set; } = null!;", book);
        Assert.Contains("builder.Property(x => x.SkuCode).IsRequired().HasColumnName(\"sku_code\");", config);
        Assert.Contains("builder.Property(x => x.AuthorId).IsRequired().HasColumnName(\"AuthorId\");", config);
    }

    [Fact]
    public void ColumnName_ExplicitColumnWins()
    {
        var doc = Document(
            new PdcRelationship
            {
                Type = "one-to-many",
                Target = "Book",
                Navigation = "Books",
                InverseNavigation = "Author",
                ForeignKey = { "AuthorId" },
            },
            extraBookProperty: new PdcProperty { Name = "SkuCode", Type = "string", Required = true, Column = "sku" });

        var config = Configuration(doc, "Book");

        Assert.Contains("builder.Property(x => x.SkuCode).IsRequired().HasColumnName(\"sku\");", config);
        Assert.DoesNotContain("HasColumnName(\"SkuCode\")", config);
    }

    private static PdcDocument Document(
        PdcRelationship relationship,
        bool foreignKeyRequired = true,
        PdcProperty? extraBookProperty = null)
    {
        var book = new PdcEntity
        {
            Name = relationship.Target,
            Properties =
            {
                new PdcProperty { Name = "Id", Type = "guid", Required = true },
                new PdcProperty { Name = "AuthorId", Type = "guid", Required = foreignKeyRequired },
            },
            PrimaryKey = { "Id" },
        };

        if (extraBookProperty is not null)
            book.Properties.Add(extraBookProperty);

        return new PdcDocument
        {
            Namespace = "Demo.Domain",
            Entities =
            {
                new PdcEntity
                {
                    Name = "Author",
                    Properties = { new PdcProperty { Name = "Id", Type = "guid", Required = true } },
                    PrimaryKey = { "Id" },
                    Relationships = { relationship },
                },
                book,
            },
        };
    }

    private static string Configuration(PdcDocument doc, string entityName)
        => Assert.Single(
            new EfCoreGenerator(doc).Generate().Files,
            f => f.Name == $"{entityName}Configuration.cs").Content;
}
