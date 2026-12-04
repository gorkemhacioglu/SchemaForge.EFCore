# SchemaForge.EFCore — e-commerce sample

This sample shows a small e-commerce domain defined as a
[PDC (Persistence Data Contract)](../../docs/pdc-schema.md) in [`pdc.json`](pdc.json)
and the EF Core Code First model generated from it under
[`generated/`](generated).

## Regenerate

From the repository root:

```bash
dotnet run --project src/SchemaForge.EFCore.Cli -- \
  generate --input samples/ecommerce/pdc.json --output samples/ecommerce/generated
```

Or with the installed tool:

```bash
schemaforge-efcore generate --input samples/ecommerce/pdc.json --output samples/ecommerce/generated
```

## Verify the generated code compiles

```bash
dotnet build samples/ecommerce/Shop.Domain.csproj
```

`Shop.Domain.csproj` references EF Core (SQL Server provider) and compiles the
generated files, proving the output is valid C#.
