# Changelog

All notable changes to SchemaForge.EFCore are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).
As an early-stage project, breaking changes may still occur between minor
releases until 1.0.

## [Unreleased]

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
