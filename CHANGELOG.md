# Changelog

All notable changes to `Tamp.Spfx` are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.6.2] - 2026-12-28 - the pipeline's npm restore starts on Windows

### Fixed

- **`SpfxPipelineBuild`'s default restore could not start on Windows** ([#29](https://github.com/tamp-build/tamp-spfx/issues/29)). `SpfxRestorePlan()` named its executable `npm`. Tamp.Core starts a plan without a shell, and Windows does not find `npm.cmd` from that name, so `SpfxRestore` ended in `Win32Exception: ... The system cannot find the file specified` before anything was installed. `SpfxTest`, `SpfxPackage` and `SpfxGate` still run after a failure, so each added an error of its own. The plan now carries the absolute path of the npm on `PATH` (`npm.cmd` on Windows), found with Tamp.Core's `Tool.TryFromPath`. The command is still `npm ci`.

  **Affected:** every build on Windows that inherits `SpfxPipelineBuild` without overriding `SpfxRestorePlan()`. Linux and macOS builds, and builds with an override, were not. **After upgrading:** nothing to do. An override that existed only to get around this can be removed.

- **A missing npm is reported as a missing npm**, on every OS: the error says npm was not found on `PATH` and names `SpfxRestorePlan()` as the method to override, instead of a `Win32Exception`.

### Changed

- `SpfxRestorePlan()` returns an absolute path as `Executable`, where it returned `npm`. Code that calls it and compares that value needs a change. A dry run of `SpfxRestore` prints that path too, and now fails when there is no npm.

## [0.6.1] - 2026-12-08 - regex match timeouts, and node launched by its absolute path

### Security

- **Every regular expression has a match timeout** (code-scanning #2, #4). `SpfxSolutionVersion` and `SpfxDebugUrl` now match with a 1-second timeout, so a pathological input ends in a `RegexMatchTimeoutException` instead of unbounded backtracking (Sonar S6444).

- **The Node version check launches `node` by its absolute path** (code-scanning #3). `SpfxResolveNodeVersion` started a bare `node`, which the OS looks up again at launch; it now starts the file Tamp's own PATH walk (`Tool.TryFromPath`) resolved, and returns null — "nothing was checked" — when there is no `node` on PATH (Sonar S4036).

### Changed

- Built against Tamp 1.21.1 (was 1.21.0) and Microsoft.SourceLink.GitHub 11.0.101.

## [0.6.0] - 2026-12-08 - three-part versions stamp, and the drift rules can fire in the pipeline

### Added

- **`SpfxPreviousSppkg`: the pipeline can now compare against the deployed release** ([#15](https://github.com/tamp-build/tamp-spfx/issues/15)). `SppkgPolicy` has six rules that need the previous release — SPFX020 (version not increased), SPFX021 (new API permission), SPFX022 (newly tenant-wide), SPFX023 (new external script), SPFX024 (component removed), SPFX025 (component added) — but `SpfxPublish` evaluated with no previous release and had no seam to supply one, so in the pipeline those rules could never fire. Set `protected override AbsolutePath? SpfxPreviousSppkg` to the deployed `.sppkg`; when the file exists it is inspected and passed as `previous`. When it is set but missing, the run says so and carries on without the comparison rather than failing, because a first release has no previous package. Default null, so existing builds evaluate exactly as before.

- **`SpfxSolutionVersionRevision`**, the revision a three-part `SpfxSolutionVersionSource` is stamped with (default 0). See the fix below.

### Fixed

- **The README's `SpfxSolutionVersionSource => Version` example threw on the first run** ([#14](https://github.com/tamp-build/tamp-spfx/issues/14)). `SpfxStamp` passed the source to `SpfxSolutionVersion.Parse`, which accepts only four-part versions, while a build's version (a tag, GitVersion, `--version 1.4.2`) is a three-part semantic version — so copying the example gave `FormatException: '1.4.2' is not a SharePoint solution version`. `SpfxStamp` now takes either: a four-part value is stamped as-is, and a semantic version is mapped with `SpfxSolutionVersion.FromSemVer` to `a.b.c.<SpfxSolutionVersionRevision>`. Anything that is neither still fails, with a message naming both accepted forms.

- **The README said the package multi-targets net8 / net9 / net10**; it has targeted `net10.0` and `net11.0` since 0.5.0, so an adopter on net8 or net9 would read that they were supported and get a restore failure ([#16](https://github.com/tamp-build/tamp-spfx/issues/16)).

## [0.5.0] - 2026-11-20 - .NET 11 in, .NET 8 and .NET 9 out

### Changed

- **Multi-targets `net10.0;net11.0`** instead of `net8.0;net9.0;net10.0` ([ADR 0015](https://github.com/tamp-build/tamp/blob/main/docs/adr/0015-target-framework-strategy.md)). .NET 11 shipped 2026-11-10 and .NET 8 and .NET 9 reached end of support the same day; the rule is to add a TFM the day a release ships and drop one the day Microsoft ends its support. `global.json` pins SDK 11.0.100.

  **If you target `net8.0` or `net9.0`, stay on the previous version** — this one carries no assets your project can resolve.

- **`Tamp.*` pinned to 1.21.0**, which carries a SARIF fix worth knowing about if this project's output is read as evidence: before 1.21.0, a SARIF result whose scanner omitted `level` was read as `none` — the least severe value — instead of the declared `warning`, on every runtime before net11 ([tamp#166](https://github.com/tamp-build/tamp/issues/166)).

- **Publishing moved to nuget.org trusted publishing (OIDC).** The `tamp_nuget_api_key` org secret expired 2026-11-01 along with every other pre-2026-08-17 nuget.org key. The publish job now mints a short-lived key from its own OIDC token, so there is no long-lived credential to rotate or leak.

## [0.4.0] - 2026-11-05 - the SPFx pipeline ships its own order, and the Node pair is checked first

### Changed

- **Releases now create a GitHub Release and announce their version on the issues they carry**, matching core ([tamp#159](https://github.com/tamp-build/tamp/issues/159), [tamp#164](https://github.com/tamp-build/tamp/issues/164)). A published version used to leave a bare tag: the Releases tab advertised an older version, nobody watching was notified, and an issue closed before its release was cut never got its version. `CHANGELOG.md` stays the single source of truth and both are derived from it. The publish job gains `contents: write` and `issues: write`, scoped to that job alone.

### Added

- **`SpfxPipelineBuild` — the SPFx graph, in the order it has to run** ([#9](https://github.com/tamp-build/tamp-spfx/issues/9)). Every adopter re-derived `Restore → Stamp → Test → Package → Gate`, which made the gate's position a per-project decision. That is exactly where it goes wrong: a gate upstream of evidence publication suppresses the evidence **in the runs where findings exist**, so evidence arrives reliably when there is nothing to report and unreliably when there is. [tamp#151](https://github.com/tamp-build/tamp/issues/151) is the demonstration, and core's remedy was to ship the order rather than document it.

  Four stages — **preflight** (project + Node check) → **collect** (restore, stamp, test, package) → **publish** (inspect, evaluate, SARIF) → **enforce** (policy verdict) — with every stage from collect onward `AssuredAfterFailure()`, so the inspection and its SARIF are written even when a test failed or the policy is about to fail the build.

  The policy is **evaluated in publish**, not in the gate: `SppkgSarif` describes a policy *result*, so producing the evidence requires running the policy. Only the verdict belongs to enforcement. With no policy configured the default still yields an inspection-describing SARIF.

  Seams: `SpfxWebDirectory` (required), `SpfxSolutionVersionSource`, `SpfxDeployPolicy`, `SpfxProductionPackage`, `SpfxRequireSupportedNode`, `SpfxNodeCompatibility`, `SpfxRestorePlan()`. Policy and version source both default to **nothing**, because inventing a version would make the shipped version a surprise and inventing a policy would enforce an opinion this package does not hold.

  The aggregate target is `SpfxAll`, not `Spfx`: a member named `Spfx` on the build class would shadow the `Spfx` facade for every other member in it.

- **SPFx/Node compatibility checking, before the build** ([#9](https://github.com/tamp-build/tamp-spfx/issues/9)). Nothing validated the pair, and an unsupported one does not fail clearly — it fails inside Heft, or in a native-module build, or produces a silently different bundle. `SpfxPreflight` names it first, which is the only point at which the check is worth anything.

  **Three outcomes, not two.** `Unknown` — the SPFx version could not be read, or is newer than the data — is never reported as `Supported`, because reporting an unchecked pair as a good pair is how a check becomes worse than no check. It never fails the build either: "nothing was checked" is not evidence of a problem, nor of its absence, so it is logged as loudly as a failure. **Warn by default**, `SpfxRequireSupportedNode` to fail, since an unsupported-but-working pair is a real situation mid-upgrade.

  **The table is data**, not a compiled-in dictionary: `spfx-node-compatibility.json` is embedded and transcribed from Microsoft's compatibility reference with the date it was taken, and `SpfxNodeSupport.LoadFrom` teaches a build about a newer SPFx release without waiting for a package release. Two details a flattened table would lose are kept: `v16.13+` is a `minimumMinor`, so Node 16.9 is correctly rejected for SPFx 1.17; and where patches within one minor differ — 1.8.0/1.8.1 allow Node 8 while 1.8.2 adds 10 — the minor entry holds the **narrower** set, because claiming support Microsoft does not is the one direction this must never fail in.

  `SpfxProject` now reads `engines.node`, used as a cross-check and reported when it disagrees with the bundled table, since the rig declares its own range there and that is newer than any transcription. It is a textual read of the majors a range enumerates, **not** semver satisfaction — an unbounded `>=22.14.0` allows 24 and 26 too, so that form yields no opinion rather than a wrong one. It is also the most common form a rig writes, so a wrong answer there would have fired on nearly every project.

## [0.3.0] — 2026-11-04

### Added

- `SpfxDevServer.StopReason`, `HasExited`, `IsStopping`, `ExitCode` and `WaitForExitAsync`: the dev server's lifecycle, passed through from `HeftDevServer`. `StopReason` is `requested`, `signal`, `exited` or `timeout` (`Tamp.ServiceStopReason`), the same reason `service.stopped` carries, so a deliberate stop can be told from a failure without reading the exit code, which is non-zero after a kill ([#4](https://github.com/tamp-build/tamp-spfx/issues/4)).

### Changed

- Requires `Tamp.Heft.V1` 0.3.0 / `Tamp.Core` 1.18.0. `HeftDevServer` now runs on Tamp.Core's `ManagedProcess`, so inside a `tamp` run the dev server honours the build's cancellation (Ctrl+C, SIGTERM, SIGHUP) as well as the token passed to `Spfx.StartDevServerAsync`, emits `service.ready` / `service.stopped`, and is stopped by Tamp.Core's end-of-build backstop if a target doesn't dispose it: a server started in one target can serve later targets but never outlives the build. `SpfxDevServer` still owns no process state of its own; disposing it (once or several times, through either layer) stops the server once.
- The rest of the Tamp family (`Tamp.Sarif`, and the build script's `Tamp.NetCli.V10`, `Tamp.Components`, `Tamp.Components.NetCli.V10`) moves to 1.18.0 with `Tamp.Core`.
- `SpfxDebugUrl.Build` is unchanged and still matches `@microsoft/spfx-heft-plugins` 1.24.1 character for character.

## [0.2.0] — 2026-11-04

### Added

- `Spfx.StartDevServerAsync`: `heft start` through Tamp.Heft's `HeftDevServer`, returning an `SpfxDevServer` that builds SharePoint debug-page URLs, including Form Customizer new, edit and view pages, from the project's `serve.json` serve configurations ([#1](https://github.com/tamp-build/tamp-spfx/issues/1)).
- `SpfxDebugUrl.Build`: the debug-page URL, matching `@microsoft/spfx-heft-plugins` 1.24.1 character for character (verified against vectors the rig computed). Unlike the rig, it throws on an unknown configuration name or a `{tenantDomain}` placeholder with no tenant domain, rather than producing a wrong or unusable URL.
- `SpfxServeConfig`: `config/serve.json` (hostname / ipAddress, port, https, initialPage, serveConfigurations), read as the rig reads it.
- `Spfx.TrustDevCertificate`: `heft trust-dev-cert`.

### Changed

- Requires `Tamp.Heft.V1` 0.2.0. CI now uses the published package instead of building tamp-heft from source.

## [0.1.0] — 2026-10-31

### Added

- Initial release, verified against SharePoint Framework 1.24.0 (Heft toolchain).
- `Spfx.Build` / `Test` / `PackageSolution` / `Clean`: Heft verbs with `--production` on by default. Gulp-based projects are refused with an explanation.
- `SpfxProject.Load`: reads `package.json`, `config/package-solution.json` and `config/config.json` (comments and trailing commas allowed) and reports the toolchain, the SPFx version, the solution, externals, and every rig output location (`.sppkg`, `lint.sarif`, Cobertura, JUnit, dependency audit).
- `SpfxSolutionVersion` (4-part, numeric ordering, `FromSemVer`) and `PackageSolutionEditor.SetVersion`, a version stamp that changes only the version literals and is idempotent.
- `SppkgInspector`: reads the package for its digest, app manifest, permission requests, features, de-duplicated components (custom-script requirement, external scripts, dependencies), extension registrations and per-asset digests. It never extracts to disk, prohibits DTDs, and caps entry count and size.
- `SppkgPolicy`: the deploy gate (SPFX001–SPFX025), including a comparison against the deployed release's inspection; `SppkgPolicyResult.ThrowIfFailed`.
- `SppkgSarif`: SARIF 2.1.0 output with logical locations and stable subjects.
