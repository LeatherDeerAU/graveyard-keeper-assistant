# Install and update

**English** · [Русский](ru/INSTALL.md)

For manual installation and Setup on Steam Graveyard Keeper 1.407 we target [BepInEx 5.4.23.3](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.3). This guide covers **0.5.0**. Live Windows and Vortex validation are pending.

Quit the game. Back up saves, both KeeperAssistant folders and `BepInEx/config/local.keeper.loader.cfg`. If you need the game folder, open Steam → Properties → Installed Files → Browse. Use one installation method. If you have an older version, read [Update or remove](#update-or-remove) first.

## macOS

1. If needed, extract BepInEx **macOS x64** beside `Graveyard Keeper.app`. Apple Silicon needs Rosetta. Copy only `BepInEx/plugins/KeeperAssistant/KeeperAssistant.dll` from the mod ZIP to the same path under the game folder. Avoid replacing folders in Finder.
2. In Terminal type `cd `, drag the game folder into Terminal and press Return. Run this command every time you play.

```sh
sh ./run_bepinex.sh './Graveyard Keeper.app'
```

## Windows

If Vortex manages your game, skip to **Vortex ZIP**. For everyone else we recommend **Setup EXE**.

1. Run Setup, confirm the game folder and choose Install or Update. If detection fails, select `Graveyard Keeper.exe`.
2. Start through Steam, load a save copy and check **F8 → gear → About**.

Setup requires .NET Framework 4.8 and works offline. It adds BepInEx 5.4.23.3 x86 to a clean game and keeps a compatible loader.

The EXE is unsigned. Keep security enabled if Windows blocks it. Select Licenses or run Setup with `--licenses` to read the notices. The separate Third-Party Sources ZIP contains UnityDoorstop source code. You can skip it when installing.

**Manual ZIP** requires BepInEx 5 x86 even on 64-bit Windows. If needed, extract `BepInEx_win_x86_5.4.23.3.zip` beside the game EXE. Copy only `BepInEx/plugins/KeeperAssistant/KeeperAssistant.dll` from Manual to that path under the game folder.

**Vortex ZIP** testing requires the [Graveyard Keeper extension](https://www.nexusmods.com/site/mods/571) and BepInEx x86. If needed, choose **Install BepInEx 32-bit** in Mods. Import only the Vortex TEST archive and select Deploy. The regular ZIP can produce a second KeeperAssistant subfolder. Check for exactly one plugin under `BepInEx/plugins`. Use the manager for updates and removal. Keep Setup away from this installation.

## First launch

Load a save copy. Press **F8** (**Fn + F8** on some Macs). Open the gear → **About** to see your version and build. In Stock look up an item from your backpack. [Player guide](USAGE.md)

If the notebook stays hidden, check the DLL path, Keeper Assistant in `BepInEx/LogOutput.log` and `error` in `BepInEx/KeeperAssistant/loader-status.json`. The status may be from an earlier session. [Report a bug](USAGE.md#report-a-bug)

## Update or remove

- **Setup**. Quit the game, run the new installer, check both versions and choose Update. Setup recognizes older `KeeperLoader.dll` builds by their manifest and runtime checksum. Run the same installer to restore a missing DLL. Unrecognized files stay untouched.
- **Roll back in Setup** restores one previous plugin. Keep legacy `current.txt` and `runtime` to allow a return to the split format. Remove mod clears the plugin and its backup. Saves, settings, translations and shared BepInEx stay in place.
- **Manual**. Move old `KeeperLoader.dll` and `KeeperLoader.dll.manifest.json` outside `plugins` first. Replace just `KeeperAssistant.dll` to update. Move it out of `plugins` to disable. Restore the previous plugin files and data backup to roll back.
- Keep `user-state` with plans and chest names and `languages` with translations under `BepInEx/KeeperAssistant`. Check the version and your pinned goals after updating.

## Windows startup settings

The `[Startup]` section of `BepInEx/config/local.keeper.loader.cfg` has three experimental switches, all off by default. Restart after editing.

| Setting | Effect when `true` |
|---|---|
| `SkipPublisherLogos` | Jump from LogoScene to normal loading. Story cutscenes still play |
| `BoostInitialLoading` | Temporarily raise loading priority. Speedup is unconfirmed |
| `ProfileInitialLoading` | Record stages in `BepInEx/KeeperAssistant/startup/<UTC>.jsonl`. Nested intervals overlap. A timeout does not establish success. Switch off after measuring |
