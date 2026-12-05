# Changelog

All notable changes to SchemaForge.EFCore are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).
As an early preview, breaking changes may still occur between prereleases.

## [Unreleased]

## [0.1.0-preview.1] - 2026-12-05

First early-preview release. The packages are not published to NuGet.org yet;
build them from this repository and install from the local `artifacts` folder
(see the README).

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
  jobs, package artifact upload, a protected `nuget-release` environment,
  provenance attestation, optional NuGet package signing, GitHub release
  creation, and no `--skip-duplicate` (version collisions now fail loudly).

### Fixed

- Removed the dead `RepositoryUrl` (the previous value returned 404). It will be
  set once the GitHub org/repo is decided.
- CLI package no longer warns about a missing readme.
