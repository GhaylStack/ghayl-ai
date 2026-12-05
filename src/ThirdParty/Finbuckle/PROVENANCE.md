# Finbuckle EF Core adapters

Only the EF Core and Identity EF Core adapters are compiled locally. Their upstream sources come from [Finbuckle.MultiTenant 10.2.0](https://github.com/Finbuckle/Finbuckle.MultiTenant/tree/3aea1ed6a9365cbee0d1e10e2c59578787c8a367), the commit recorded in the official 10.2.0 NuGet metadata. See [Apache 2.0 terms](LICENSE) and the copyright notice on each file.

The [upstream archive](https://codeload.github.com/Finbuckle/Finbuckle.MultiTenant/zip/3aea1ed6a9365cbee0d1e10e2c59578787c8a367) has SHA-256 `e78d240e7c2f02f887a1f19ebc9ce596a51d7434f774fb17d406c25470406fe1`. [Original source hashes](SOURCE-SHA256.txt) cover the upstream C# and project inputs before the local edits.

The local projects target .NET 11 and obtain their dependency versions from central package management. Both adapter projects remain in the solution to check the upstream libraries independently under their original analyzer settings. Neither is distributed as a binary package. The application compiles the EF adapter into Persistence and the Identity adapter into the Identity module using linked C# sources. Multitenancy consumes the adapter via its existing reference to Persistence. The application excludes the upstream AssemblyInfo file so the upstream test assembly receives no access to application internals.

Files marked as modified add public argument null checks, simplify the annotation filter and remove an unused commented example. Tenant isolation, index configuration, query filters and store logic retain the original behavior for supported inputs. The remaining tenant contracts, stores and middleware come from the official Apache-2.0 packages. Recompiling binds the index configuration code to the EF 11 metadata API. The original EF 10 binary looks for a removed `IMutableIndex.Properties` signature at runtime. Version 11 of Finbuckle changes tenant assignment and store contracts, including switching the ambient tenant within the current flow.

When changing these sources, retain the license and modification notices, update upstream hashes when the upstream version changes, and run the architecture, tenant, identity, migration and template checks.
