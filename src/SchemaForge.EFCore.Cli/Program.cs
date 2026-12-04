using SchemaForge.EFCore;
using SchemaForge.EFCore.Generation;
using SchemaForge.EFCore.Import;
using SchemaForge.EFCore.Model;

namespace SchemaForge.EFCore.Cli;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "--help" or "-h")
        {
            PrintHelp();
            return 0;
        }

        if (args[0] is "--version" or "-v")
        {
            Console.WriteLine(typeof(SchemaForge).Assembly.GetName().Version?.ToString() ?? "0.0.0");
            return 0;
        }

        if (args[0] != "generate")
        {
            Console.Error.WriteLine($"Unknown command: {args[0]}");
            PrintHelp();
            return 2;
        }

        return await GenerateAsync(args[1..]).ConfigureAwait(false);
    }

    private static async Task<int> GenerateAsync(string[] args)
    {
        string? input = null;
        string? output = null;
        string? @namespace = null;
        string? dbContext = null;
        var openApi = false;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--input" or "-i":
                    if (++i >= args.Length) { Console.Error.WriteLine("Option --input requires a value."); return 2; }
                    input = args[i];
                    break;
                case "--output" or "-o":
                    if (++i >= args.Length) { Console.Error.WriteLine("Option --output requires a value."); return 2; }
                    output = args[i];
                    break;
                case "--namespace" or "-n":
                    if (++i >= args.Length) { Console.Error.WriteLine("Option --namespace requires a value."); return 2; }
                    @namespace = args[i];
                    break;
                case "--dbcontext" or "-d":
                    if (++i >= args.Length) { Console.Error.WriteLine("Option --dbcontext requires a value."); return 2; }
                    dbContext = args[i];
                    break;
                case "--openapi":
                    openApi = true;
                    break;
                default:
                    Console.Error.WriteLine($"Unknown option: {args[i]}");
                    return 2;
            }
        }

        if (string.IsNullOrWhiteSpace(input))
        {
            Console.Error.WriteLine("Missing required --input <path>.");
            return 2;
        }

        if (!File.Exists(input))
        {
            Console.Error.WriteLine($"Input file not found: {input}");
            return 2;
        }

        PdcDocument document;
        try
        {
            if (openApi)
            {
                var json = await File.ReadAllTextAsync(input).ConfigureAwait(false);
                document = await OpenApiImporter.ImportAsync(json, @namespace ?? "Generated").ConfigureAwait(false);
            }
            else
            {
                await using var stream = File.OpenRead(input);
                document = await PdcParser.ParseAsync(stream).ConfigureAwait(false);
            }
        }
        catch (PdcFormatException ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }

        if (!string.IsNullOrWhiteSpace(@namespace))
            document.Namespace = @namespace;
        if (!string.IsNullOrWhiteSpace(dbContext))
            document.DbContextName = dbContext;

        GenerationResult result;
        try
        {
            result = SchemaForge.Generate(document, new EfCoreGeneratorOptions());
        }
        catch (PdcFormatException ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }

        var outputDirectory = string.IsNullOrWhiteSpace(output) ? Directory.GetCurrentDirectory() : output!;
        result.WriteTo(outputDirectory);

        Console.WriteLine($"Generated {result.Files.Count} file(s) in {Path.GetFullPath(outputDirectory)}:");
        foreach (var file in result.Files)
            Console.WriteLine($"  - {file.Name}");

        return 0;
    }

    private static void PrintHelp()
    {
        Console.WriteLine(
            """
            SchemaForge.EFCore — generate EF Core Code First models from PDC definitions.

            Usage:
              schemaforge-efcore generate --input <pdc.json> [options]

            Options:
              -i, --input <path>     Path to a PDC definition (JSON). Required.
              --openapi              Treat the input as an OpenAPI/Swagger document.
              -o, --output <dir>     Output directory (default: current directory).
              -n, --namespace <ns>   C# namespace override.
              -d, --dbcontext <name> DbContext class name override.
              -v, --version          Print version.
              -h, --help             Print this help.
            """);
    }
}
