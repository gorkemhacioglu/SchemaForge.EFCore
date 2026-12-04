using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.EntityFrameworkCore;
using SchemaForge.EFCore.Generation;
using SchemaForge.EFCore.Model;
using Xunit;

namespace SchemaForge.EFCore.Tests;

public class ManyToManyGenerationTests
{
    private static PdcDocument ManyToManyDocument(string? joinTable = null, string deleteBehavior = "Cascade")
    {
        var post = new PdcEntity
        {
            Name = "Post",
            Properties = { new PdcProperty { Name = "Id", Type = "guid", Required = true } },
            PrimaryKey = { "Id" },
        };
        var tag = new PdcEntity
        {
            Name = "Tag",
            Properties = { new PdcProperty { Name = "Id", Type = "guid", Required = true } },
            PrimaryKey = { "Id" },
        };
        post.Relationships.Add(new PdcRelationship
        {
            Type = "many-to-many",
            Target = "Tag",
            JoinTable = joinTable,
            DeleteBehavior = deleteBehavior,
        });

        return new PdcDocument
        {
            Namespace = "Demo.Domain",
            DbContextName = "DemoDbContext",
            Entities = { post, tag },
        };
    }

    [Fact]
    public void Generate_ManyToMany_DefaultInverseNavigationMatchesGeneratedCollection()
    {
        var result = new EfCoreGenerator(ManyToManyDocument()).Generate();

        var post = Assert.Single(result.Files, f => f.Name == "Post.cs");
        var tag = Assert.Single(result.Files, f => f.Name == "Tag.cs");
        var postConfig = Assert.Single(result.Files, f => f.Name == "PostConfiguration.cs");

        Assert.Contains("public ICollection<Tag> Tags { get; set; } = new List<Tag>();", post.Content);
        Assert.Contains("public ICollection<Post> Posts { get; set; } = new List<Post>();", tag.Content);
        Assert.Contains("builder.HasMany(x => x.Tags).WithMany(y => y.Posts)", postConfig.Content);
        Assert.DoesNotContain("WithMany(y => y.Post)", postConfig.Content);
    }

    [Fact]
    public void Generate_ManyToMany_AppliesJoinTableAndDeleteBehavior()
    {
        var result = new EfCoreGenerator(ManyToManyDocument("post_tags", "Restrict")).Generate();
        var postConfig = Assert.Single(result.Files, f => f.Name == "PostConfiguration.cs");

        Assert.Contains(".UsingEntity<Dictionary<string, object>>(\"post_tags\"", postConfig.Content);
        Assert.Equal(
            2,
            Regex.Matches(postConfig.Content, @"OnDelete\(DeleteBehavior\.Restrict\)").Count);
    }

    [Fact]
    public void Generate_ManyToMany_DefaultsJoinEntityNameWhenJoinTableIsMissing()
    {
        var result = new EfCoreGenerator(ManyToManyDocument()).Generate();
        var postConfig = Assert.Single(result.Files, f => f.Name == "PostConfiguration.cs");

        // EF Core's convention names the implicit join entity after the two entity types.
        Assert.Contains(".UsingEntity<Dictionary<string, object>>(\"PostTag\"", postConfig.Content);
        Assert.Equal(
            2,
            Regex.Matches(postConfig.Content, @"OnDelete\(DeleteBehavior\.Cascade\)").Count);
    }

    [Fact]
    public void Generate_ManyToMany_OutputCompiles()
    {
        var result = new EfCoreGenerator(ManyToManyDocument("post_tags", "Restrict")).Generate();

        var syntaxTrees = result.Files
            .Select(file => CSharpSyntaxTree.ParseText(
                file.Content,
                new CSharpParseOptions(LanguageVersion.Latest)))
            .ToList();

        var compilation = CSharpCompilation.Create(
            assemblyName: "GeneratedManyToMany",
            syntaxTrees: syntaxTrees,
            references: CompilationReferences(),
            options: new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));

        var errors = compilation.GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToList();

        Assert.True(
            errors.Count == 0,
            "Generated many-to-many output did not compile:" + Environment.NewLine +
            string.Join(Environment.NewLine, errors));
    }

    private static List<MetadataReference> CompilationReferences()
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // The test host exposes the framework and package references through TPA. Add the EF
        // Core assemblies explicitly so the test also works when TPA is unavailable.
        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string trustedAssemblies)
        {
            foreach (var path in trustedAssemblies.Split(Path.PathSeparator))
                paths.Add(path);
        }

        paths.Add(typeof(object).Assembly.Location);
        paths.Add(typeof(DbContext).Assembly.Location);
        paths.Add(typeof(RelationalEntityTypeBuilderExtensions).Assembly.Location);

        return paths
            .Where(path => !string.IsNullOrEmpty(path))
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToList();
    }
}
