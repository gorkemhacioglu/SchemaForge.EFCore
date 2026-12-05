# Changelog

All notable changes to SchemaForge.EFCore are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).
As an early-stage project, breaking changes may still occur between minor
releases until 1.0.

## [Unreleased]

## [0.2.0] - 2026-12-05

Adds Bitol ODCS data-contract import.

### Added

- ODCS (Bitol Open Data Contract Standard) import for v3.0.x, v3.1.x, and
  v3.2.x. `OdcsImporter` maps `schema` tables and views to entities, properties
  to typed columns, `primaryKey`/`primaryKeyPosition` to ordered keys,
  `required`/`unique` metadata, and scalar or composite `foreignKey`
  relationships. Non-schema sections are ignored, and unsupported nested
  objects or arrays of objects are rejected with a clear error. Later ODCS
  versions (v3.3+, v4) are rejected explicitly. See
  [docs/odcs-import.md](docs/odcs-import.md).
- ODCS v3.2 logical types: `map` is imported as a JSON-text `string` column and
  `vector` as a scalar array (`float[]` by default, selected by
  `logicalTypeOptions.elementType`). Property-level `enum` metadata is accepted
  and the property keeps its scalar storage type.
- CLI `--odcs` input (local YAML file or HTTP(S) URL), mutually exclusive with
  `--openapi`, reusing the importer -> PDC -> generator pipeline.

### Fixed

- ODCS foreign keys are now validated and normalized against the principal
  primary key, fixing EF Core models that failed to build: composite foreign
  keys are reordered to `primaryKeyPosition` order, redundant property-level
  relationships that restate part of a composite key are folded into it, and
  foreign keys that target a non-key column, part of a composite key, or a
  type-mismatched column are rejected with a clear error instead of producing
  an invalid model (GOR-56).
- Added EF Core model-validation tests that materialize `DbContext.Model` for
  the fixtures and the upstream v3.1.0/v3.2.0 examples, so this class of
  invalid-model regression fails the suite instead of only compiling C#.
- Fully qualified ODCS relationship references now resolve the final segment
  against the target property's `name` when it matches no declared `id`. The
  upstream `relationships.odcs.yaml` references properties by name, and those
  foreign keys were previously dropped without a diagnostic (GOR-56).
- ODCS v3.2 `vector` element types are read from `logicalTypeOptions`, where
  the specification defines them, instead of a property-level `vector` block.
  The upstream vector example now maps `int8` to `short[]`, `float64` to
  `double[]`, and `binary` to `byte[]` instead of importing them all as
  `float[]` (GOR-56).
- ODCS `array` properties without `items` are now accepted and imported as
  `string[]` instead of aborting the contract. `items` is optional in the ODCS
  JSON Schema, and the upstream all-data-types example relies on this (GOR-56).

## [0.1.0] - 2026-12-05

First stable release, published to NuGet.org as `0.1.0`.

### Added

- .NET 10 and .NET 11 support. The library and CLI now multi-target
  `net8.0;net10.0;net11.0`, so .NET 10 and .NET 11 consumers resolve a package
  asset built for their runtime instead of the `net8.0` asset.
- Compatibility test matrix: the suite multi-targets `net8.0`, `net10.0`, and
  `net11.0`, running against EF Core 8.0.11, 10.0.15, and 11.0.0 respectively.

### Changed

- SDK pin moved to `11.0.100` in `global.json`; CI and release workflows install
  the 11.0.x SDK alongside the 8.0.x and 10.0.x runtimes.
- The e-commerce sample multi-targets `net10.0;net11.0` (EF Core 10.0.15 and
  11.0.0).

### Fixed

- OpenAPI import now marks a property selected as the primary key (`x-key`, the
  conventional `Id`/`<Entity>Id` names, or a synthesized key) as required, so
  inferred keys generate non-nullable C# types even when the schema omits them
  from `required` (GOR-48).

### Packaging and release

- Version promoted from `0.1.0-preview.1` to the first stable release,
  `0.1.0`.
- Added [docs/releasing.md](docs/releasing.md), the tag-driven release runbook
  covering the version bump, changelog, tag, publish, and verification steps.
- README install instructions now install from NuGet.org instead of a local
  `artifacts` folder.

## [0.1.0-preview.1] - 2026-12-05

First early-preview release, published to NuGet.org.

### Added

- PDC (Persistence Data Contract) to EF Core Code First generation: entities,
  scalar properties, composite primary keys, unique and non-unique indexes, a
  `DbContext`, and fluent `IEntityTypeConfiguration<T>` classes.
- `one-to-many`, `one-to-one`, and `many-to-many` relationships with foreign
  keys, column names, and delete-behavior configuration.
- OpenAPI 3.0 / Swagger 2.0 import through NSwag, including inline, file, and
  URL input plus key, index, and relationship inference.
- C# enum generation for PDC `enums`.
- Optional data-annotation output (`[Key]`, `[Required]`, `[MaxLength]`,
  `[Column]`, `[Precision]`, `[Index]`, `[PrimaryKey]`).
- Design-time support: optional `IDesignTimeDbContextFactory<T>` plus
  `OnConfiguringPartial` and `OnModelCreatingPartial` hooks for `dotnet ef`.
- CLI parity with the library: `generate`, OpenAPI input, namespace overrides,
  `--annotations`, `--design-time-factory`, `--force`, `--clean`, and
  `--dry-run`.
- PDC validation with clear `PdcFormatException` messages and deterministic CLI
  exit codes.

### Packaging and release

- Both packages now ship the README, icon, LICENSE, description, and tags.
- Version is `0.1.0-preview.1` (prerelease, matching the README's early-preview
  status).
- SourceLink metadata, portable symbols (`snupkg`), and NuGet package
  validation are enabled.
- Release workflow hardened: tag/version consistency check, build and publish
  jobs, package artifact upload, a protected `production` environment,
  provenance attestation, optional NuGet package signing, GitHub release
  creation, and no `--skip-duplicate` (version collisions now fail loudly).

### Fixed

- Removed the dead `RepositoryUrl` (the previous value returned 404). It will be
  set once the GitHub org/repo is decided.
- CLI package no longer warns about a missing readme.
