# Reproducible releases

**English** · [Русский](ru/BUILD_RELEASE.md)

Run from the root of the tagged checkout. Release tags are `vX.Y.Z-rc.N` and `vX.Y.Z`. Both build from a fixed commit on `main` with the SDK pinned by [global.json](../global.json). The numeric base in the tag must match `KeeperLoader.ReleaseVersion`. [Development builds](BUILD.md) still use the split runtime and F9.

## Prepare a private reference kit

On the target platform, use a licensed copy of Steam 1.407 with BepInEx 5.4.23.3. On macOS use x64. On Windows use x86. Download [Refasmer CLI 2.0.3 from NuGet](https://www.nuget.org/packages/JetBrains.Refasmer.CliTool/2.0.3). The generator checks the original NuGet package against its pinned SHA-256. Set `KEEPER_GAME_ROOT` to the game directory and use a new directory inside `.cache`.

```sh
python3 scripts/reference_kit.py --game "$KEEPER_GAME_ROOT" --target macOS \
  --refasmer .cache/tools/refasmer.nupkg --output .cache/kits/macos
```

On Windows use PowerShell, `py -3`, `--game "$env:KEEPER_GAME_ROOT"` and `--target Windows`. The kit contains compile-time reference assemblies generated from the same installation. Refasmer keeps the complete metadata of `mscorlib` for Roslyn and trims the other libraries down to their public API and the metadata needed to compile against it. Assembly implementations are removed. Keep the entire kit, its extracted metadata, and the original libraries on authorized machines. Store the kit under restricted access and keep it out of Git, CI artifacts and releases. A clean host can compile offline using this kit and the pinned SDK without an installed game. The kit from a licensed installation is a required input.

## Build and compare two copies

```sh
python3 scripts/keeper.py package --tag v0.5.0 --target macOS \
  --references .cache/kits/macos --compare-game "$KEEPER_GAME_ROOT" \
  --output builds/candidate-macos
```

```powershell
py -3 scripts/keeper.py package --tag v0.5.0 --target Windows `
  --references .cache/kits/windows --compare-game "$env:KEEPER_GAME_ROOT" `
  --installer-deps .cache/installer --net48 .cache/net48-refs.zip `
  --output builds/candidate-windows
```

Use the [pinned installer inputs](../tools/installer/README.md) for Windows. Omit `--compare-game` on a clean host. Before a draft, compare the same tagged build on each target platform using the installed DLLs. The check compares the entire plugin including its embedded runtime. Each run builds in two separate source trees, uses normalized ZIP timestamps and file order, and compares all file hashes, including the unsigned Setup EXE. The output includes a build record and per-file SHA-256. `--previous` exercises archive update and rollback. `--legacy` additionally exercises Setup migration from an actual split ZIP. `--windows-trial` uses the macOS kit for a local Windows file-format check and marks the artifacts `UNVERIFIED`.

The [hosted workflow](../.github/workflows/check.yml) runs portable tests and [two independent installer fixture builds](../tools/installer/README.md#test-without-the-game) on Windows, macOS and Linux with a read-only token. The [manual candidate workflow](../.github/workflows/candidate.yml) targets the same tag on dedicated Windows and macOS release runners. It needs Python 3.12+, the `keeper-release` environment and runner-local `KEEPER_RELEASE_REFERENCES`, `KEEPER_GAME_ROOT`, and, for Windows, `KEEPER_INSTALLER_DEPS` and `KEEPER_NET48`. Optional previous archive paths are `KEEPER_PREVIOUS_PACKAGE` and `KEEPER_LEGACY_PACKAGE`. Dispatch the workflow on the tag only when uploading its candidate files to the private repository is authorized. The optional attestation step requires GitHub Artifact Attestations support for the repository.

## Validate in the game and prepare the draft

Follow the [game and installation checks](RELEASE.md) on save copies. On macOS use only the silent background sandbox. Collect separate diagnostic ZIPs after macOS launch, Windows launch from Setup, and launch after deploying through Vortex. Package hashes and the exact Git SHA must match. Keep the diagnostics local.

Record Windows and Vortex lifecycle checks in a local JSON file with keys `windows` and `vortex`. Each entry contains `artifactSha256`, `environment` describing the test OS and tooling, and a `passed` array. Use the exact test labels below. Record the Setup EXE hash for Windows and the tested Vortex ZIP hash for Vortex.

| Entry | Tests |
|---|---|
| `windows` | `install`, `existing-bepinex`, `migration`, `update`, `rollback`, `remove`, `saves`, `launch` |
| `vortex` | `deploy`, `launch`, `update`, `disable`, `purge`, `saves` |

```sh
python3 scripts/distribute.py --tag v0.5.0 \
  --macos builds/candidate-macos --windows builds/candidate-windows \
  --macos-report review/macos.zip --windows-report review/windows.zip --vortex-report review/vortex.zip \
  --lifecycle review/lifecycle.json --notes review/notes.md \
  --installer-deps .cache/installer --output builds/distribution
```

Use bilingual release notes. Before staging the draft, run `python3 scripts/upstream_sources.py .cache/installer/sources` or copy the already verified archives into the installer cache on the coordinator. The source lock pins BepInEx, BepInEx.Harmony, HarmonyX, MonoMod, MonoMod.Common, Mono.Cecil and UnityDoorstop by commit and SHA-256. The handoff includes an upstream source ZIP and its manifest. It omits upstream prebuilt test fixtures listed in the manifest. The original UnityDoorstop source ZIP stays paired with Setup. The command also stages SHA256SUMS, the build record and CycloneDX SBOM. The coordinator verifies every embedded Setup resource against the pinned inputs without executing the installer. The SBOM enumerates those bytes, including native UnityDoorstop `winhttp.dll`. The Nexus directory contains byte-identical assets and the static gallery from the tagged tree. The Vortex filename drops `TEST` after verification. Repeat the command with a fresh output directory and `--create-draft` using an authorized GitHub CLI session to create the draft. The command checks the remote tag and its ancestry on GitHub `main` and reports the state of Immutable Releases if the API exposes it. It selects the prerelease flag for an RC tag. If an upload stops partway through, rerun the workflow. It compares title, notes and every existing asset hash, then uploads only the missing files to the same draft.

When the GitHub workflow has attested the assets, pass `--attested` to verify every platform asset against the repository, workflow and commit before drafting. Keep repository settings and publication as separate maintainer actions. Verify the draft's downloaded assets against SHA256SUMS. Immutable Releases takes effect when the repository supports it, it is enabled, and a draft is published.

Alternatively use **Run workflow** on the tag in [Prepare GitHub draft and Nexus handoff](../.github/workflows/draft.yml). The dedicated coordinator needs Python and GitHub CLI, the pinned .NET SDK, the `keeper-release-draft` environment, and local inputs named in the workflow. Stage the tested files and evidence on that coordinator before dispatch. The workflow leaves the Nexus handoff on the coordinator and creates a GitHub draft.

## Authenticode

Sign a copy of the reproducible Setup on a Windows signing host with the maintainer's approved certificate. Use SHA-256 for the signature and a trusted RFC 3161 timestamp.

```powershell
signtool sign /sha1 $CertificateStoreThumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 $SignedSetup
signtool verify /pa /all /tw /v $SignedSetup
```

Keep the original unsigned file in the Windows build directory. Export the public signer certificate as a DER `.cer` and get its SHA-256 with `Get-FileHash -Algorithm SHA256 $SignerCertificate`. Test installation with the signed Setup and put its exact hash in the Windows lifecycle record.

To stage the signed copy, add `--signed-setup <signed.exe> --signer-sha256 <certificate-sha256>` on a Windows coordinator. Supply `--signtool <path>` if SignTool is outside PATH. The tool checks the publisher and RFC 3161 timestamp, verifies Windows trust, and confirms that the only changes from the reproducible build are Authenticode fields and the appended signature. GitHub and Nexus receive the same signed file. The build record includes both Setup hashes and the signer and timestamp certificate fingerprints. The GitHub build attestation continues to cover the reproducible unsigned input.

For the draft workflow, set the coordinator's local `KEEPER_SIGNED_SETUP` and `KEEPER_SETUP_SIGNER_SHA256`, and optionally `KEEPER_SIGNTOOL`. The workflow verifies an externally signed file. Signing takes place on the signing host, and the private key stays there.
