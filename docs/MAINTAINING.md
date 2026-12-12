# Maintaining this project

A short description of how the repository is organized, so that every change stays traceable.

## Key terms

| Term | Meaning | Where |
|---|---|---|
| **Repository** | Project folder with the complete version history | github.com/osmndrmz/citavi-mcp |
| **Commit** | A saved step of change with a description | *Code > Commits* |
| **Branch** | A parallel line of work. `main` is the stable state. | Selector at the top left of *Code* |
| **Issue** | A task, idea or bug report | *Issues* tab |
| **Pull request (PR)** | A proposal to merge a branch into `main`. Review and approval happen here. | *Pull requests* tab |
| **Label** | Keyword for issues/PRs, e.g. `bug`, `bridge` | on issues and PRs |
| **Milestone** | A collection of issues for a version | *Issues > Milestones* |
| **CI (Actions)** | Automatic checks on every push (tests, build) | *Actions* tab, green check on the PR |
| **Release** | A tagged, installable version, e.g. `v0.5.0` | *Releases* in the right column |

## How a change flows

```
Issue  ──►  Branch  ──►  Commits  ──►  Pull request  ──►  CI green + approval  ──►  main
 #12        feat/…       feat: …        "Closes #12"        ✔                        ✔ issue closed
```

1. **Every task starts as an issue.** That way it stays traceable *why* something was changed.
2. **Never work directly on `main`**, only on a branch.
3. **Commits** follow *Conventional Commits*:
   `feat:` new feature · `fix:` bug fix · `docs:` documentation · `test:` tests ·
   `ci:` automatic checks · `chore:` housekeeping · `refactor:` restructuring without a new feature.
   Example: `feat(bridge): add knowledge item creation`.
4. **Pull request** with a description from the template. `Closes #12` in the text closes the issue
   automatically on merge.
5. **CI must be green.** Then approve: *Merge pull request* → **Squash and merge**
   (combines all commits into one clean entry in `main`).
6. Delete the branch afterwards (*Delete branch* button).

## Versions

- **Semantic versioning:** `MAJOR.MINOR.PATCH`. Before 1.0: MINOR = new features, PATCH = fixes.
- The version lives in `mcp-server/src/citavi_mcp/__init__.py` and in `bridge/src/CitaviMcp.Bridge/CitaviMcp.Bridge.csproj`.
  Both must match; CI checks this.
- Every change is recorded in [`CHANGELOG.md`](../CHANGELOG.md) under *Unreleased*.
- For a release, *Unreleased* becomes the version number, a tag `vX.Y.Z` is set and a GitHub release is created.

## Labels

| Label | Used for |
|---|---|
| `bug` | Something does not work |
| `enhancement` | New feature or improvement |
| `documentation` | Documentation |
| `bridge` | Concerns the Citavi add-on (C#) |
| `mcp-server` | Concerns the MCP server (Python) |
| `needs-citavi-test` | Must be tested on a real Citavi |
| `good first issue` | Small, well-defined task |

## One-time settings (admin rights in the browser)

1. **Protect `main`:** *Settings > Branches > Add branch ruleset*
   - Branch: `main`
   - ✔ *Require a pull request before merging*
   - ✔ *Require status checks to pass* → select `MCP server (Python)` and `Bridge add-on (compile check)`
     (they appear after the first CI run)
   - ✔ *Block force pushes*
2. **Squash merge only:** *Settings > General > Pull Requests*: tick only *Allow squash merging* and
   ✔ *Automatically delete head branches*.
3. **Create milestones** (*Issues > Milestones > New milestone*) for planned versions.
4. Optional: *Settings > Code security*: enable *Dependabot alerts* and *Secret scanning*.
