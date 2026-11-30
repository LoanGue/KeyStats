# Contributing

## Tests and CI

Tests run locally only. GitHub Actions never builds or tests the code, to keep the Actions quota untouched.

### Local tests

Run the tests scoped to the touched projects before each commit:

```powershell
dotnet format KeyStats.slnx --verify-no-changes
dotnet build KeyStats.slnx -warnaserror
dotnet test --project tests/KeyStats.Core.Tests --filter "FullyQualifiedName~KeyStats.Core.Tests.<Area>"
```

The filter narrows the run to the test classes of the changed area. A change under `src/KeyStats.Agent` also runs `dotnet test --project tests/KeyStats.Agent.Tests`, which covers the agent's pure rules (control routing, Win32 result decoding) without a window or capture. A change under `src/KeyStats.Dashboard` (C# host) runs `dotnet test --project tests/KeyStats.Dashboard.Tests`, which covers the agent control sequence against a fake agent and reads the command line of a child process, without a window or WebView2. A change to build configuration, `Directory.*.props`, the storage schema or test tooling calls for the full `dotnet test --project tests/KeyStats.Core.Tests`.

The PR body carries a `## Tests` section listing the commands or categories run locally and their result.

### Dashboard scripts

The pure helpers of `src/KeyStats.Dashboard/wwwroot/js` (no DOM: filters, route parsing, chart computations), and a few modules run against fake nodes or a fake `fetch`, have `node --test` suites under `tests/KeyStats.Dashboard.Js`, with no package to install (Node.js 22 or later):

```powershell
node --test "tests/KeyStats.Dashboard.Js/*.test.mjs"
```

A change to a tested module runs its suite. Anything that draws or reads the page is checked in a browser against sample data, without the WebView2 host:

```powershell
node tools/sample-site/serve.mjs        # http://127.0.0.1:8500/, optional port argument
```

The script serves `wwwroot` as it stands on disk, so an edit shows on reload. Each `GET /api/<route>` answers `tools/sample-site/api/<route>.json`. The query string is ignored, so every period, filter, session or application gets the same answer. Write routes (`POST`) answer 501. The script listens on `127.0.0.1` only. It is a development tool: the dashboard itself still opens no port. `SampleSiteFixturesTests` reads each file against its response record and fails on an unknown or missing field, or on a file with no entry in its route table: a new file or a changed record updates that table or the sample in the same change.

The sample is synthetic. Its states are switched by editing a file: for example, `"unlocked": true` in `key.json` opens the Détail page and the window titles. A change to a route's JSON shape updates its sample file in the same PR.

### What `pr-gate` checks

`.github/workflows/pr-gate.yml` runs on every pull request in a few seconds, without restore, build or tests:

- **Size cap**: at most 400 changed lines against the base branch, unless the PR carries the `large-pr` label (exact name) with a written justification in the body.
- **Tests section**: the PR body, read from the API, contains a non-empty `## Tests` section. Editing the body re-runs the check.

The repository ruleset on `main` requires the `pr-gate` check before merging.

### Rollback

To restore the former CI, change the ruleset first, then the workflow:

1. In the `main` ruleset, replace the required `pr-gate` check with the checks of the restored workflow (or remove the requirement). Otherwise every open PR stays blocked on a check that no longer reports.
2. Restore `.github/workflows/ci.yml` from history and delete `pr-gate.yml` in a PR.

## Licence

Contributions are accepted under the MIT License of the repository (see `LICENSE`). Third-party material keeps its own licence and is listed in `NOTICE`.
