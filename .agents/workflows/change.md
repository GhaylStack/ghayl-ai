# Validate a scoped change

Use a checkout containing the relevant paths. Run commands from the root unless indicated. Select checks by impact. Use the SDK in `global.json`, the repository package configuration and local Python 3 and Node tooling. Substitute the installed Python 3 launcher for `python3` where needed.

Run focused tests first, then affected suites. Coordinate one heavy build at a time on shared hardware. Reserve model benchmarks for an otherwise idle machine. Record resource failures and retry under measured conditions. Use local checks when no authorized private runner is available.

```sh
dotnet test src/Tests/Knowledge.Tests/Knowledge.Tests.csproj --filter FullyQualifiedName~KnowledgeAccessTests
dotnet test src/Tests/Knowledge.Tests/Knowledge.Tests.csproj
dotnet test src/Tests/Automation.Tests/Automation.Tests.csproj
python3 -m unittest discover -s validation -p test_runtime_monitor.py
```

For dashboard changes run `npm ci`, `npm run lint` and `npm run build` in `clients/dashboard`. Use the configured browser environment for `npm run test:e2e`. Record live journeys separately.

For site changes run these in the application root and review generated files.

```sh
python3 website/scripts/generate.py
python3 website/scripts/validate.py --source-root .
python3 website/scripts/test_validate.py
node --check website/assets/site.js
node website/scripts/test-search.cjs
```

Inspect `git diff`, `git diff --cached` and `git status --short`. Check whitespace with `git diff --check` and `git diff --cached --check`. Stage only owned files. Record the next command for incomplete work and request independent review of the integrated result.
