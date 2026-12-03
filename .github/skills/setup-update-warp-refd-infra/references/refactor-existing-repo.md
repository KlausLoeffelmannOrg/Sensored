# Refactoring an existing repo to a dedicated WARP clone

Known candidates (scan of `D:\git` when this skill was written): `Stellwerk`, `CopilotBuddy`,
`PublicDemos` — they reference `..\WARP\src\...` directly. Re-scan before
starting: csproj/slnx containing `WarpToolkit` project paths or `WarpRoot`.

## 0. Baseline

- Clean worktree, own feature branch.
- `pwsh -File <skill>\scripts\Test-WarpRefdInfra.ps1 -RepositoryRoot <repo>` → keep the list.
- Build once the old way and note warnings/test state; the refactor must not change them.
- Find the WARP branch the repo actually builds against today
  (`git -C ..\WARP branch --show-current`, required feature branches). If it needs
  several, create `integration/<repo>` in WARP that merges them and push it.

## 1. Settings and init script

- `eng\build.settings.psd1` from the template; real slnx/csproj/test paths.
- Copy `Initialize-WarpSource.cmd/.ps1` to the repository root beside `build.cmd/.ps1`.
- Update `Directory.Build.props` first (step 2) — the init script evaluates it.
- Run `Initialize-WarpSource.cmd`; confirm `..\git-refs\<Repo>\WARP` is a real
  clone (`.git` is a folder) on the expected branch.

## 2. Directory.Build.props / .targets

- Start from the template. Preserve unrelated existing properties.
- If the repo had its own property for the WARP path, keep it only as an alias
  of `WarpRoot`; scripts read the property named in `WarpRefsRootProperty`.
- `WarpToolkitVersion`: keep the currently pinned value if the repo ships
  (validator WARNs), or switch to `*-*` for always-latest package builds.
- Precedence must stay: explicit `-p:UsePackageDependency` > solution name > clone presence.
- Per-mode `bin\<mode>\`, `obj\<mode>\` — delete old `bin\`/`obj\` once (`build -clean`).

## 3. Projects

- Replace every `<ProjectReference Include="...WARP...">` with
  `<WarpSourceProject Include="$(WarpRoot)src\...\X.csproj" />` +
  `<ProjectReference Include="@(WarpSourceProject)" />` under
  `Condition="'$(UsePackageDependency)' == 'false'"`.
- Matching `<PackageReference Include="X" Version="$(WarpToolkitVersion)" />`
  under `== 'true'`. Same set of ids in both lists.
- Do not add WARP references to projects that only receive them transitively.

## 4. Solutions

- `.Dev.slnx`: rewrite `/WARP/` paths from `..\WARP\` to
  `..\..\..\git-refs\<Repo>\WARP\` (depth relative to the slnx). Add projects that
  the clone's branch newly requires (a missing project shows up as a build error
  or a validator WARN).
- `.slnx`: no WARP projects. Create it from `.Dev.slnx` if absent.
- Add `nuget.config` (template) with the sources the package mode needs.

## 5. Build driver

- Copy `build.cmd/.ps1` unchanged. Remove older repo scripts only when nothing
  (CI YAML, docs, VS tasks) references them; update those references to `build.cmd`.
- CI: `build.cmd -ci -c r -test`; packages CI: `build.cmd -ci -packages -c r`.

## 6. MSIX (apps that ship)

See `msix-packaging.md`. Libraries/samples without a shipping app: drop
`PackageScript`/`PublishProps` from settings, document the accepted FAIL.

## 7. Verify (all must pass or have an explained reason)

```
Initialize-WarpSource.cmd
build.cmd -clean -build
build.cmd -test
build.cmd -c r -publish -platform x64 -output %TEMP%\pubcheck
build.cmd -packages -restore        (NU1101 = package not yet published; report)
build.cmd -msixValidate
pwsh -File <skill>\scripts\Test-WarpRefdInfra.ps1 -RepositoryRoot .
```

Commit infrastructure separately from code changes (`Build against the
repository-dedicated WARP clone in git-refs`).
