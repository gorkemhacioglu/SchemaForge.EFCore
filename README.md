# SchemaForge.EFCore

Generate **EF Core Code First** models and configurations from a declarative
**PDC (Persistence Data Contract)** definition. SchemaForge.EFCore turns a plain
JSON description of your entities, keys, indexes, and relationships into
ready-to-use C# entity classes, a `DbContext`, and fluent
`IEntityTypeConfiguration<T>` classes — no hand-written boilerplate.

It uses [NSwag](https://github.com/RicoSuter/NSwag) to also read
**OpenAPI 3.0 / Swagger 2.0** schemas as a starting point, so you can generate a
persistence model straight from an API contract. It can also import
[Bitol **ODCS**](https://bitol-io.github.io/open-data-contract-standard/)
v3.0–v3.2 data contracts, so an existing YAML data contract can drive the
model directly.

## Why

Writing EF Core Code First models by hand is repetitive and error-prone: the
entity, the `DbSet`, the key/index/relationship configuration, the column
mappings. SchemaForge.EFCore makes the schema the single source of truth and
generates the rest.

## Install

SchemaForge.EFCore `0.2.0` is the current stable release and is published to
NuGet.org.

Install the CLI as a global dotnet tool:

```bash
dotnet tool install --global SchemaForge.EFCore.Cli --version 0.2.0
```

Add the library to a consumer project:

```bash
dotnet add package SchemaForge.EFCore --version 0.2.0
```

Or reference it directly:

```xml
<PackageReference Include="SchemaForge.EFCore" Version="0.2.0" />
```

To build the packages from source instead, run `dotnet pack` and install from
the local `artifacts` folder:

```bash
dotnet pack src/SchemaForge.EFCore.Cli/SchemaForge.EFCore.Cli.csproj -c Release -o artifacts
dotnet tool install --global --add-source ./artifacts SchemaForge.EFCore.Cli --version 0.2.0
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

## Input formats

`generate --input` accepts three kinds of input. PDC is the default; the other
two are opt-in and may be read from a local file or an HTTP(S) URL.

| Input | Flag | Notes |
| ----- | ---- | ----- |
| PDC JSON | (default) | The native format described in [docs/pdc-schema.md](docs/pdc-schema.md). The generated output is deterministic for a given PDC. |
| OpenAPI 3.0 / Swagger 2.0 | `--openapi` | JSON or YAML. Object schemas become entities; keys, unique indexes, and relationships are inferred. |
| ODCS v3.0–v3.2 | `--odcs` | Bitol Open Data Contract Standard YAML. The `schema` section is mapped to PDC, including v3.2 `map`/`vector`; see [docs/odcs-import.md](docs/odcs-import.md). |

```bash
schemaforge-efcore generate --input openapi.yaml --openapi --output ./Models
schemaforge-efcore generate --input orders.odcs.yaml --odcs --output ./Models
```

`--openapi` and `--odcs` are mutually exclusive.

## Programmatic use

Reference the `SchemaForge.EFCore` package (see [Install](#install)) and call the
`SchemaForgeGenerator` facade:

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
- ODCS (Bitol Open Data Contract Standard) v3.0–v3.2 import (`--odcs`): tables
  and views, typed columns, ordered primary keys, `required`/`unique` metadata,
  and scalar or composite foreign keys. Foreign keys are validated and
  normalized against the principal primary key so the emitted EF Core model is
  valid. v3.2 `map`, `vector`, and `enum` metadata are accepted. See
  [docs/odcs-import.md](docs/odcs-import.md) for the mapping and limitations.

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

Stable (`0.2.0`). See [CHANGELOG.md](CHANGELOG.md) for release notes,
[docs/](docs) for the PDC format and ODCS import, and
[docs/releasing.md](docs/releasing.md) for the release process.

## Releasing

Releases are tag-driven. The pushed tag must be `v` plus the exact `<Version>`
in `Directory.Build.props`; the `Release` workflow then builds, tests, packs,
and publishes both packages to NuGet.org through NuGet Trusted Publishing. See
[docs/releasing.md](docs/releasing.md) for the full runbook.

## License

[MIT](LICENSE)
