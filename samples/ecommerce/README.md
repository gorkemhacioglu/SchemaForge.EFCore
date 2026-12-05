# SchemaForge.EFCore — e-commerce sample

This sample shows a small e-commerce domain defined as a
[PDC (Persistence Data Contract)](../../docs/pdc-schema.md) in [`pdc.json`](pdc.json)
and the EF Core Code First model generated from it under
[`generated/`](generated).

`Shop.Domain.csproj` multi-targets **.NET 10** and **.NET 11**, pinning
**EF Core 10.0.15** (the current LTS line) and **EF Core 11.0.0**
respectively, plus `Microsoft.EntityFrameworkCore.Design` so the generated
context can be used with `dotnet ef`. Generated code also supports EF Core 8.0
and later; see the
[compatibility section](../../README.md#ef-core-compatibility) for the full
contract.

## Regenerate

From the repository root:

```bash
dotnet run --project src/SchemaForge.EFCore.Cli -- \
  generate --input samples/ecommerce/pdc.json --output samples/ecommerce/generated \
  --design-time-factory --force
```

Or with the installed tool:

```bash
schemaforge-efcore generate --input samples/ecommerce/pdc.json \
  --output samples/ecommerce/generated --design-time-factory --force
```

`--design-time-factory` emits `ShopDbContextFactory`, which `dotnet ef` uses to
create the context. Its provider is configured by
[`ShopDbContext.DesignTime.cs`](ShopDbContext.DesignTime.cs), a hand-written
partial class implementing the generated `OnConfiguringPartial` hook. The
connection string comes from `SHOP_CONNECTION_STRING` and falls back to
LocalDB.

## Verify the generated code compiles

```bash
dotnet build samples/ecommerce/Shop.Domain.csproj
```

The project builds twice: once for .NET 10 / EF Core 10 and once for .NET 11 /
EF Core 11.

## Drift check

The generated files stay in source control so they remain browsable as a
reference and can be compiled by `Shop.Domain.csproj`; the sample is not
generated as part of the sample build. To keep the checked-in copy from
silently drifting away from the generator, the test suite regenerates
`samples/ecommerce/pdc.json` into a temporary directory with the options above
and compares every file with `generated/`
([`SampleDriftTests.cs`](../../tests/SchemaForge.EFCore.Tests/SampleDriftTests.cs)).
`dotnet test` (and therefore CI) fails when the CLI output and the checked-in
sample differ. After changing the generator, regenerate the sample and commit
the LF output.

## Try the design-time tools

```bash
dotnet ef dbcontext info --project samples/ecommerce/Shop.Domain.csproj
dotnet ef migrations add InitialCreate --project samples/ecommerce/Shop.Domain.csproj
```

Both commands work without a running database; `dbcontext info` reports the
SQL Server provider and model, and `migrations add` writes the migration under
`samples/ecommerce/Migrations`.
