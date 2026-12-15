# Open checks

**English** · [Русский](ru/TODO.md)

## Before release

- Check Setup upgrade and rollback, then test Vortex installation, update and disable separately. Match in-game and report versions.
- Install the [Mac ZIP](INSTALL.md#macos) in the Steam folder. Check restart, mouse and controller. Build and [check the same candidate on Windows](RELEASE.md).
- Complete the [audit](RELEASE.md#before-making-the-repository-public) before opening the repository. After uploading to Nexus verify the order and readability of all [22 slides](RELEASE.md#nexus-mods).

## In game

- **Storage.** On a second save and with DLC, check search, F7 and ingredients before and after opening a village chest. Return and switch slots. The smithy shelf address depends on placement when the room has no marker.
- **Mouse.** Click both lentil markers while scrolling. The [capture tool](../tools/ui-review/README.md#checking-labels-and-buttons) covered Enter and distinct chest IDs in RU and EN. Physical clicks still need testing.
- **Sales.** With a late DLC save, [compare prices with a shop](DATA.md#sales), check access to camp vendors and exercise the quantity slider.
- **Clarity.** Can players distinguish shortage from station access across beam qualities, scheduled visits from presence, and explain why a silver fillet is rejected? Find a way to get the first nails on a fresh save.
- **Demo.** Next time capture stack highlighting and marker removal after picking up honey.

## Deferred ideas

We tried personal notes and an alchemy journal. We are still considering how they fit a reference guide.

- **Notes.** How could day-specific plans and reminders for a save sit alongside quests?
- **Alchemy.** How could players record experiments without spoiling recipes for explorers, while others still get quick answers?
- **Workshop stock.** Find out whether players need minimum stock per zone beyond recipe requirements.
