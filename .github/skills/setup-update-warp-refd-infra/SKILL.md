---
name: setup-update-warp-refd-infra
description: >-
  Sets up, updates, refactors or validates the MSBuild infrastructure of an app
  repository that consumes the WARP-Toolkit (WarpToolkit.*): a dedicated WARP
  source clone in ..\git-refs\<Repo>\WARP created by Initialize-WarpSource.cmd
  (with dotnetup .NET SDK bootstrap), a {Solution}.Dev.slnx (WARP project
  references) / {Solution}.slnx (WARP NuGet packages) pair, Directory.Build.props
  mode switching, a root build.cmd/build.ps1 (Debug, Release, clean, test,
  publish to a folder, MSIX) and MSIX/Store packaging. Use when creating such a
  repo, migrating a repo that references ..\WARP sources directly, updating the
  scripts to the current template, or checking a repo against the standard.
metadata:
  reference-implementation: "KlausLoeffelmannOrg/WarpEditor (eng\\build.settings.psd1, build.ps1, src\\WarpEditor\\Initialize-WarpSource.ps1, src\\WarpEditor\\Packaging)"
  validator: "scripts/Test-WarpRefdInfra.ps1"
---

# Set up / update WARP-referenced app infrastructure

An app repository consumes WARP in exactly two ways, selected per build:

| Mode | Solution | WARP comes from |
|---|---|---|
| **source** | `{Solution}.Dev.slnx` | Project references into the **repository-dedicated** clone `<parent>\git-refs\<RepoName>\WARP` |
| **packages** | `{Solution}.slnx` | `WarpToolkit.*` NuGet packages, newest version from the sources in `nuget.config` (pin for releases) |

The dedicated clone is an **independent full clone** (not a submodule, not a
worktree of a shared `..\WARP`), on the branch the app needs
(`WarpSourceBranch`). Prefer `main`, or leave `WarpSourceBranch` empty to follow
the WARP remote's default branch. Use a feature or `integration/<repo>` branch
only while the app depends on unmerged WARP work, and switch back to `main`
once it is merged. When the configured branch exists neither on the remote nor
locally in the clone/seed (merged and deleted), `Initialize-WarpSource.cmd`
warns and falls back to the default branch instead of failing. Each app evolves its
WARP checkout without disturbing other repos. Nothing about it is stored in git
metadata; `Directory.Build.props` declares URL/branch, and
`Initialize-WarpSource.cmd` materializes it. On an existing clone the script warns
when the checked-out branch differs from `WarpSourceBranch`; `-SwitchBranch`
switches it (refused while the clone has uncommitted changes).

Worktrees are deliberately not used: a branch can be checked out in only one
worktree, which surfaces in Visual Studio as "already checked out / used by
worktree" errors, and stale registrations keep branches blocked
(`git worktree prune`). Hardlink seeding already gives the disk savings.

Target layout (`D:\git` = any parent folder):

```
D:\git\<Repo>\
  build.cmd, build.ps1                 generic build driver (templates\build.*)
  nuget.config                         package sources (+ WarpToolkit.* source mapping)
  eng\build.settings.psd1              the ONLY repo-specific input of both scripts
  src\<App>\
    Directory.Build.props/.targets     mode selection, WarpRoot, per-mode bin/obj
    <App>.Dev.slnx / <App>.slnx        solution pair
    Initialize-WarpSource.cmd/.ps1     dotnetup + SDKs + dedicated clone
    <AppProject>\<App>.csproj          @(WarpSourceProject) / PackageReference switch
    Packaging\                         MSIX pipeline (Build-Package.ps1, manifest template, config)
D:\git\git-refs\<Repo>\WARP\           dedicated WARP clone
```

## Templates and tokens

`assets/templates/` mirrors the layout. Replace tokens case-sensitively:

| Token | Meaning | WarpEditor value |
|---|---|---|
| `__REPO__` | Repository folder name (= git-refs subfolder) | `WarpEditor` |
| `__APP__` | App/assembly name (exe, slnx base, package file names) | `WinFormsPads` |
| `__app__` | Lower-case app name (file-type association ids) | `winformspads` |
| `__APPPROJECTDIR__` | Folder of the app project below `src\<App>` | `WarpEditor` |

`build.ps1`, `build.cmd`, `Initialize-WarpSource.ps1/.cmd` are generic: copy
them unchanged and configure through `eng\build.settings.psd1`. Packaging
scripts need the token replacement plus the review in
[references/msix-packaging.md](references/msix-packaging.md).

## Workflow A: new repository

1. Copy `assets/templates/**` into the repo, rename `__APP__`/`__APPPROJECTDIR__`
   paths, replace tokens. Set `WarpSourceBranch` in `Directory.Build.props`.
   Adjust the `'..', '..', '..'` depth so it reaches the folder containing the repo.
2. Paste `WarpReferences.csproj.snippet.xml` into the app (and test) csproj; list
   every consumed WARP package once in each ItemGroup. TFM must be at least
   `net10.0-windows10.0.22000.0`.
3. Fill `<App>.Dev.slnx` `/WARP/` folder with the **transitive** WARP project
   closure (all projects the referenced WARP projects reference), paths via
   `..\..\..\git-refs\<Repo>\WARP\src\...`. `<App>.slnx` lists no WARP projects.
4. Run `src\<App>\Initialize-WarpSource.cmd`, then `build.cmd`, `build.cmd -test`,
   `build.cmd -packages`, `build.cmd -msixValidate`.
5. Run the validator (below) until it reports 0 failures.

## Workflow B: refactor a repo that references WARP sources directly

Typical symptoms: `.Dev.slnx` or csproj paths `..\WARP\src\...` / `..\warp\...`,
hard-coded `<ProjectReference Include="..\..\WARP\...">`, a shared worktree,
no build driver. Follow [references/refactor-existing-repo.md](references/refactor-existing-repo.md);
summary:

1. Run the validator to get the gap list (keeps working when settings are missing).
2. Create `eng\build.settings.psd1`, copy `Initialize-WarpSource.cmd/.ps1`, run it
   (creates `..\git-refs\<Repo>\WARP`, hardlink-seeded from `..\WARP` when present).
3. Convert `Directory.Build.props`: introduce `WarpRefsRoot`, URL/branch, the
   `UsePackageDependency` precedence and per-mode `bin\`/`obj\`. Keep an explicit
   `-p:WarpRoot=` override working.
4. Replace hard-coded WARP references with `@(WarpSourceProject)` + conditioned
   `PackageReference` (same package ids, `$(WarpToolkitVersion)`).
5. Rewrite `/WARP/` paths in `.Dev.slnx` to the git-refs clone; strip WARP from
   `.slnx`. Add `nuget.config`.
6. Add `build.cmd/.ps1` (Debug, Release, publish `-output`, `-msix`); delete
   ad-hoc build scripts they replace only after checking nobody else calls them.
7. Add MSIX packaging if the repo ships an app; otherwise remove `PackageScript`
   from settings and accept the `msix` FAIL only after confirming with the owner.
8. Verify: `build.cmd -clean -build`, `-test`, `-c r -publish -output <dir>`,
   `-packages -restore`, `-msixValidate`, validator.

## Workflow C: update an already-converted repo

Diff the repo's generic scripts against `assets/templates` (`build.ps1`,
`build.cmd`, `Initialize-WarpSource.*`) and copy newer versions over; they hold
no repo data. Never overwrite `eng\build.settings.psd1`, `Directory.Build.props`,
the slnx pair or `Packaging\PackageConfig.json` — merge new keys by hand.
Packaging scripts are tokenized, so they cannot be copied over blindly: re-apply
the token replacement, then diff. Older `Build-Package.ps1` versions fall back to
`..\WARP` and hard-code the WARP project list; the validator flags both.
Then rerun the validator. To move the clone to a newer WARP:
`git -C ..\git-refs\<Repo>\WARP pull` (or merge the needed feature branches into
its integration branch) and rebuild with `build.cmd -clean -build`.

## Build driver contract (`build.cmd` / `build.ps1`)

| Command | Effect |
|---|---|
| `build` | restore + build Debug in the mode `Directory.Build.props` selects |
| `build -c r` | Release (`-c d|debug|r|release`) |
| `build -source` / `-packages` | force `.Dev.slnx` + `UsePackageDependency=false` / `.slnx` + `true` |
| `build -packages -warpVersion 0.9.x` | pin `WarpToolkit.*` (build, test, publish and `-msix`); package mode only |
| `build -clean [-build]` | `dotnet clean`, then purge repo-internal bin/obj (never follows reparse points, never touches the clone) |
| `build -test` | `dotnet test` for `IsTestProject` projects, `dotnet run --no-build` for console checkers |
| `build -publish [-c r] [-platform x64\|arm64\|all] [-output dir]` | self-contained publish to `<dir>\<Configuration>\win-<arch>` (default `artifacts\publish`) |
| `build -msix [-channel Development\|Store\|Download] [-version 1.2.3.0] [-certificateThumbprint t] [-warpVersion v] [-output dir]` | create/update the MSIX bundle via `PackageScript`; production package mode requires `-warpVersion` (or a pinned value in `Directory.Build.props`) |
| `build -msixValidate` | packaging preflight only |
| `-restore`, `-noRestore`, `-noBuild`, `-ci`, `-help` | as in WARP's own `eng\Build.ps1` |

Deliberately absent (library-only, see `D:\git\WARP\eng\Build.ps1`): `-pack`,
`-templates`, docs, `-publishPages`. Binlogs go to `artifacts\logs`.

## eng\build.settings.psd1

| Key | Required | Use |
|---|---|---|
| `SourceSolution` / `PackageSolution` | yes | the slnx pair |
| `AppProject` | yes | publish target; evaluated for `WarpRefsRoot`, URL, branch, default mode |
| `TestProjects` | no | `-test` |
| `PublishProps` | no | `CustomAfterMicrosoftCommonProps` for RID publishes (lock-file isolation) |
| `PackageScript` | for MSIX | `-msix` / `-msixValidate` |
| `WarpRefsRootProperty` | no | default `WarpRefsRoot`; legacy names (e.g. `WarpEditorRefsRoot`) allowed |
| `DotNetChannels` | no | SDK channels ensured by the init script (default `10.0`,`11.0`) |

SDK bootstrap details (dotnetup, PATH, `-SkipDotNetSetup`):
[references/dotnet-sdk-bootstrap.md](references/dotnet-sdk-bootstrap.md).

## Validation

```
pwsh -NoProfile -File <skill>\scripts\Test-WarpRefdInfra.ps1 -RepositoryRoot D:\git\<Repo> [-Json]
```

Read-only; exit 1 on any FAIL. Checks: settings keys; `.Dev.slnx`/`.slnx` pairing
by name; `.Dev.slnx` WARP projects all inside `git-refs\<Repo>\WARP` and present;
`.slnx` free of WARP projects; `Directory.Build.props` (git-refs path,
`UsePackageDependency`, `WarpToolkitVersion`, URL/branch, per-mode output; WARN
when mode ignores the solution name or the version is pinned); csproj WARP
references only via `$(WarpRoot)` and conditioned `PackageReference`s;
`Initialize-WarpSource.cmd/.ps1` (WARN without dotnetup/settings support);
`build.cmd/.ps1` options; `nuget.config`; MSIX script + manifest template
(WARN on `REPLACE_WITH` identities and unapproved release reviews; FAIL when the
package script falls back to `..\WARP`; WARN when it hard-codes the WARP project
list or lacks the production pin check); the clone exists, is a real clone, not
a worktree, and is on `WarpSourceBranch` (WARN otherwise).

WARN items are acceptable when deliberate (e.g. a pinned version for a release
branch, a legacy property name). FAIL items are not.

## Pitfalls

- `dotnet msbuild -getProperty` keeps MSBuild nodes alive that lock SDK files —
  always `-nodeReuse:false` in scripts.
- `cmd /c build.cmd` from PowerShell needs `.\build.cmd` (cmd does not search the
  PowerShell location the same way).
- Switching modes without per-mode `obj\` corrupts `project.assets.json`; keep
  `obj\source` / `obj\packages`.
- Package mode fails with NU1101 until every referenced `WarpToolkit.*` package is
  published to a configured source — list missing ones instead of adding source hacks.
- Floating `*-*` makes package builds non-reproducible. Store/Download builds pin
  with `-warpVersion` (enforced by `Build-Package.ps1`) or build in source mode
  against `ExpectedWarpRevision`. Either way `build-provenance.json` records what
  was actually used.
- Switching app branches does not switch the clone. When an app branch needs a
  different WARP branch, change `WarpSourceBranch` and run
  `Initialize-WarpSource.cmd -SwitchBranch`.
- MSIX/Store requirements: [references/msix-packaging.md](references/msix-packaging.md).
