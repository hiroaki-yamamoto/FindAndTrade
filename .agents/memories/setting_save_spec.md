---
id: setting_save_spec
title: Setting Save/Load Specification
content: The specification for saving and loading settings and trade rule presets in this mod.
---

# Import/Export Specifications

- The import/export feature is structured so that trade rule configurations can be
  shared across different save files.
- **Storage Location**: Presets are stored as XML files in
  `Path.Combine(GenFilePaths.SaveDataFolderPath, "TradeRulePresets")`
  (overridable via `TradeRulePresetStorage.CustomPresetDirectory` for testing).
  `Dialog_ManagePresets` also provides an **Open Folder** button to open this directory.
- **Serialization Format**:
  - Saved preset files use RimWorld's standard `SafeSaver` + `Scribe_Deep` XML serialization
    (root element `TradeRulePreset`, child element `preset`).
  - Clipboard import/export uses `TD_Find_Lib.ScribeXmlFromString` XML serialization.
  - Because RimWorld's `ParseHelper` does not support `DateTime` directly, `TradeRulePreset.createdAt`
    is serialized as an ISO 8601 round-trip string (`"o"`, `CultureInfo.InvariantCulture`) and parsed
    with fallback strategies for legacy locale-dependent timestamps.
- **Preset Management**:
  - Users can save, overwrite (with confirmation), delete (with confirmation), and list multiple
    named presets sorted by `LastWriteTime` descending (newest first).
  - Saved presets can be loaded in either **Replace (Overwrite)** mode (with confirmation if active
    rules exist) or **Append** mode.
  - Clipboard import currently applies rules in **Replace (Overwrite)** mode (with confirmation if
    active rules exist).
  - File and clipboard Scribe operations are serialized with an internal lock for thread safety.
- **UI Access**: Available directly through the mod's in-game UI (`Dialog_ManagePresets`, opened via
  the book icon in the Rules tab header of `MainTabWindow_FindAndTrade`).

# Import/Export Targets

Each `TradeRulePreset` serializes:
- Preset metadata: `name` and `createdAt` (UTC ISO 8601 timestamp).
- Trade rule list (`rules`): all `TradeRule` entries in order, including for each rule:
  - Query search filter (`search`: `TradeQuerySearch` and all child queries/settings)
  - Trade quantities (`Import`, `Export`)
  - Operational mode (`Mode`: `Export`, `Import`, `Maintain`)
  - Aggregation scope (`Aggregation`: `ThingDef`, `Rule`)
  - Enabled/disabled state (`Enabled`)

> [!IMPORTANT]
> This mod does **not** import or export save-specific trading state:
> - Assigned/allowed autonomous negotiators (`autoTraderIDs`)
> - Global autonomous trading toggle (`autoTrade`)
> - Already-processed visiting traders (`traders`)
> - Per-map manual negotiator overrides (`SellerOverride`)
>
> **Reason**: Pawn, map, and visiting trader references depend on the specific save file and cannot be migrated across saves.

# Mod Settings Persistence (`Settings.ExposeData`)

Global mod settings (persisted independently of save files via `Verse.ModSettings`) save:
- `scanEveryStack` (default `true`)
- `showAllMatchingItems` (default `true`)
- `showQuantityInsteadOfLabel` (default `true`)
- `colorRuleCountsOnWork` (default `true`)
- `showMinMaxLabelWhereApplicable` (default `true`)
- `rememberManualTrade` (default `true`)
- `MenuToOpen` (Debug builds only)
