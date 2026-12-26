# Agent order replay on macOS

Run the capture from the Assistant checkout with a local Agent build, an Assistant runtime DLL, and a disposable `.dat`/`.info` save pair. Use an existing sandbox parent and a fresh report directory. Each manifest is a JSON array. Cases run in argument order, then in array order within each manifest.

```sh
export SDKROOT="$(xcrun --sdk macosx26.5 --show-sdk-path)"
./keeper-qa --single --strict --agent-plugin "$AGENT_DLL" \
  --assistant-loader "$LOADER_DLL" --after "$RUNTIME_DLL" \
  --save "$QA_COPY/25.dat" --sandbox-parent "$QA_TEMP" \
  --order-replay --cases "$FIRST_CASES" --cases "$NEXT_CASES" \
  --output "$REPORT"
```

The silent sandbox loads one copy of slot 25. Subsequent orders inherit the player position, stock, world and Agent state. Pick each case's expected inventory changes for its place in the sequence. For independent runs, run cases separately from copies of the initial save. Each `--save` value starts a fresh process with its own sandbox and initial slot, including when repeating an entire replay on another save.

Open `order-replay.json` for the stage results and initial save hashes. Each completed `<NN-id>/compare.html` links to its screenshots and order journal. Later failure stops that sequence and preserves reports for earlier cases. A stage has a 245-second execution deadline. `--recheck` takes one completed stage directory.

`--fast-order-waits` permits 2× speed during observed native crafting after an audit image has been captured. It uses Russian progress messages and verifies the active station each frame. It yields the normal rendered frames and restores 1× before subsequent observations and actions. The native macOS launcher must attest to an inactive, non-key, input-disabled window on the Cocoa main thread. Detected Unity key input or a failed Cocoa check disables acceleration and the timing audit records the checks, accelerated frames and real seconds. Preview, travel, button actions, stop/resume and the result are captured at their normal timing.

For the slot with a cooking station, an oven and initial apples and sticks, pair [the baking order](cases-orders/apple.json) with [chest errands](cases-errands/apples.json). Append [the raw-apple transfer](cases-errands/raw-apples-between-chests.json) to check a second line and a source reserve. Use [the crafting-permission replay](cases-errands/produce-baked-apples.json) on the initial slot before baking. [The stocked builder approach](cases-errands/approach-home-desk.json) checks that the player reaches the identified desk with no transfer or native menu.

[The mining errand](cases-errands/mine-ore-to-yard-chest.json) needs a known iron source, a usable pickaxe and an empty yard chest slot. It verifies at least one newly mined piece across the player's bag and chest, exactly one delivered, and a repeat that leaves energy and stock unchanged. [The 012 cellar replay](cases-errands/playtest012-cellar-water.json) uses the `playtest012/end` copy with two buckets and no portions of water.

Run the [resumed](cases-errands/playtest012-resume-cellar-delivery.json) and [cancelled](cases-errands/playtest012-cancel-cellar-delivery.json) cellar deliveries on separate copies of that starting slot. Both press Stop after observed movement and before any transfer. The resumed order delivers the agreed bucket once and verifies a no-op repeat. The cancelled order checks both inventories again after visible confirmation.

Run the garden cases on separate copies. [The no-ripe-plots preview](cases-garden/no-ripe-plots.json) uses an early garden with a known delivery chest. [The seed-shortage run](cases-garden/missing-seeds.json) needs naturally ripe beds and too few seeds to resow. [The harvest delivery](cases-garden/deliver-harvest.json) needs naturally ripe beds, seeds and free destination space. Each run observes the existing bed IDs and stock. Prepare the checkpoint through gameplay if it lacks those conditions.
