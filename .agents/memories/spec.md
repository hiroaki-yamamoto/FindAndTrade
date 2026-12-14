---
id: spec
title: Find and Trade Mod Specification
description: Comprehensive technical and functional specification of the Find / Trade RimWorld mod, detailing automated trading rules, AI behavior, UI components, core architecture, and preset management.
type: project
scope: FindAndTrade
---

# Find / Trade Mod Specification

## 1. Overview & Identity

| Attribute | Details |
| :--- | :--- |
| **Mod Name** | Find / Trade (internally referenced as `MGAutoSell`) |
| **Package ID** | `Memegoddess.FindAndTrade` |
| **Author** | Hiroaki Yamamoto, Gemini, and Meme Goddess |
| **Supported Game Versions** | RimWorld 1.6, 1.7 |
| **Assemblies** | `MGFindAndTrade.Core.dll` (`Source.Core`, RimWorld-independent domain logic) and `MGFindAndTrade.dll` (`Source`, RimWorld/Harmony integration) |
| **Dependencies** | `brrainz.harmony` (Harmony), `Memegoddess.TDFindLib` (TD Find Library) |
| **Core Purpose** | Automates colony commerce by pairing advanced item filtering (`TD Find Library`) with customizable trade rules (Export, Import, Maintain), automated colonist barter AI, manual trade UI pre-filling, and cross-save preset management. |

---

## 2. Core Functional Concepts

### 2.1 Trade Rules & Modes
A **Trade Rule** (`TradeRule`) combines a search filter (`TradeQuerySearch`) with trading thresholds, an operational mode, and an aggregation scope:

- **Export Mode (`TradeMode.Export`)**:
  - Automatically sells matching colony items down to the specified export threshold (`Export`).
  - If `Export == 0` (`NoConfig` is true), all matching items are marked for liquidation.
  - Sells only if the visiting trader or trade ship has sufficient silver (balanced automatically).
- **Import Mode (`TradeMode.Import`)**:
  - Automatically purchases matching items from traders up to the target stock quantity (`Import`, must be `> 0`).
  - Purchases only if the colony has sufficient available silver.
- **Maintain Mode (`TradeMode.Maintain`)**:
  - Maintains inventory within a defined range: `[Import, Export]`.
  - Buys when colony stock drops below `Import`; sells when colony stock exceeds `Export`.
  - **Validity Rules (`TradeRulePolicy.IsInvalid`)**:
    - A rule is flagged invalid when `(Export > 0 && Import > 0 && Import > Export) || Import < 0 || Export < 0`.
    - In the UI (`TradeRuleDrawUtility`), the Export box is additionally flagged when `!AllowSell` (e.g., `Maintain` with `Import > 0` and `Export == 0`), and the Import box is flagged when `!AllowBuy` (e.g., `Import` or `Maintain` with `Import <= 0`).

### 2.2 Aggregation Modes (`TradeRuleAggregation`)
Rules can aggregate matched item quantities in two ways:
- **`ThingDef` (Per Item Def)**:
  - Thresholds apply individually to each unique `ThingDef` matching the rule.
  - Stock counts are scoped per `(TradeRule, ThingDef)` pair during trade execution so attribute-filtered rules (e.g., ingredient, quality, tainted status) only count stacks matching that rule rather than all stacks of the same `ThingDef`.
  - *Example*: A rule matching all raw vegetables will maintain 100 Potatoes, 100 Corn, and 100 Rice independently.
- **`Rule` (Total Rule Aggregate)**:
  - Thresholds apply to the combined sum of all items matching the rule across different `ThingDef`s.
  - *Example*: A rule matching recreational drugs will maintain a total combined pool of 50 units (e.g., 20 Beer + 30 Psychite Tea).

### 2.3 Direct Junk Designation
- Allows players to designate items on the map as **Junk** using the `Junk` designator (`Designator_AutoSell`, patched into the `Orders` category and `ReverseDesignatorDatabase`).
- **Eligibility**: Only items whose `ThingDef` is `EverHaulable` and has `Tradeability.Sellable` or `Tradeability.All` can be designated (`DomainHelpers.IsDefDesignatableAsJunk`).
- **Behavior**:
  - In the map sell preview (`CacheUtility.Cache`), junk items are extracted first via `ExtractJunkInto` before rule evaluation.
  - During trade execution (`TradeDealProcessor.DoTradeDeal`), junk-designated stacks (`MGDesignatorDefOf.MGAutoSell`) are excluded from rule evaluation and non-tradeable map stock, then added to `sellDictionary` **after** rule stack splitting (so `Tradeable.GetHashCode()` does not mutate while already keyed in `sellDictionary`). Before finishing `DoTradeDeal`, each tradeable's `thingsColony` list is partitioned junk-first (`SortColonyThingsJunkFirst`) so marked stacks are transferred first.

### 2.4 Automatic Trade Execution vs. Assisted Manual Trading
The mod supports two complementary workflows:
1. **Fully Autonomous Pawn AI (`WorkGiver_Barter` / `JobDriver_Barter`)**:
   - Colonists assigned to the `Warden` work type autonomously initiate trade interactions with arriving caravans or orbital trade ships (via `Building_CommsConsole`).
   - Skips colonists if `tradeRules` is empty (even when manually forced), or when `!forced && (!autoTrade || !autoTraderIDs.Contains(pawn.thingIDNumber))`.
   - Manually forcing a colonist to barter at a comms console clears currently passing ships from `comp.traders` so they can be re-traded.
   - Executes trade orders automatically without player intervention, sending a detailed recap letter (`TradeDealProcessor.DoLetter`).
2. **Semi-Automated Manual Trading (`DoTradeOnOpen` / `AddRuleLabelsToTradeUI`)**:
   - When the player manually opens the vanilla trade dialog (`Dialog_Trade`), `DoTradeOnOpen` immediately pre-populates purchase and sale transfer counts according to active rules.
   - If `Settings.rememberManualTrade` is enabled (default `true`) and `TradeSession.trader` implements `ILoadReferenceable`, the trader is recorded in `comp.traders` so autonomous colonists do not re-trade with them.
   - When `Settings.scanEveryStack` is enabled, `AddRuleLabelsToTradeUI` appends visual tags to matched `Tradeable` rows indicating which rule claimed the row (e.g., `- (Organs)`).

---

## 3. System Architecture & Component Design

### 3.1 Architecture Overview

```mermaid
flowchart TD
    subgraph UI ["User Interface Layer"]
        Tab["MainTabWindow_FindAndTrade\n(Find And Trade Tab)"]
        Editor["TradeRuleEditor\n(TD Find Lib Filter Editor)"]
        PresetsUI["Dialog_ManagePresets\n(Import / Export Dialog)"]
        VanillaTrade["Dialog_Trade\n(DoTradeOnOpen & AddRuleLabelsToTradeUI)"]
    end

    subgraph State ["Game Component, Lifecycle & Settings"]
        Comp["TradeRulesGameComp\n- tradeRules, traders, autoTrade\n- SellCache, SellerOverride, NextTradeRoute"]
        MapTracker["MapCacheTracker & Cleanup Patches\n(MapGenerated/Removed, Pawn/Ship Cleanup)"]
        Settings["Settings (ModSettings)\n- Performance, UI Toggles & Benchmark"]
        Storage["TradeRulePresetStorage\n- SaveData/TradeRulePresets\n- System Clipboard"]
    end

    subgraph Processing ["Trade Execution & Cache Adapters (Source)"]
        CacheUtil["CacheUtility\n- Map scanning & Valuation"]
        Processor["TradeDealProcessor\n- DoTrade, DoTradeShips, DoTradeDeal, DoLetter"]
        Services["Processing Services\n- TradeInventoryAggregator\n- TradeBudgetNormalizer"]
    end

    subgraph PureCore ["RimWorld-Independent Domain Core (Source.Core)"]
        CoreLogic["TradeDealCore, MapCacheCore,\nTradeOrderCalculator, TradeRulePolicy,\nTradeInventoryAggregatorCore,\nTradeBudgetNormalizerCore,\nTradeQueryEvaluator, PresetStorageCore,\nSettlementRoutingCore, TradeRouteCalculatorCore"]
    end

    subgraph AI ["Colonist AI Layer"]
        WorkGiver["WorkGiver_Barter\n(Warden Work Type)"]
        JobDriver["JobDriver_Barter\n(Toils: Goto -> Wait -> Trade)"]
    end

    Tab --> Comp
    Editor --> Comp
    PresetsUI --> Storage
    Storage --> Comp
    MapTracker --> Comp
    Comp --> CacheUtil
    WorkGiver --> JobDriver
    JobDriver --> Processor
    VanillaTrade --> Processor
    Processor --> Comp
    Processor --> Services
    CacheUtil --> CoreLogic
    Processor --> CoreLogic
    Services --> CoreLogic
    Storage --> CoreLogic
```

### 3.2 Key Classes and Responsibilities

| Class | Location | Primary Responsibility |
| :--- | :--- | :--- |
| `Mod` | `Source/Mod.cs` | Mod initialization, `PriceTypeRange` parser registration, Harmony patch application, settings registration. |
| `Settings` | `Source/Settings.cs` | Persisted mod settings (`scanEveryStack`, `rememberManualTrade`, `showAllMatchingItems`, `showQuantityInsteadOfLabel`, `colorRuleCountsOnWork`, `showMinMaxLabelWhereApplicable`, debug `MenuToOpen`), experimental `FF_Shuttles` flag, thread-safe `LabelSizeCache`, and Dev Mode benchmark UI. |
| `TradeRulesGameComp` | `Source/TradeRulesGameComp.cs` | Thread-safe game component managing persisted rules, processed traders, auto-trade toggles/pawn IDs, per-map `SellCache`, `SellerOverride`, `NextTradeRoute`, and round-robin cache refreshes. |
| `MapCacheTracker` | `Source/Caravans/MapCacheTracker.cs` | Map component registering newly generated maps into `TradeRulesGameComp` and cleaning up removed map state. |
| `TradeRule` | `Source/Filter/TradeRule.cs` | Data model for a single trade rule (`TradeQuerySearch`, `Import`, `Export`, `Enabled`, `Aggregation`, `Mode`), Scribe serialization, and deep cloning. |
| `TradeRulesGroup` | `Source/Filter/TradeRulesGroup.cs` | Ordered collection of trade rules inheriting `TD_Find_Lib.SearchGroupBase<TradeRule>`. |
| `TradeRuleEditor` | `Source/Filter/TradeRuleEditor.cs` | Revertable TD Find Library filter editor with `Ctrl+C`/`Ctrl+V` single-rule clipboard support and aggregation toggle. |
| `TradeDealProcessor` | `Source/TradeDealProcessor.cs` | Orchestrates automated trading (`DoTrade`, `DoTradeShips`, `DoTradeDeal`), grouped sessions (`StartGroupedTrading` / `EndGroupedTrading`), direct `Transferable.ForceTo` updates, and notification letters (`DoLetter`). |
| `TradeInventoryAggregator` / `TradeInventoryAggregatorCore` | `Source/Processing/` & `Source.Core/Processing/` | Thread-safe O(1) stock tracking across `ThingDef`, `(TradeRule, ThingDef)`, and `TradeRule` scopes for single and grouped multi-trader sessions. |
| `TradeOrderCalculator` | `Source.Core/Processing/TradeOrderCalculator.cs` | Pure O(1) buy/sell quantity, sell valuation, and rule count range calculations. |
| `TradeBudgetNormalizer` / `TradeBudgetNormalizerCore` | `Source/Processing/` & `Source.Core/Processing/` | O(1)-per-step tail order trimming (`NormalizeStep`, `CalculateTrimmedOrder`) to keep deals within colony and trader silver limits. |
| `TradeDealCore` / `MapCacheCore` | `Source.Core/Processing/` | RimWorld-independent O(N) stack partitioning, junk partitioning, rule evaluation, sell entry generation, and negotiator filtering algorithms. |
| `CacheUtility` | `Source/CacheUtility.cs` | Map item scanner, pricing calculator, potential item prototype cache, and per-stage benchmark timer. |
| `MainTabWindow_FindAndTrade` | `Source/MainTabWindow_FindAndTrade.cs` | Primary game tab displaying rules list, rule editor, auto-trade settings, and sell preview panel. |
| `TradeRulePresetStorage` / `PresetStorageCore` | `Source/Presets/` & `Source.Core/Presets/` | Thread-safe preset XML storage (`SaveData/TradeRulePresets`), file-name sanitization, ISO 8601 timestamp handling, and clipboard serialization. |
| `WorkGiver_Barter` / `JobDriver_Barter` | `Source/AI/` | Autonomous colonist scanner and job driver for visiting caravans and comms consoles. |
| `TradePawnCleanup` / `TradeShipCleanup` | `Source/HarmonyPatches/` | Cleans up despawned pawns (from `traders` and `SellerOverride`) and departing trade ships (from `traders`). |

---

## 4. Trade Execution Algorithm (`TradeDealProcessor` & `TradeDealCore`)

The transaction builder executes through structured evaluation stages:

```mermaid
flowchart TD
    Start["Start Trade Deal Evaluation"] --> Collect["Collect Tradeables & Accessible Non-Tradeable Map Stock (itemsOnMap)"]
    Collect --> RuleLoop["Iterate Enabled Rules (User Priority Order)"]

    subgraph RuleEval ["Rule Evaluation"]
        RuleLoop --> MatchFilter["Collect Matching Entries\n(Scan Every Stack & Split OR First Non-Junk Item)"]
        MatchFilter --> InitStock["Initialize Rule-Scoped Stock in Aggregator\n(Matched Colony Stacks + Matching itemsOnMap)"]
        InitStock --> CheckSell{"AllowsSell &\nStock > Export &\nTradeQueries match?"}
        CheckSell -- Yes --> QueueSell["Queue Sell Order & Decrement Stock"]
        CheckSell -- No --> CheckBuy
        QueueSell --> CheckBuy{"doBuy & AllowsBuy &\nStock < Import &\nTradeQueries match?"}
        CheckBuy -- Yes --> QueueBuy["Queue Buy Order & Increment Stock"]
        CheckBuy -- No --> CleanupUnused
        QueueBuy --> CleanupUnused["Clear Unused Labels & Return Untraded Split Tradeables"]
    end

    CleanupUnused --> DoneRules{"All Rules Evaluated?"}
    DoneRules -- No --> RuleLoop
    DoneRules -- Yes --> MarkJunk["Append Junk-Designated Colony Stacks to Sell Orders"]
    MarkJunk --> ApplyCounts["Apply Transfer Counts via Transferable.ForceTo\n& UpdateCurrencyCount"]
    ApplyCounts --> BalanceSilver["Balance Currency (TradeBudgetNormalizer.NormalizeStep)"]

    subgraph Normalization ["Balance & Safety"]
        BalanceSilver --> ColonyDeficit{"Colony Silver Deficit?"}
        ColonyDeficit -- Yes --> TrimBuys["Trim Tail Buy Order O(1)"]
        TrimBuys --> ColonyDeficit
        ColonyDeficit -- No --> TraderDeficit{"Trader Silver Deficit?"}
        TraderDeficit -- Yes --> TrimSells["Trim Tail Sell Order O(1)"]
        TrimSells --> TraderDeficit
        TraderDeficit -- No --> PartitionJunk["Partition Tradeable Colony Stacks Junk-First O(C)"]
    end

    PartitionJunk --> Execute{"Automated Execution?\nTryExecute Deal"}
    Execute -- Yes --> Notify["Dispatch Notification Letter (DoLetter)"]
    Execute -- No --> Done["Ready in Dialog_Trade / End Session"]
```

### 4.1 Stack Splitting (`scanEveryStack`)
- When enabled in settings, the mod inspects **every individual stack** in a `Tradeable` row against the rule in a single pass per stack (`CollectEntriesByScanningStacks`), rather than checking only the first non-junk item.
- If a pile contains mixed stacks (e.g., tainted vs. untainted apparel, different quality tiers, or different meal ingredients), the mod splits the `Tradeable` into matched and unmatched instances so only target stacks are bought or sold.
- If a split tradeable ends up with zero buy and zero sell quantity under a rule, its UI rule tag is removed and it is returned to `itemCache` so lower-priority rules can evaluate it.

### 4.2 Map Stock Inclusion & Grouped Sessions
- Accessible, unfogged map items not already represented in `TradeDeal.AllTradeables` (and not marked as junk) are collected into `itemsOnMap` and counted toward each rule's stock so colonists do not over-buy items already stored elsewhere on the map (e.g., hospital medicine).
- When trading with multiple orbital ships in one interaction (`DoTradeShips`), `StartGroupedTrading()` / `EndGroupedTrading()` preserves stock counts across ships without double-counting initial colony or map stock.

### 4.3 Over-Budget Normalization (`TradeBudgetNormalizer`)
- **Colony Protection**: Prevents colonists from buying items if colony silver is insufficient. Excess buy orders are trimmed from the tail of the order list in O(1) per step (lowest-priority rules first), updating `ITradeInventoryAggregator`.
- **Trader Protection**: Prevents selling more goods than the trader can afford in silver, trimming sell orders from the tail in O(1) per step so items are not sold for zero return.

---

## 5. User Interface & Controls

### 5.1 Main Tab Window (`MainTabWindow_FindAndTrade`)
Divided into two vertical panels:
- **Left Panel (Tabs)**:
  - **Rules Tab**: Displays all configured rules with drag-handle reordering, name, trash icon, edit button, enable/suspend toggle, Export input box, Mode switcher (`Export` / `Import` / `Maintain`, optionally showing stock counts or `min~max` ranges and hover item breakdown), and Import input box.
  - **Edit Tab**: Opens `TradeRuleEditor` allowing comprehensive filter setup using TD Find Library queries (Def, quality, hit points, ingredients, trade queries, stuff, etc.), aggregation mode toggling (`ThingDef` / `Rule`), and `Ctrl+C` / `Ctrl+V` single-rule clipboard copy/paste.
  - **Settings Tab**: Toggles `autoTrade` globally and lists free humanlike colonists capable of trading (sorted with Ideology leader first, then descending `TradePriceImprovement`), allowing users to designate specific negotiators.
- **Right Panel (Sell Panel)**:
  - Shows real-time preview of items queued for sale on the current map with icons, stack counts, unit prices, and total expected silver return.
  - Displays potential matching items for enabled buy rules when `showAllMatchingItems` is enabled.
  - Shows active negotiator with Social skill trade price improvement bonus; right-clicking the negotiator footer opens a menu to set a per-map `SellerOverride` or revert to `Auto`.

### 5.2 Presets Management Window (`Dialog_ManagePresets`)
- Accessible via the book icon in the title bar of the Rules tab.
- **Open Folder**: Opens the presets directory (`GenFilePaths.SaveDataFolderPath/TradeRulePresets`) in the OS file explorer.
- **Save**: Saves active rules to an XML file in the presets directory (prompts for confirmation before overwriting an existing preset).
- **List**: Displays saved presets with their `LastWriteTime` (`yyyy-MM-dd HH:mm`), sorted newest first.
- **Load (Replace)**: Replaces all active rules with preset contents (prompts for confirmation when active rules exist).
- **Load (Append)**: Appends cloned preset rules to existing rules.
- **Clipboard**: Export active rules to clipboard as Scribe XML, or import from clipboard (replaces active rules, prompting for confirmation when active rules exist).
- **Delete**: Deletes saved preset files with confirmation.
- **Isolation Guarantee**: Save-specific state (`autoTrade`, `autoTraderIDs`, `traders`, `SellerOverride`) is never stored in or modified by presets.

---

## 6. Mod Integrations & Extensibility

1. **TD Find Library (`Memegoddess.TDFindLib`)**:
   - Provides core item filtering logic and query builder UI.
   - Custom queries added by Find / Trade under `MGAutoSell_ThingQueryCategory`:
     - `MGAutoSell_Query_TradePriceAmount` (`TradeQueryPriceAmount`): Filter by unit trade currency price (`FloatRange`).
     - `MGAutoSell_Query_TradePrice` (`TradeQueryPrice`): Filter by price category (`PriceTypeRange` / `TradePriceRange`, defaulting to `Normal~Normal`).
     - `MGAutoSell_Query_TraderKind` (`TradeQueryTraderType`): Filter by trader kind, matched by `TraderKindDef.label` and deduplicated by label.
     - `MGAutoSell_Query_TraderOrbital` (`TradeQueryTraderOrbital`): Check whether the active trader is an orbital trade ship (`TraderKindDef.orbital`).
2. **RimWorld Ideology**:
   - Accounts for Ideological roles (Leader priority and icon) and social sell-price modifiers (`DrugSellPriceImprovement`, `AnimalProductsSellImprovement`, and humanlike pawn price factor `0.6f`).
3. **RimWorld Odyssey / Shuttles (Experimental `FF_Shuttles`, default `false`)**:
   - Contains scaffolding (`SettlementTracker`, `InProgressRoute`, `TradeRouteCalculator`, `SettlementTradeGizmo`, `ShuttleTradeGizmo`, `TradeRulesGameComp.NextTradeRoute`, and incomplete `JobDriver_ShuttleBarter` with Goto + Wait toils) to track opt-in settlements/shuttles and score routes by silver-to-fuel efficiency (`Backup`, `Low`, `Medium`, `High`).

---

## 7. Performance, Thread Safety & Caveats

- **Map Caching Interval**: Round-robin map inventory scanning (`CacheUtility.Cache`) is throttled to run every `2500 / Max(SellCache.Count, 1)` ticks. `MapCacheTracker` registers newly generated maps and removes stale map entries on `MapRemoved`.
- **Algorithmic Efficiency**:
  - Stack partitioning, junk extraction, junk-first ordering, and unused label cleanup operate in linear time (`O(N)` / `O(E + C)`), evaluating stack predicates once per stack.
  - Budget normalization trims tail orders in `O(1)` per step.
  - Benchmark median calculation (`StatisticsUtility.Median`) uses Introselect (`O(N)` expected, `O(N log N)` worst case).
  - Trade transfer counts are set directly via `Transferable.ForceTo` without reflection.
- **Thread Safety**: Shared caches and state (`TradeRulesGameComp`, `TradeInventoryAggregatorCore`, `SettlementDistanceCache`, `SettlementTracker`, `CacheUtility.itemCache`, `Settings.LabelSizeCache`, `AddRuleLabelsToTradeUI.ExtraLabels`, `TradeRulePresetStorage` Scribe operations, and lazy caches on `TradeQuerySearch`, `TradeRule`, `PriceTypeRange`, and `TradeQueryTraderType`) are guarded using synchronization locks, `ConcurrentDictionary`, `Interlocked`, `LazyInitializer`, or `volatile` publication.
- **Benchmarking Tool**: Includes an integrated profiler accessible in Dev Mode via Mod Settings to benchmark map item search, junk resolution, rule matching, trader selection, sell list generation, possible items resolution, per-rule quantities, and cache assembly.
- **Colonist Work Priority**: Automated bartering is classified under the `Warden` work type (`priorityInType = 90`). Colonists must have both `Talking` and `Manipulation` capacities enabled.
