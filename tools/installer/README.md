# Offline Windows setup

**English** · [Русский](README.ru.md)

Build from the repository root with Python 3.12+, .NET 10 SDK and a checked Windows ZIP. Save the original Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3 NuGet package as `.cache/net48-refs.zip`. Supply a local cache of [pinned inputs](dependencies.sha256). Setup and the builder have no download step.

- `bepwin.zip` is the original [BepInEx 5.4.23.3 x86 ZIP](https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.3/BepInEx_win_x86_5.4.23.3.zip). `beplicense` and `bepreadme.md` are its project license and README.
- `Doorstop-source.zip` is [UnityDoorstop 4.4.0](https://github.com/NeighTools/UnityDoorstop/archive/851712bfef21c90e01c951e024609e76716d55f9.zip) source for the unmodified LGPL winhttp.dll. Include its license and the BepHarmony, Harmony, HarmonyX, MonoMod and Cecil licenses. Find the exact packaged versions in the [source lock](source-lock.json). Keep this cache outside Git.

[Build the entire set in one command](../../docs/RELEASE.md). To repackage an existing regular Windows ZIP, choose an empty output directory.

```sh
python3 tools/installer/build.py builds/release/KeeperAssistant-0.5.0-Windows.zip --deps .cache/installer --output review/windows --legacy previous.zip
```

Omit `--legacy` without a previous split ZIP. Outputs include the standalone Setup EXE, Manual ZIP, Vortex TEST ZIP and Third-Party Sources ZIP with SHA-256 sidecars. Setup embeds individual BepInEx files and the mod. Licenses or `--licenses` displays offline instructions and notices. The builder reads the compiled EXE resources without executing it, checks their hashes and tests file operations on .NET 10 fixtures. Verify the unsigned WinForms EXE on Windows with .NET Framework 4.8 and security enabled.

Distribute the unmodified UnityDoorstop 4.4.0 archive as Third-Party Sources. For downloads, provide equivalent access to the source on the same page as Setup under [LGPL 2.1 § 4](https://www.gnu.org/licenses/old-licenses/lgpl-2.1.html#section4). Keep the pair together for each available release and on mirrors. For direct transfers include both files.

Setup runs as the current user. It validates the local x86 game and adds BepInEx only to a clean installation. It stops on conflicting loaders, duplicate plugins, links, known Vortex markers and unknown files at managed paths. Check the selected folder and close the game. Use one installation method throughout. Setup keeps one prior plugin in `BepInEx/KeeperAssistant/setup`. Restoring a split version also requires the retained runtime and marker. Repair restores a missing plugin with the matching installer. Back up and move an unrecognized DLL outside plugins before retrying.

Recovery covers caught I/O errors. After a power loss, back up any `.keeper-setup-*` folder, check the installed files and restore your external backup before playing. Keep saves, translations and user data separately. Test the Windows GUI, a real Steam launch and Vortex deployment, update, disable and removal before advertising support.

## Test without the game

Use Python 3.12+, the pinned .NET SDK, and Node.js. The first command retrieves only the public installer inputs and checks their SHA-256. The second runs offline from that cache.

```sh
python3 tools/installer/inputs.py --deps .cache/ci-setup/deps --net48 .cache/ci-setup/net48.nupkg --vortex-extension .cache/ci-setup/vortex.js
python3 tools/installer/smoke.py --deps .cache/ci-setup/deps --net48 .cache/ci-setup/net48.nupkg --vortex-extension .cache/ci-setup/vortex.js
```

[Portable checks](../../.github/workflows/check.yml) run both commands on GitHub-hosted Windows, macOS and Linux runners. The rehearsal builds Setup, the Manual ZIP and the Vortex test ZIP twice with a synthetic DLL, compares hashes and exercises the installer lifecycle on temporary folders. It checks Vortex 1.2.1 installer callbacks. The Windows job also invokes install and removal through the compiled Setup assembly under .NET Framework. Game launch, interactive Windows setup and Vortex client deployment are separate release checks.
