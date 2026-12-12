# Working in Ghayl AI

This file is the repository entry point for agents. Follow the owner's task and read the linked guidance relevant to the paths you touch. Start with [development](DEVELOPMENT.md) for setup and [known limitations](KNOWN-LIMITATIONS.md) for claims.

## Before editing

- Confirm the requested base and actual checkout with `git status --short --branch` and `git rev-parse HEAD`. Inspect the diff and relevant existing work. Preserve owner edits and historical failures. Avoid force pushes, broad resets and unrelated formatting.
- Give each concurrent task a separate worktree and path owner. Order dependent changes. One integrator edits shared contracts, configuration, dependency manifests, EF migrations and snapshots, route registration and localization catalogs. Agree on the interface before dependent work.
- Extend existing GhaylStack tenancy, authorization, persistence and UI patterns. Keep AI behavior in the product modules. Preserve offline operation, original credits, MIT terms and third-party notices.
- Keep source private. A request to prepare a release grants no publication authority. Obtain explicit owner approval for the exact artifacts and destinations before publication or visibility changes.

## Choose the relevant guide

- [Server and data rules](.agents/rules/server.md) cover Knowledge, Automation and security boundaries.
- [Bilingual product rules](.agents/rules/product.md) cover clients, documentation and the independent static site.
- [Candidate evidence skill](.agents/skills/ghayl-evidence/SKILL.md) distinguishes checks, live runs and reviewed claims.
- [Change workflow](.agents/workflows/change.md) gives scoped commands and resource limits.
- [Release workflow](.agents/workflows/release.md) covers clean packaging, verification and approval.

Before handing off, inspect the scoped diff and run applicable checks. Report the commit, changed behavior, exact checks and outcomes, remaining risk and next reproducible step. Keep private planning notes, raw traces and institutional content outside distributable files.
