# Offline sales rule audit

**English** · [Русский](README.ru.md)

Mono.Cecil and UnityPy read the installed game without executing game methods or changing game files, saves or mod settings. Reports go only to `-Output`, defaulting to `.cache/sales-audit` under the working directory. Output inside the game directory is blocked.

Use PowerShell 7, Python 3.12+ with UnityPy 1.25.4 and BepInEx with `Mono.Cecil.dll`. Set KEEPER_GAME_ROOT to your installation and run from the repository root.

```powershell
./tools/sales-audit/Run-Audit.ps1 `
  -GameRoot $env:KEEPER_GAME_ROOT `
  -PythonPath python
```

Supply the interpreter via `-PythonPath` and, if UnityPy lives separately, the dependency folder via `-Packages`.

Success requires exit code 0 **and** `complete` in `run-status.json`. A failed run records `failed`, so stale output cannot pass for current results.

| File | Contents |
|---|---|
| `audit-summary.json` | Coverage, SHA-256, array boundaries, conditions, special routes and limitations |
| `merchant-matrix.jsonl` | All exact IDs × VendorDefinition rows × tiers 1–3, each `eligible`, `rejected` or `conditional` with a reason |
| `item-routes.json` | Eligible and conditional buyers per item, plus separate tavern drinks, events and Inquisitor buffet routes |
| `vendor-definitions.json` | Vendor rules with exceptions and extra types |
| `schema.json`, `il-evidence.json` | Serialization fields and IL evidence |

Query the report without editing it.

```powershell
(Get-Content .cache/sales-audit/item-routes.json -Raw | ConvertFrom-Json) |
    Where-Object id -eq 'cup_beer:3'
```

Only the resource and DLL hashes in `audit.py` are supported. The tool extracts a fresh Cecil schema and requires the entire item sequence to end unambiguously at the known vendor boundary. Other versions or ambiguous reads fail. Recheck serialization and IL before updating the profile. A hash change alone is insufficient.

See [sales checks](../../docs/DATA.md#sales) for what needs in-game validation.
