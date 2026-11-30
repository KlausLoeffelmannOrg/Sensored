# MSIX packaging and Store publishing

Reference implementation: `WarpEditor\src\WarpEditor\Packaging` (copied tokenized
to `assets/templates/src/__APP__/Packaging`). It produces an `.msixbundle`
(x64 + arm64, self-contained .NET, no WinAppSDK) from `dotnet publish` output with
MakeAppx/MakePri/SignTool of the Windows SDK (10.0.26100+).

## Files

| File | Role |
|---|---|
| `PackageConfig.json` | Display name, description, min OS, per-channel identity (Development/Store/Download), production SDK/runtime pins, `ExpectedWarpRevision`, release-review flags |
| `AppxManifest.xml.template` | Manifest with `runFullTrust`, file-type associations; tokens filled by the script |
| `Build-Package.ps1` | Preflight, publish per RID, layout, PRI, pack, bundle, sign (Development/Download) |
| `Publish.props` | Version/Product injected into packaged publishes |
| `Restore.props` | Separate NuGet lock file for packaging publishes |
| `Test-Package.ps1` | Contract tests over a built bundle |
| `New-Assets.ps1` | Generates development artwork + `.ico` |

## Adapting the template (besides the token replacement)

- `Build-Package.ps1`: source mode evaluates `WarpRoot` and `@(WarpSourceProject)` from the
  app project, so there is no WARP project list to maintain, and there is no fallback to a
  shared `..\WARP`: a missing clone fails. The `..\__APPPROJECTDIR__\obj\<mode>\project.assets.json`
  path and `-p:__APP__Packaging=true` property names must match the app.
- Production checks query **.NET 11** release metadata; change the channel when
  the app targets another runtime.
- `AppxManifest.xml.template`: file-type associations (`__app__.documents`, extensions),
  capabilities, display strings.
- `Test-Package.ps1`: expected identities and excluded file patterns.
- Assets: `<Name>.scale-<n>.png` must be exactly base×n/100 px (Square150x150Logo
  at scale-400 = 600×600); `Build-Package.ps1` rejects wrong sizes.
- `.Dev.slnx`/`.slnx`: add the Packaging files as solution items.

## Channels

| Channel | Identity | Signing |
|---|---|---|
| Development | `__APP__.Development`, self-signed `CN=` | Throw-away cert, must be explicitly trusted to sideload |
| Store | Partner Center values | **Unsigned** bundle; the Store re-signs |
| Download | Own publisher | Trusted (non-self-signed) code-signing cert in `CurrentUser\My`, subject == `Download.Publisher`, or Azure Trusted Signing |

## Store readiness checklist

1. Partner Center: reserve the app name; copy *Package/Identity/Name*,
   *Publisher* (`CN=...` GUID) and *PublisherDisplayName* into `PackageConfig.json`
   `Store` (replaces `REPLACE_WITH_...`).
2. Production pins: `ProductionSdkVersion`/`ProductionRuntimeVersion` (exact
   public release pair) and `ExpectedWarpRevision` (commit of the clone used).
   Production builds require a clean committed app worktree and a clean WARP
   clone at that revision — or package mode with a **pinned** `WarpToolkitVersion`
   (`build.cmd -msix -packages -warpVersion 0.9.x`). Production package mode rejects
   `*-*`, ranges and an empty version. `build-provenance.json` records `WarpRevision`
   (source mode) or the resolved `WarpPackages` versions (package mode).
3. Replace development artwork (all scales, Store logo, `.ico`); review branding,
   third-party notices / licenses; then set `BrandingApproved` and
   `RedistributionReviewed` to `true`.
4. `build.cmd -msixValidate -channel Store`, then
   `build.cmd -msix -channel Store -version X.Y.Z.0` (4th part must be 0 for the Store).
5. Local acceptance: Development channel bundle, trust its cert
   (`Cert:\LocalMachine\TrustedPeople`), install, smoke test on x64 **and native ARM64**,
   run WACK (`appcert.exe test -appxpackagepath <bundle> -reportoutputpath <xml>`).
6. Listing: description, screenshots, privacy policy URL (required with
   `runFullTrust`), age rating, restricted-capability justification for
   `runFullTrust`, pricing/markets. Upload the `.msixbundle` (or `.msixupload`) and submit.
7. Every update: increase the version; keep the identity unchanged.
