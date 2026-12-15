# Add a notebook language

**English** · [Русский](README.ru.md)

1. Copy the [English dictionary](en.template.json). Name your copy after the language code from Graveyard Keeper settings, for instance `fr.json` for French. Start with the two lines below.
2. Translate the values on the right. IDs on the left connect text to screens. Preserve placeholders such as `{0}` and `{1}`. You can reorder them. Save as UTF-8.
3. In the game folder, create `languages` under `BepInEx/KeeperAssistant/` and copy in the file, for example `languages/fr.json`.
4. Restart, select French in the game and press F8 if the notebook is folded. Look for “Objectifs” in Now. Pin a recipe that lacks three units of a material at the station. Place those units in a distant chest. Fold the notebook and expand the overlay goal. Look for “Prendre 3” below the material.

```json
{
  "goals.title": "Objectifs",
  "goals.takeN": "Prendre {0}"
}
```

Each string falls back from the regional pack to the language pack, then the built-in dictionary. For `fr-CA` this means `fr-CA.json`, `fr.json`, then English. Russian uses its own base. Omit untranslated entries. Unknown keys generate a warning and are skipped. Empty strings, duplicate keys, invalid JSON or wrong placeholders disable that file. Search the BepInEx log for its filename.

The template covers UI, hints, quest help and original dialogue summaries. Item names and dialogue for Gerry, Rosa and others use keys in the installed game’s localization. External packs translate the summaries and UI. Check long text on the overlay, quest card and recipe methods at 100% and 200%.

### Check a file in your checkout

Without the game, run `python3 scripts/keeper.py check --suite LanguagePackTests`. Each file gets counts for present, missing and English-identical strings. Matching English may be correct.

On Windows with the game installed, run from the project root using your file path.

```powershell
./scripts/windows/LanguagePack.ps1 -Check ./translations/fr.json
```

The check uses the mod’s dictionary loader and counts supplied and fallback keys. Unchanged English template text counts as supplied. After adding new UI strings regenerate the template from source.

```powershell
./scripts/windows/LanguagePack.ps1 -Export ./translations/en.template.json
```
