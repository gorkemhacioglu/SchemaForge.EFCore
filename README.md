# SchemaForge.EFCore

Generate **EF Core Code First** models and configurations from a declarative
**PDC (Persistence Data Contract)** definition. SchemaForge.EFCore turns a plain
JSON description of your entities, keys, indexes, and relationships into
ready-to-use C# entity classes, a `DbContext`, and fluent
`IEntityTypeConfiguration<T>` classes — no hand-written boilerplate.

It uses [NSwag](https://github.com/RicoSuter/NSwag) to also read
**OpenAPI 3.0 / Swagger 2.0** schemas as a starting point, so you can generate a
persistence model straight from an API contract.

## Why

Writing EF Core Code First models by hand is repetitive and error-prone: the
entity, the `DbSet`, the key/index/relationship configuration, the column
mappings. SchemaForge.EFCore makes the schema the single source of truth and
generates the rest.

## Install (early preview)

> **Early preview:** `0.1.0-preview.1` is **not published to NuGet.org yet**, so
> `dotnet tool install SchemaForge.EFCore.Cli` cannot work for a regular
> consumer. Build the packages from this checkout and install them from the
> local `artifacts` folder until the release and naming decision is finalized.

Pack and install the CLI:

```bash
dotnet pack src/SchemaForge.EFCore.Cli/SchemaForge.EFCore.Cli.csproj -c Release -o artifacts
dotnet tool install --global --add-source ./artifacts SchemaForge.EFCore.Cli --version 0.1.0-preview.1
```

Pack the library and reference it from a consumer project:

```bash
dotnet pack src/SchemaForge.EFCore/SchemaForge.EFCore.csproj -c Release -o artifacts
```

```xml
<!-- In the consumer project: -->
<PackageReference Include="SchemaForge.EFCore" Version="0.1.0-preview.1" />
```

```bash
# Restore from the local package folder plus NuGet.org for dependencies.
dotnet restore --source ./artifacts --source https://api.nuget.org/v3/index.json
```

Once the preview is published, the equivalent public install command is:

```bash
dotnet tool install --global SchemaForge.EFCore.Cli --version 0.1.0-preview.1
```

## Quick start

```bash
schemaforge-efcore generate --input pdc.json --output ./Models --namespace MyApp.Domain
```

Input (`pdc.json`):

```json
{
  "namespace": "MyApp.Domain",
  "dbContextName": "ShopDbContext",
  "entities": [
    {
      "name": "Product",
      "table": "products",
      "properties": [
        { "name": "Id", "type": "guid", "required": true },
        { "name": "Sku", "type": "string", "required": true, "maxLength": 40 },
        { "name": "Price", "type": "decimal", "required": true, "precision": 18, "scale": 2 }
      ],
      "primaryKey": ["Id"],
      "indexes": [{ "name": "IX_products_sku", "properties": ["Sku"], "unique": true }]
    }
  ]
}
```

Output: `Product.cs`, `ProductConfiguration.cs`, and `ShopDbContext.cs`.

## Programmatic use

Reference the `SchemaForge.EFCore` package (see
[Install (early preview)](#install-early-preview) for the local package path)
and call the `SchemaForgeGenerator` facade:

```csharp
using SchemaForge.EFCore;

var json = File.ReadAllText("pdc.json");
var result = SchemaForgeGenerator.Generate(json);

foreach (var file in result.Files)
    Console.WriteLine(file.Name);

result.WriteTo("./Models");
```

Use `await SchemaForgeGenerator.GenerateFromPdcFileAsync("pdc.json")` when the
PDC already lives on disk.

## Features

- Entities, scalar properties, primary keys (including composite), unique and
  non-unique indexes.
- `one-to-many`, `one-to-one`, and `many-to-many` relationships with foreign-key
  and delete-behavior configuration.
- Type mapping: `string`, `int`, `long`, `short`, `guid`, `bool`, `decimal`,
  `double`, `float`, `dateTime`, `dateTimeOffset`, `byte[]`, `enum`.
- Enum definitions: declare `enums` and get a C# `enum` plus strongly-typed
  enum properties.
- Fluent API configuration classes (`IEntityTypeConfiguration<T>`), wired
  automatically into `OnModelCreating`.
- Optional data-annotation output (`[Key]`, `[Required]`, `[MaxLength]`,
  `[Column]`, `[Precision]`, `[Index]`, `[PrimaryKey]`) alongside the fluent
  configuration.
- Design-time support: an optional `IDesignTimeDbContextFactory<T>` for
  `dotnet ef` migrations, plus `OnConfiguringPartial` and
  `OnModelCreatingPartial` hooks for user customization of the generated
  context.
- OpenAPI/Swagger import (via NSwag) to bootstrap a PDC from an API contract,
  deriving primary keys (`x-key` or a conventional `Id`), unique indexes
  (`x-unique`), and one-to-many relationships from arrays of `$ref`.

## EF Core compatibility

Generated code is C# source; SchemaForge.EFCore itself does **not** ship an EF
Core package reference. The project that compiles the generated files must add
EF Core:

| Requirement | Details |
| ----------- | ------- |
| Package target frameworks | **`net8.0`, `net10.0`, and `net11.0`.** The library and CLI ship one asset per runtime line, and the test suite runs on each. |
| EF Core version | Generated code is supported on **EF Core 8.0 or later**. It is validated against EF Core 8.0.11 (minimum), EF Core 10.0.15 (current LTS), and EF Core 11.0.0 (current STS). New projects should target .NET 10 with EF Core 10 (LTS) or .NET 11 with EF Core 11; EF Core 8 reached end of support in November 2026. |
| Relational provider | A **relational** provider is required, e.g. `Microsoft.EntityFrameworkCore.SqlServer`, `Npgsql.EntityFrameworkCore.PostgreSQL`, or `Microsoft.EntityFrameworkCore.Sqlite`. Provider packages bring in `Microsoft.EntityFrameworkCore.Relational`, which provides the APIs generated code uses (`ToTable`, `HasDatabaseName`, `HasDefaultValue`, `HasPrecision`). The in-memory provider is not relational and cannot build migrations. |
| Data annotations | `[Precision]` (emitted with `--annotations`) requires **EF Core 7.0 or later**. |
| Design-time tools | `dotnet ef` migrations additionally require `Microsoft.EntityFrameworkCore.Design` in the consuming project (usually `PrivateAssets="all"`). |

Generated code uses file-scoped namespaces and nullable reference types, so the
consuming project needs C# 10+ and a compatible target framework (`.NET 8` for
EF Core 8, `.NET 10` for EF Core 10, `.NET 11` for EF Core 11).

## Migrations and design-time support

`dotnet ef` needs to construct the context without an application host. Generate
a design-time factory and implement the configuration hook:

1. Emit the factory:

   ```bash
   schemaforge-efcore generate --input pdc.json --output ./Models \
     --namespace MyApp.Domain --design-time-factory
   ```

   Or set `GenerateDesignTimeFactory = true` on `EfCoreGeneratorOptions`.

2. Add the EF Core design package to the project that compiles the generated
   code:

   ```xml
   <PackageReference Include="Microsoft.EntityFrameworkCore.Design" Version="10.0.15">
     <PrivateAssets>all</PrivateAssets>
     <IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>
   </PackageReference>
   ```

3. Configure the provider for design time by implementing the generated
   `OnConfiguringPartial` hook in a hand-written partial-class file:

   ```csharp
   using Microsoft.EntityFrameworkCore;

   namespace MyApp.Domain;

   public partial class ShopDbContext
   {
       partial void OnConfiguringPartial(DbContextOptionsBuilder optionsBuilder)
       {
           if (optionsBuilder.IsConfigured)
               return;

           optionsBuilder.UseSqlServer(
               Environment.GetEnvironmentVariable("SHOP_CONNECTION_STRING")
               ?? "Server=(localdb)\\mssqllocaldb;Database=Shop;Trusted_Connection=True");
       }
   }
   ```

   The same hook also makes the parameterless constructor usable at runtime.
   When the context is created through `DbContextOptions` (for example by
   `AddDbContext`), `optionsBuilder.IsConfigured` is `true`, so skip your
   configuration in that case.

4. Run the tools:

   ```bash
   dotnet ef dbcontext info --project ./Models
   dotnet ef migrations add InitialCreate --project ./Models
   ```

`OnModelCreatingPartial(ModelBuilder)` is emitted unconditionally and is called
at the end of `OnModelCreating`, after all generated configuration classes have
been applied. Implement it to add indexes, converters, or owned types without
editing generated files. Both hooks are declared in the generated context and
implemented in a separate file, so regeneration never overwrites them.

## Repository layout

- `src/SchemaForge.EFCore` — the generator library (NuGet package).
- `src/SchemaForge.EFCore.Cli` — `schemaforge-efcore` dotnet tool.
- `samples/ecommerce` — example PDC + generated output + a buildable project.
- `tests/SchemaForge.EFCore.Tests` — unit tests.

## Status

Early preview (`0.1.0-preview.1`). See [CHANGELOG.md](CHANGELOG.md) for release
notes, [docs/](docs) for the PDC format, and the project plan for the roadmap.

## License

[MIT](LICENSE)
