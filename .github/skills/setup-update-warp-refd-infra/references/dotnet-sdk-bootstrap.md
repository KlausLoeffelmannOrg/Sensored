# .NET SDK bootstrap (Initialize-WarpSource)

`Initialize-WarpSource.cmd` → `pwsh` (fallback `powershell.exe`) `-NoProfile
-ExecutionPolicy Bypass -File Initialize-WarpSource.ps1 %*`; exit code is passed
through, so it works from cmd, Explorer, CI and PowerShell.

## Order of operations

1. **dotnetup** — looked up on PATH, then `~\.dotnetup\dotnetup.exe`. If missing,
   `https://aka.ms/dotnetup/get-dotnetup.ps1` runs in a child PowerShell (the
   installer verifies SHA-512 and may call `exit`). dotnetup is a public preview;
   its installer does **not** modify PATH.
2. **Latest SDK per channel** — from
   `https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json`
   (`channel-version` → `latest-sdk`). Channels: `DotNetChannels` in
   `eng\build.settings.psd1`, else `-DotNetChannels`, else `10.0`,`11.0`.
3. **Presence check** — `dotnet --list-sdks` of the `dotnet` on PATH (usually
   `C:\Program Files\dotnet`) and of the dotnetup root
   (`%LOCALAPPDATA%\dotnetup\dotnet`).
4. **Install** — if the PATH dotnet lacks any latest SDK, the dotnetup root is made
   complete for *all* channels (`dotnetup install <channel> --interactive false`),
   because a machine-wide `dotnet` never sees dotnetup SDKs. The script then
   prepends that root to PATH and sets `DOTNET_ROOT` **for its own process** and
   prints how to make it permanent: `dotnetup env set shell` (current user, no
   elevation). Avoid `dotnetup init` "everywhere" mode on Windows (changes the
   machine PATH, needs elevation).
5. **Clone** — evaluates `AppProject` (`-nodeReuse:false`) for the
   `WarpRefsRootProperty` value, `WarpSourceRepositoryUrl`, `WarpSourceBranch`;
   seeds from `-SeedRepository` (default: sibling `..\WARP`) with hardlinked
   objects when on the same volume, sets remotes `origin` (URL) and `local`
   (seed), checks out the branch. An existing clone is only fetched.

## Parameters

| Parameter | Use |
|---|---|
| `-SeedRepository <path>` / `''` | seed source; empty = network clone only |
| `-Destination <path>` | try out without touching the real clone |
| `-DotNetChannels 10.0,11.0` | override channels (comma list also works through `-File`) |
| `-SkipDotNetSetup` | offline / pinned machines |

## Maintenance

- `dotnetup update` moves tracked channels to their newest SDK.
- `dotnetup list` / `dotnetup uninstall <channel> --non-interactive`.
- Windows PowerShell 5.1 needs TLS 1.2 forced before downloads (the script does).
- Under `Set-StrictMode`, guard `(Get-Command x).Source` against `$null`.
