# Sensored MSIX packaging

Builds self-contained .NET 11 packages for native x64 and ARM64. The same pipeline
produces a Microsoft Store bundle or a separately identified signed download.
There is no MSI/EXE bootstrapper, hosted update feed, or CI workflow.

## Prerequisites

- Windows, PowerShell 5.1+ (PowerShell 7 recommended), Git, and a .NET 11 SDK.
- Windows SDK with MakeAppx, MakePRI, and SignTool. `PackageConfig.json` selects
  the SDK version; `-WindowsSdkBin` overrides its host-tool directory.
- For source mode, use the repository-dedicated clone `..\git-refs\Sensored\WARP`
  (branch `WarpSourceBranch`) or explicitly pass `-WarpRoot D:\path\WARP` to
  `Build-Package.ps1`. On a new machine, create the dedicated clone once with
  `Initialize-WarpSource.cmd` from the repository root (cmd.exe or PowerShell). It first
  installs `dotnetup` when missing and makes sure the latest released .NET 10
  and .NET 11 SDKs are present, installing missing ones with `dotnetup`
  (`-SkipDotNetSetup` skips this). The script reads the location,
  repository URL and branch from `Directory.Build.props`. If a sibling `WARP`
  checkout exists, the script seeds the clone from it (hardlinked objects). The
  build warns while the clone is missing.
  The build records its commit and dirty state. Production requires a clean
  checkout at `ExpectedWarpRevision`.
- Production uses an explicitly configured **public GA** .NET 11 SDK/runtime,
  verified against Microsoft's release metadata over HTTPS. The selected SDK
  at the repository root must match `ProductionSdkVersion`. An internal or
  prerelease SDK is allowed only for development packages.

All commands below run from the repository root in PowerShell.

## Development build

```powershell
.\build.cmd -msixValidate -source -platform all
.\build.cmd -msix -source -platform all
```

These commands use source references and both architectures, with the
`KlausLoeffelmannOrg.Sensored` development identity and no signing. The build
prints the bundle's exact location under
`artifacts\packages\Development\<version>\<build-id>`.
An **unsigned bundle is not an installable public release**.

For just one architecture, or a particular source revision:

```powershell
& .\src\Sensored\Packaging\Build-Package.ps1 -Architecture x64
& .\src\Sensored\Packaging\Build-Package.ps1 -WarpRoot D:\git\WARP -ExpectedWarpRevision '<full-commit-id>'
```

Source RID restores use isolated intermediate lockfiles seeded from checked-in
locks, not edits to the sibling WARP lockfiles. Each build has fresh staging.
Normal solution builds remain unchanged.

NuGet mode is explicit:

```powershell
& .\src\Sensored\Packaging\Build-Package.ps1 -UsePackageDependency true
```

Package mode requires all referenced WARP packages to be on a configured
NuGet feed and expose the APIs Sensored uses. Use source mode if the feed
does not yet have a compatible release.

## Identity, versions, runtime, and artwork

Edit `PackageConfig.json`, or pass a non-secret configuration using `-ConfigPath`.
Do not put keys, passwords, or other credentials in this file.

- Set `Store` identity values **exactly** from Partner Center after reserving
  the app. Placeholders are deliberately rejected.
- Set a distinct `Download.IdentityName` and the exact code-signing certificate
  subject as `Download.Publisher`. Keep those values stable for updates.
- The default development identity must not be used for production.
- Set `ProductionSdkVersion`, `ProductionRuntimeVersion`, and, for source
  releases, `ExpectedWarpRevision`. Resolve any runtime/Windows minimum-version
  compatibility before claiming a Windows version is supported.
- Use `Major.Minor.Build.0`; components are bounded by 65535 and Major is nonzero.
  Supply a higher version for updates, for example `-Version 1.0.1.0`.
  All architecture packages and the bundle share the version.
- `Sensored.svg` is the source for the telemetry-gauge mark. `new_assets.py`
  regenerates the multi-resolution `Sensored.ico`, MSIX PNGs, and Visual Studio
  packaging images. Only artwork regeneration requires Python and `resvg-py`:

  ```powershell
  python -m pip install resvg-py==0.3.2
  python .\src\Sensored\Packaging\new_assets.py
  ```

- Set `BrandingApproved` and `RedistributionReviewed` to true only after actually
  completing those reviews. Production builds also require a clean committed
  app worktree.
- The pipeline inventories the published dependency set and copies available
  NuGet/runtime license and notice documents into `ThirdPartyNotices`. Use
  `AdditionalNoticesDirectory` for additional reviewed top-level `.txt`/`.md`
  notices, such as source-built WARP's applicable license. This is a notice
  preservation aid, not automatic legal approval of redistribution.

The package runs the classic WinForms dashboard at medium integrity using
`runFullTrust`. It declares location for GPS, Bluetooth for OBD-II, microphone
for speech input and internet access for online speech services. It does not
request elevation or blanket filesystem capabilities.

## Microsoft Store

```powershell
.\build.cmd -msix -source -platform all -channel Store -version 1.0.0.0
```

After preflight succeeds this generates an unsigned `.msixbundle` for submission.
The Store signs its MSIX distribution; a purchased signing certificate is not
required for this channel. A bundle is not a `.msixupload`; optional Store symbol
upload preparation is separate. Portable PDBs are retained outside the payload.

Before submitting manually through Partner Center:

1. Reserve the app name and fill in the manifest identity from its identity page.
2. Provide descriptions, final logos, screenshots, support/privacy URLs, age
   ratings, release notes, and truthful data-handling disclosures. Review GPS
   and OBD-II recordings, microphone/online speech, and map data behavior.
3. Review rights and notices for WARP, all actual runtime dependencies, and the
   bundled .NET runtime. Preserve notices already shipped by dependencies and
   add any required notices to the published payload. This repository does not
   invent or grant third-party redistribution rights.
4. Run the package/installed-app checks below and review the Windows App
   Certification Kit report. Provide an accurate justification for
   `runFullTrust` if Partner Center requests it.
5. Upload the bundle and complete the submission manually. Validation here is
   not a promise of Store approval.

## Signed direct download

Use a currently valid, trusted code-signing certificate with a private key in
`Cert:\CurrentUser\My`. Its subject must match `Download.Publisher`. This
workflow uses a certificate-store thumbprint, not a password or PFX in source.
Hardware-backed keys work only if their provider supports the SignTool operation.

```powershell
& .\src\Sensored\Packaging\Build-Package.ps1 -Channel Download `
    -CertificateThumbprint '<your-certificate-thumbprint>' -Version 1.0.0.0
```

The script checks validity, code-signing EKU, publisher match, and certificate
chain, timestamps the bundle, and runs SignTool verification. Production download
builds reject self-signed certificates. The default timestamp service is
`http://timestamp.digicert.com`; `-TimestampUrl` can select another RFC 3161 service.
Never check in private keys or certificate passwords.

Publish the signed bundle through your chosen download channel. Users open it
with Windows App Installer; Windows must trust the certificate. No developer-mode
requirement or trust-import workaround should be presented as a public installer.
Updates are manual installs of a higher-version bundle with the same identity;
Store-channel updates remain managed by the Store.

Renew signing before expiry, timestamp releases, and preserve publisher identity.
Changing publisher/certificate subject is not automatically a seamless update.
The Store and download builds have different identities and may coexist.
There is no automatic cross-channel data migration or updater.

## Development signing and installation

No build command creates certificates, changes trust, installs packages, or
modifies file defaults. For an explicitly authorized test in an isolated account
or VM, use a test-only code-signing certificate with subject
`CN=WARP Development`, held in `CurrentUser\My`:

```powershell
& .\src\Sensored\Packaging\Build-Package.ps1 -Channel Development `
    -CertificateThumbprint '<test-certificate-thumbprint>'
```

This may be self-signed. The test machine must explicitly trust its public
certificate before installation; never distribute its private key or silently
import trust. See Microsoft's package-signing certificate instructions below.
Signing does not make a development package production-ready.

After trust has been deliberately configured in the test environment:

```powershell
Add-AppxPackage -Path '<exact-path-to-signed-development-bundle>'
Get-AppxPackage -Name KlausLoeffelmannOrg.Sensored | Select-Object Name, PackageFullName
```

Launch from Start and check the dashboard and icon. Verify consent prompts,
GPS, OBD-II pairing, speech input, and that recordings can be saved and replayed.
Sensored does not register file associations.

For uninstall, first inspect the exact development package above; remove only
its selected `PackageFullName` with `Remove-AppxPackage`. Do not use wildcard
uninstall commands or delete the user's documents.

## Validation and release checklist

```powershell
.\build.cmd -source -test
& .\src\Sensored\Packaging\Test-Package.ps1
& .\src\Sensored\Packaging\Test-Package.ps1 -BundlePath '<exact-built-bundle-path>'
```

The build checks host/core runtime PE architecture, self-contained framework
metadata, resource scales, MakePRI output, and MakeAppx schema/semantic validation.
It does not use `/nv`. `Test-Package.ps1` covers preflight rejection paths and can
inspect a real bundle for identities, architectures, capabilities, assets, runtime
metadata, and accidental inclusion of source, tests, symbols, or secrets.

Each build retains `build-provenance.json`, `SHA256SUMS.txt`, per-architecture
packages, separate symbols, and staging outside source control. The receipt
explicitly does **not** claim installed-app runtime validation. Failed builds
throw and do not produce a success receipt. Clean up only the exact build
directory you selected if no longer needed.

Before public release, perform these installed-app checks in an authorized test
environment, retaining certification reports:

- Native x64 **and native ARM64** install/launch. An AMD64 cross-publish or an
  emulated x64 run is not native ARM64 runtime evidence.
- A clean supported Windows machine without .NET installed.
- Start menu and taskbar branding, live GPS and motion, maps, Bluetooth OBD-II,
  speech recognition, and recording/replay.
- Settings, logs, and recording outputs writable without
  touching the read-only package installation. Verify actual MSIX AppData
  virtualization: existing unpackaged data and explicitly configured external
  paths can affect isolation; separate identities do not guarantee isolation of
  all custom paths.
- Side-by-side channels, a higher-version same-channel update, and uninstall.
  Confirm intended preferences survive updates and user documents/external data
  are not deleted. Do not promise automatic settings migration.
- Windows App Certification Kit on the installed package, plus final Store
  submission checks and real public download-signature verification.

For the certification report, use the installed test package's exact full name:

```powershell
& "${env:ProgramFiles(x86)}\Windows Kits\10\App Certification Kit\appcert.exe" test `
    -packagefullname '<exact-development-package-full-name>' `
    -reportoutputpath '<absolute-path-to-certification-report.xml>'
```

Store identity, approved artwork/notices, a supported public runtime, production
download signing, installed-app/certification results, and native target hardware
are external release gates, not silently skipped passes.

## References

- [MSIX package/bundle requirements and Store signing](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/app-package-requirements)
- [MakeAppx](https://learn.microsoft.com/en-us/windows/msix/package/create-app-package-with-makeappx-tool)
- [Signing certificates and explicit test trust](https://learn.microsoft.com/en-us/windows/msix/package/create-certificate-package-signing)
- [Packaged desktop storage behavior](https://learn.microsoft.com/en-us/windows/msix/desktop/desktop-to-uwp-behind-the-scenes)
