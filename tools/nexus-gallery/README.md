# Nexus gallery in English and Russian

**English** · [Русский](README.ru.md)

[Finished galleries, images and PDF](../../docs/RELEASE.md#nexus-mods) are available after cloning. After installing dependencies run `node tools/nexus-gallery/verify.cjs docs/nexus`.

Deliver individual 1920 × 1080 JPEGs for Nexus Mods. Keep related actions together. Find a chest, then rename it. Find buyers, then compare prices. Follow the ink recipe through a batch and a shared estimate, ingredient availability and methods. Continue with world hints, quests, NPC search and controls. Finish with seven frames following the Astrologer’s request. Show the journal conversation once. Each slide should stand alone. Title it with the player benefit and caption the example using names and numbers visible in the frame.

The [manifest](gallery.json) defines order, copy and composition. When adding, removing or renaming a slide, update `gallery` for affected groups in the [screen map](../ui-review/capture/screen-map.json). `python3 scripts/keeper.py check` detects stale and missing IDs. The [source cover](cover-source.jpg) comes unchanged from the Russian draft dated December 11, 2026. Both languages use the illustration on the right. A separate local archive with SHA-256 preserves the old HTML and 14 JPEGs. Always build in a fresh directory.

## Recapture

Prepare the [capture tools](../ui-review/README.md), a save copy with honey at home, lentils in the garden and Adam at the potter’s wheel, and 2560 × 1440 resolution. The [cases](cases.json) set chest names, example batches and stock on the test copy. Capture RU and EN together. Run from the repository root.

On macOS use the silent background sandbox. Supply the save copy path or set KEEPER_QA_SAVE.

```sh
./keeper-qa --save /path/to/2.dat --single --cases tools/nexus-gallery/cases.json --width 2560 --height 1440 --strict --output review/nexus-run
```

On Windows set KEEPER_QA_SAVE to the save copy.

```powershell
./tools/ui-review/capture.ps1 --single --cases tools/nexus-gallery/cases.json --width 2560 --height 1440 --strict --output review/nexus-run
```

Check exit status and `review/nexus-run/compare.html`. Expect `frames.jsonl`, full PNGs and `-window` PNGs in `after`. Use a new directory for the next run.

## Build without the game

Use Node.js compatible with the sharp version in [package.json](package.json), plus Georgia and Arial fonts. The builder reads frames and gallery assets locally. It never publishes.

```sh
npm install --prefix tools/nexus-gallery
node tools/nexus-gallery/build.cjs review/nexus-run/after review/nexus-preview both
node tools/nexus-gallery/verify.cjs review/nexus-preview
```

For description, summary or HTML template changes only, run `node tools/nexus-gallery/build.cjs --from-jpegs docs/nexus review/nexus-copy both` then `node tools/nexus-gallery/verify.cjs review/nexus-copy`. This reuses the JPEGs without recompression. For changed image captions rebuild from frames.

You may supply a local archive root containing `originals/<version>/frames.jsonl` in place of `after`. Manifest `version` must match the loader's `ReleaseVersion`. For one language use a separate output directory and replace `both` with `ru` or `en`.

Each language directory contains `00.jpeg`, images under `gallery/`, `gallery-order.txt`, summary, BBCode and a standalone `nexus-draft.html`. Use ← and → to browse and click a slide to enlarge. Verification compares each JPEG with the embedded image.

## Before showing the gallery

- In `scene` and `frames` the frame key precedes top-left coordinates, width and height in pixels. The sixth field `screen` selects the full game frame. When changing saves, recheck coordinates and numbers in both languages.
- Check the entire honey marker is visible, the chest name matches in-game and in search, and the Adam frame includes the keeper, arrow and potter.
- Confirm wine quality and buyer. Compare overall shortfall and station stock in the estimate. On Witch Hill show both the character and pinned quest.
- Check the Astrologer’s two journal requests. The acid recipe should have one chaos solution available at the station, none carried and one on the laboratory shelf. Finish with a pinned goal for one vial.
- Review early thumbnails without the listing copy. Titles should convey the benefit. Inspect game labels at full size.
