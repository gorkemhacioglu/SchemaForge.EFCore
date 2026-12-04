using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace SchemaForge.EFCore.Tests;

public class SchemaForgeGeneratorCompileTests
{
    // Consumer-style code: this is compiled on its own, the way an external project would,
    // so a type named `SchemaForge` in namespace `SchemaForge.EFCore` would shadow the root
    // namespace and produce CS0234 on `SchemaForge.Generate(...)`.
    private const string ConsumerCode = """
        using SchemaForge.EFCore;

        namespace ConsumerApp;

        public static class SchemaForgeUsage
        {
            public static int Generate(string json)
                => SchemaForgeGenerator.Generate(json).Files.Count;
        }
        """;

    [Fact]
    public void ConsumerUsingDirective_CanCallSchemaForgeGenerator_WithoutCs0234()
    {
        var referencePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string trustedAssemblies)
        {
            foreach (var path in trustedAssemblies.Split(Path.PathSeparator))
                referencePaths.Add(path);
        }
        else
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (!assembly.IsDynamic && !string.IsNullOrEmpty(assembly.Location))
                    referencePaths.Add(assembly.Location);
            }
        }

        referencePaths.Add(typeof(object).Assembly.Location);

        // The reference set must include the library under test even when the test host does
        // not expose project references through TPA.
        referencePaths.Add(typeof(SchemaForgeGenerator).Assembly.Location);

        var references = referencePaths
            .Select(path => MetadataReference.CreateFromFile(path))
            .ToList();

        var compilation = CSharpCompilation.Create(
            assemblyName: "ConsumerApp",
            syntaxTrees: new[] { CSharpSyntaxTree.ParseText(ConsumerCode, new CSharpParseOptions(LanguageVersion.Latest)) },
            references: references,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var diagnostics = compilation.GetDiagnostics();

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == "CS0234");
        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }
}
