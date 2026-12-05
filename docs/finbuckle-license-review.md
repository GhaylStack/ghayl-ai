# Finbuckle package and license review — 2026-12-05

**Decision: retain the existing 10.2.0 integration. No package downgrade, fee acceptance, warning suppression, or application behavior change is needed for this finding.**

This focused review inspected the source configuration associated with application commit `9c84935f8b533f115a605d42c4206141d797a7b8`, the existing restore/runtime dependency manifests in the integration checkout, and the installed packages' metadata and build target. It did not run a restore, build, test, model, or deployment. Existing generated manifests are observations of the files available during review, not a new build certification of that commit.

## What the application actually resolves

| Official package | Central version | Resolved version | Cached package license expression | Asset selected for the API's `net11.0` target |
| --- | --- | --- | --- | --- |
| `Finbuckle.MultiTenant` | 10.2.0 | 10.2.0 | Apache-2.0 | `lib/net10.0/Finbuckle.MultiTenant.dll` |
| `Finbuckle.MultiTenant.Abstractions` | 10.2.0 | 10.2.0 | Apache-2.0 | `lib/net10.0/Finbuckle.MultiTenant.Abstractions.dll` |
| `Finbuckle.MultiTenant.AspNetCore` | 10.2.0 | 10.2.0 | Apache-2.0 | `lib/net10.0/Finbuckle.MultiTenant.AspNetCore.dll` |

The explicit versions are in [`src/Directory.Packages.props`](../src/Directory.Packages.props). API and DbMigrator `obj/project.assets.json` and their existing `bin/Debug/net11.0/*.deps.json` contain those three package versions, with no Finbuckle v11 package. The existing Knowledge.Tests assets contain core and Abstractions at 10.2.0. All three cached `.nuspec` files identify source commit `3aea1ed6a9365cbee0d1e10e2c59578787c8a367` in `Finbuckle/Finbuckle.MultiTenant` and declare `Apache-2.0`.

The EF Core and Identity EF Core adapters are **v10.2.0 source**, already adapted for compilation with EF Core 11. They are linked into Persistence and Identity, not imported as official v11 packages. Their source attribution, original source hashes, retained Apache license, local modifications, and integration rationale are recorded in [`src/ThirdParty/Finbuckle/PROVENANCE.md`](../src/ThirdParty/Finbuckle/PROVENANCE.md). In particular, that existing integration avoids binding the original EF10 adapter binary against a changed EF11 index-metadata signature. Replacing these adapters with different binaries merely to silence a notice would add compatibility risk.

## Where the build message comes from

The notice observed in `.data/validation/merged/knowledge-tests.log` is emitted by the **10.2.0** package's `buildTransitive/Finbuckle.MultiTenant.targets`:

- Target name: `DisplayVersion10SponsorshipMessage`.
- Timing: `BeforeTargets="Build"`.
- MSBuild task: `Message` with `Importance="high"`.
- The text describes the policy for v11 and later and explicitly says: **“Finbuckle.MultiTenant v10 does not”**.

It is an informational sponsorship/version notice. The inspected target does not contain a `Warning` task or `FBMT0001`. Its appearance therefore does not establish that an official v11 package is installed or that the current integration requires an Open Source Maintenance Fee.

## Official license sources and implication

The publisher's [versioned v10.2.0 documentation](https://www.finbuckle.com/Docs/v10.2.0/Introduction) states that v10 does not carry the v11 maintenance-fee requirement and identifies Apache 2.0 as its license. The [official 10.2.0 NuGet listing](https://www.nuget.org/packages/Finbuckle.MultiTenant/10.2.0) independently exposes that package's Apache-2.0 license metadata and the same version distinction. These sources support retaining the current no-mandatory-maintenance-fee Finbuckle path while honoring its Apache license and attribution obligations.

For future upgrades, the publisher's [v11.0.0 license documentation](https://www.finbuckle.com/Docs/v11.0.0/Introduction) distinguishes **source code under Apache 2.0** from **official NuGet packages under the Open Source Maintenance Fee EULA**. The actual official-package acceptance warning is `FBMT0001`. Do not describe all Finbuckle source code as fee-licensed, and do not add `AcceptFinbuckleEULA` as a routine way to clear a build message. A future package/source upgrade needs its own review of artifact terms and tenant behavior.

The [v10.2.0 package page](https://www.nuget.org/packages/Finbuckle.MultiTenant/10.2.0) describes its .NET 10 target; the application restore has selected those assets for net11.0. Framework asset selection and license review do not replace the existing tenant, identity, migration, and runtime tests. No new compatibility claim is made by this review.

## Evidence fingerprints

SHA-256 values observed during this review:

| Evidence | SHA-256 |
| --- | --- |
| `src/Directory.Packages.props` | `0a854972c00529ff8ba25012eec94b08cc8b54bdfe397a82ae31323a64c57234` |
| `src/ThirdParty/Finbuckle/PROVENANCE.md` | `4a105f3441e365ff197b96b8d3ae987795ff0f976847ad404da60d3adc2e5658` |
| `src/ThirdParty/Finbuckle/LICENSE` | `cf90d659de5c1e6418267ab8043b756e65508ee5d8d50b29eb2d2fe444c2c3eb` |
| `src/ThirdParty/Finbuckle/SOURCE-SHA256.txt` | `6a112b0e2ce145b7925a1e020eefb6ad63eeac697cfda7472c18e814633ea140` |
| Installed v10.2.0 `buildTransitive/Finbuckle.MultiTenant.targets` | `9ba10dfcaf32f655a5ea772723befa4e933864f7c0374ed9f2c06f2edb130abb` |
| Existing API `obj/project.assets.json` | `3603c6be132320fd5f3f42137941b47e6a5de9bae4c5bb49f5d4073e3c905178` |
| Existing DbMigrator `obj/project.assets.json` | `3e0856179697d6564b31baf58c1fcbc259332840233380a2566880f8caa7615c` |
| Existing Knowledge.Tests `obj/project.assets.json` | `e73c1587626d0aaba2d68bd741eb5b9795c0befab0a8756d426cd75f214cb560` |

No application source, dependency version, notice, license file, or build target was modified for this review. Its conclusion concerns the inspected Finbuckle integration only; overall application acceptance remains governed by the separate functional and runtime gates.
