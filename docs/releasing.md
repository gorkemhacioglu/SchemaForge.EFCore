# Release process

SchemaForge.EFCore uses **tag-driven releases**. Pushing a tag runs the
[`Release`](../.github/workflows/release.yml) workflow, which builds and tests
the solution, packs both NuGet packages, publishes them to NuGet.org, and
creates a GitHub release.

The tag and the package version must match exactly:

- The version lives in [`Directory.Build.props`](../Directory.Build.props) as
  `<Version>`.
- The tag is `v` + that version, for example `v0.1.0` for `<Version>0.1.0</Version>`.
- The `build` job reads `PackageVersion` from
  `src/SchemaForge.EFCore/SchemaForge.EFCore.csproj` and fails before any
  publish step when the tag does not match.

> **Never push a tag to "fix" a mismatch.** Change `<Version>` to the intended
> release number, commit it, and tag that commit. A tag such as `v0.1.1` left
> behind while the project still says `0.1.0-preview.1` is what caused the
> original release failure (GOR-55): the workflow correctly refused to publish
> a package whose version did not match its tag.

## One-time repository setup

These settings are required for publishing. They are already configured for this
repository; keep them in sync when the repository or workflow is renamed.

- **NuGet Trusted Publishing policy** on nuget.org (no API key is stored):
  - Publisher: GitHub Actions
  - Repository owner: `gorkemhacioglu`
  - Repository: `SchemaForge.EFCore`
  - Workflow: `release.yml`
  - Environment: `production`

  A newly created policy stays active for 7 days. The first successful publish
  makes it permanent, so create the policy and publish within that window.
- **GitHub environment `production`** with a branch policy that allows tags
  matching `v*` (the release workflow targets this environment). Add required
  reviewers under
  `Settings > Environments > production` if a human approval gate is wanted
  before publishing; without reviewers, pushing a matching tag publishes
  immediately.
- **Optional package signing**: set `NUGET_SIGNING_CERTIFICATE_BASE64` and
  `NUGET_SIGNING_CERTIFICATE_PASSWORD` in the `production` environment. When the
  certificate is absent, the signing step is skipped.
- **SDKs**: `global.json` pins the `11.0.100` SDK. The workflow installs the
  8.0.x, 10.0.x, and 11.0.x SDKs/runtimes so the multi-targeted tests run.

## Release steps

1. **Choose the version.** Follow [Semantic Versioning](https://semver.org/).
   Prereleases use a suffix (`0.1.0-preview.1`, `0.2.0-rc.1`); the workflow
   automatically marks those GitHub releases as prereleases.

2. **Bump the version** in `Directory.Build.props`:

   ```xml
   <Version>0.1.0</Version>
   ```

3. **Update `CHANGELOG.md`.** Move the `Unreleased` entries under a new
   `## [X.Y.Z] - YYYY-MM-DD` heading and leave an empty `## [Unreleased]`
   section above it.

4. **Update version references** in `README.md` (install and status sections)
   and any docs that mention the current version.

5. **Verify locally** from a checkout that has the required SDK:

   ```bash
   dotnet restore SchemaForge.EFCore.sln
   dotnet build SchemaForge.EFCore.sln --no-restore -c Release
   dotnet test SchemaForge.EFCore.sln --no-build -c Release
   dotnet pack src/SchemaForge.EFCore/SchemaForge.EFCore.csproj --no-build -c Release -o artifacts
   dotnet pack src/SchemaForge.EFCore.Cli/SchemaForge.EFCore.Cli.csproj --no-build -c Release -o artifacts
   ```

   The `.nupkg` filenames in `artifacts/` must contain the intended version.
   `artifacts/` is git-ignored; do not commit packages.

6. **Commit and push `main`.** Wait for the `CI` workflow to pass.

7. **Create and push the tag** on the commit that contains the version bump:

   ```bash
   git tag -a v0.1.0 -m "SchemaForge.EFCore 0.1.0"
   git push origin main
   git push origin v0.1.0
   ```

   The tag push is what starts the release. Do not reuse or force-move a tag
   that has already triggered a release.

8. **Watch the `Release` workflow** under
   `Actions > Release`. The `build` job verifies the tag and runs the full
   build/test/pack. The `publish` job then:

   - exchanges a GitHub OIDC token for a short-lived NuGet API key
     (`NuGet/login`) and pushes both packages (no `--skip-duplicate`);
   - skips provenance attestation on private repositories (attestations require
     GitHub Enterprise Cloud);
   - creates the GitHub release with generated notes, marking it a prerelease
     when the version has a suffix.

   If the `production` environment has required reviewers, the `publish` job
   waits for approval before running.

9. **Verify the release:**

   ```bash
   # Both packages should list the new version.
   curl -s https://api.nuget.org/v3-flatcontainer/schemaforge.efcore/index.json
   curl -s https://api.nuget.org/v3-flatcontainer/schemaforge.efcore.cli/index.json

   # Smoke-test the published CLI.
   dotnet tool install --global SchemaForge.EFCore.Cli --version 0.1.0
   schemaforge-efcore --help
   ```

   Confirm the GitHub release exists and links the expected tag.

## Failure handling

- **Tag/version mismatch** — the `build` job fails before publishing. Delete the
  bad tag if it never published, fix `<Version>`, commit, and tag the new
  commit. If the workflow already published, do **not** reuse that version;
  ship a new patch version instead.

  ```bash
  git tag -d v0.1.1                 # local
  git push origin :refs/tags/v0.1.1 # remote, only if it never published
  ```

- **Version already on NuGet.org** — NuGet versions are immutable and the
  workflow deliberately omits `--skip-duplicate`, so the push fails loudly.
  Bump the patch (or prerelease) number and release again.
- **Publish failed after the build artifact was uploaded** — re-run the failed
  `publish` job from the workflow run; the tag and packages are unchanged.
- **Bad stable release already published** — versions cannot be deleted. Fix
  the issue, publish a new patch release, and optionally unlist the bad version
  on nuget.org. Document the problem in `CHANGELOG.md`.

## Versioning notes

- `<Version>` sets `PackageVersion` for both packages; the library and CLI are
  always released together at the same version.
- Keep `CHANGELOG.md` and the README install commands in step with the version;
  they are packed into both NuGet packages.
- Local builds without `GITHUB_REPOSITORY` set leave `RepositoryUrl` empty on
  purpose; CI sets it to `https://github.com/<owner>/<repo>` so SourceLink and
  package metadata point at the real repository.
