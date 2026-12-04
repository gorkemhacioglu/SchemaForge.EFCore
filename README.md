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

## Quick start

```bash
dotnet tool install --global SchemaForge.EFCore.Cli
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
- OpenAPI/Swagger import (via NSwag) to bootstrap a PDC from an API contract,
  deriving primary keys (`x-key` or a conventional `Id`), unique indexes
  (`x-unique`), and one-to-many relationships from arrays of `$ref`.

## Repository layout

- `src/SchemaForge.EFCore` — the generator library (NuGet package).
- `src/SchemaForge.EFCore.Cli` — `schemaforge-efcore` dotnet tool.
- `samples/ecommerce` — example PDC + generated output + a buildable project.
- `tests/SchemaForge.EFCore.Tests` — unit tests.

## Status

Early preview. See [docs/](docs) and the project plan for the roadmap.

## License

[MIT](LICENSE)
