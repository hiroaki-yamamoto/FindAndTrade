using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using LudeonTK;
using MGAutoSell.Extensions;
using MGAutoSell.Filter;
using MGAutoSell.HarmonyPatches;
using MGAutoSell.Processing;
using MGAutoSell.Query;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace MGAutoSell
{
    /// <summary>
    /// Represents a tradeable item entry along with the quantities held by the colony and the trader.
    /// </summary>
    /// <param name="Tradeable">The underlying RimWorld <see cref="RimWorld.Tradeable"/> row.</param>
    /// <param name="ThingDef">The item definition of the tradeable.</param>
    /// <param name="ColonyCount">Quantity available from the colony.</param>
    /// <param name="TraderCount">Quantity available from the trader.</param>
    public record TradeEntry(Tradeable Tradeable, ThingDef ThingDef, int ColonyCount, int TraderCount);

    /// <summary>
    /// Represents a queued buy or sell order for a specific <see cref="RimWorld.Tradeable"/> and quantity.
    /// </summary>
    /// <param name="Tradeable">The target <see cref="RimWorld.Tradeable"/>.</param>
    /// <param name="Count">The quantity scheduled to be transferred.</param>
    public record SellItem(Tradeable Tradeable, int Count)
    {
        /// <summary>
        /// Gets or sets the target <see cref="RimWorld.Tradeable"/>.
        /// </summary>
        public Tradeable Tradeable { get; set; } = Tradeable;

        /// <summary>
        /// Gets or sets the quantity scheduled to be transferred.
        /// </summary>
        public int Count { get; set; } = Count;
    }

    /// <summary>
    /// Orchestrates automated trade deal evaluation, stack splitting, currency normalization, and summary notifications.
    /// </summary>
    /// <remarks>
    /// Delegates inventory tracking to <see cref="ITradeInventoryAggregator"/>, quantity math to
    /// <see cref="ITradeOrderCalculator"/>, and over-budget trimming to <see cref="ITradeBudgetNormalizer"/>
    /// in compliance with SOLID principles.
    /// </remarks>
    [StaticConstructorOnStartup]
    public static class TradeDealProcessor
    {
        private static volatile string _gray;
        private static string Gray => _gray ??= SafeGetGrayHex();

        private static volatile string _spent, _earned, _bought, _sold;
        private static string Spent => _spent ??= "MGAutoSell.Spent".Translate();
        private static string Earned => _earned ??= "MGAutoSell.Earned".Translate();
        private static string Bought => _bought ??= "MGAutoSell.Bought".Translate();
        private static string Sold => _sold ??= "MGAutoSell.Sold".Translate();

        private static string SafeGetGrayHex()
        {
            try
            {
                return ColorUtility.ToHtmlStringRGB(TradeUI.NoTradeColor);
            }
            catch
            {
                return "808080";
            }
        }

        private static volatile ITradeInventoryAggregator _inventoryAggregator = new TradeInventoryAggregator();
        private static volatile ITradeOrderCalculator _orderCalculator = TradeOrderCalculator.Instance;
        private static volatile ITradeBudgetNormalizer _budgetNormalizer = TradeBudgetNormalizer.Instance;

        /// <summary>
        /// Gets or sets the <see cref="ITradeInventoryAggregator"/> responsible for tracking item counts during trade sessions.
        /// </summary>
        public static ITradeInventoryAggregator InventoryAggregator
        {
            get => _inventoryAggregator;
            set => _inventoryAggregator = value;
        }

        /// <summary>
        /// Gets or sets the <see cref="ITradeOrderCalculator"/> responsible for calculating buy and sell quantities.
        /// </summary>
        public static ITradeOrderCalculator OrderCalculator
        {
            get => _orderCalculator;
            set => _orderCalculator = value;
        }

        /// <summary>
        /// Gets or sets the <see cref="ITradeBudgetNormalizer"/> responsible for trimming over-budget trade orders.
        /// </summary>
        public static ITradeBudgetNormalizer BudgetNormalizer
        {
            get => _budgetNormalizer;
            set => _budgetNormalizer = value;
        }

        /// <summary>
        /// Starts a grouped trading session across multiple traders (such as multiple passing orbital ships).
        /// </summary>
        public static void StartGroupedTrading()
        {
            if (!InventoryAggregator.StartGroupedSession())
            {
                Log.Error("Attempted to start a trading session while one is already running");
            }
        }

        /// <summary>
        /// Ends a grouped trading session and clears all session aggregations.
        /// </summary>
        public static void EndGroupedTrading()
        {
            if (!InventoryAggregator.EndGroupedSession())
            {
                Log.Error("Attempted to end a trading session while one is not running.");
            }
        }

        /// <summary>
        /// Development debug action that executes automated trades against all passing orbital ships on the current map.
        /// </summary>
        [DebugAction("FindAndTrade", "DoTrade")]
        public static void DEBUG_DoTrade()
        {
            var pawns = Find.CurrentMap.mapPawns.PawnsInFaction(Faction.OfPlayer);
            Pawn socialPawn = null;
            int bestSocial = int.MinValue;
            for (int i = 0; i < pawns.Count; i++)
            {
                var candidate = pawns[i];
                int level = candidate.skills?.GetSkill(SkillDefOf.Social)?.Level ?? int.MinValue;
                if (socialPawn == null || level > bestSocial)
                {
                    socialPawn = candidate;
                    bestSocial = level;
                }
            }

            var ships = Find.CurrentMap.passingShipManager.passingShips;

            StartGroupedTrading();
            try
            {
                foreach (var passingShip in ships)
                {
                    if (passingShip is not TradeShip tradeShip)
                    {
                        continue;
                    }

                    ExecuteSingleAutomatedTrade(tradeShip, socialPawn, recordTrader: false, breakOnUnexecuted: true);
                }
            }
            finally
            {
                EndGroupedTrading();
            }
        }

        /// <summary>
        /// Executes an automated trade session between <paramref name="socialPawn"/> and <paramref name="trader"/>.
        /// </summary>
        /// <param name="socialPawn">The colonist negotiator performing the trade.</param>
        /// <param name="trader">The visiting trader or settlement to trade with.</param>
        public static void DoTrade(Pawn socialPawn, ITrader trader)
        {
            if (trader is not { CanTradeNow: true })
            {
                return;
            }

            var comp = Current.Game.GetComponent<TradeRulesGameComp>();
            if (comp.ContainsTrader(trader))
            {
                return;
            }

            ExecuteSingleAutomatedTrade(trader, socialPawn, recordTrader: trader is ILoadReferenceable, breakOnUnexecuted: false, comp: comp);
        }

        /// <summary>
        /// Executes automated trade sessions with all untraded passing orbital trade ships on <paramref name="socialPawn"/>'s map.
        /// </summary>
        /// <param name="socialPawn">The colonist negotiator operating the comms console.</param>
        public static void DoTradeShips(Pawn socialPawn)
        {
            var comp = Current.Game.GetComponent<TradeRulesGameComp>();
            var passingShips = socialPawn.Map.passingShipManager.passingShips;
            if (passingShips == null || passingShips.Count == 0)
            {
                return;
            }

            var eligibleShips = new List<TradeShip>(passingShips.Count);
            for (int i = 0; i < passingShips.Count; i++)
            {
                if (passingShips[i] is TradeShip ship &&
                    !comp.ContainsTrader(ship) &&
                    socialPawn.CanTradeWith(ship.Faction, ((ITrader)ship).TraderKind))
                {
                    eligibleShips.Add(ship);
                }
            }

            if (eligibleShips.Count == 0)
            {
                return;
            }

            try
            {
                StartGroupedTrading();

                for (int i = 0; i < eligibleShips.Count; i++)
                {
                    var ship = eligibleShips[i];
                    ExecuteSingleAutomatedTrade(ship, socialPawn, recordTrader: true, breakOnUnexecuted: false, comp: comp);
                }
            }
            finally
            {
                EndGroupedTrading();
            }
        }

        /// <summary>
        /// Evaluates active trade rules against the given <paramref name="deal"/>, populating buy/sell transfer counts
        /// and balancing against available silver.
        /// </summary>
        /// <remarks>
        /// Time Complexity:
        /// - Map stock exclusions use a <see cref="HashSet{T}"/> of colony tradeable things in O(N + T) time instead of O(N * T) list removals.
        /// - Stack splitting partitions stacks in a single pass with lazy list creation instead of multiple <c>GroupBy</c>/<c>ToDictionary</c> calls.
        /// - Budget normalization trims from the end of the order list in O(1) time per step.
        /// </remarks>
        /// <param name="deal">The active RimWorld <see cref="TradeDeal"/> to populate.</param>
        /// <param name="doBuy">Whether buy orders should be evaluated in addition to sell orders.</param>
        public static void DoTradeDeal(TradeDeal deal, bool doBuy = true)
        {
            var map = TradeSession.playerNegotiator?.Map;
            if (map == null)
            {
                return;
            }

            var autoTrade = Current.Game.GetComponent<TradeRulesGameComp>();
            if (autoTrade?.tradeRules == null || autoTrade.tradeRules.Count == 0)
            {
                return;
            }

            var tradeables = deal?.AllTradeables;
            if (tradeables == null)
            {
                return;
            }

            InventoryAggregator.ClearIfNotGrouped();
            AddRuleLabelsToTradeUI.ExtraLabels.Clear();

            var itemCache = new List<Tradeable>(tradeables.Count);
            var colonyTradeableThings = new HashSet<Thing>();

            for (int i = 0; i < tradeables.Count; i++)
            {
                var tradeable = tradeables[i];
                if (tradeable.thingsColony != null)
                {
                    for (int c = 0; c < tradeable.thingsColony.Count; c++)
                    {
                        colonyTradeableThings.Add(tradeable.thingsColony[c]);
                    }
                }

                if (!tradeable.TraderWillTrade ||
                    tradeable.ThingDef == null ||
                    ((tradeable.thingsColony == null || tradeable.thingsColony.Count == 0) &&
                     (tradeable.thingsTrader == null || tradeable.thingsTrader.Count == 0)))
                {
                    continue;
                }

                itemCache.Add(tradeable);
            }

            if (itemCache.Count == 0)
            {
                return;
            }

            // Don't buy more medicine if there's literally heaps in the Hospital already...
            // Filter in O(N) using colonyTradeableThings HashSet instead of O(N * T) List.Remove.
            var junkDesignations = CacheUtility.BuildJunkDesignationSet(map);
            var allMapThings = map.listerThings.AllThings;
            var itemsOnMap = new List<Thing>();
            var playerFaction = Faction.OfPlayer;
            var zoneManager = map.zoneManager;
            var fogGrid = map.fogGrid;

            for (int i = 0; i < allMapThings.Count; i++)
            {
                var thing = allMapThings[i];
                if (thing == null ||
                    colonyTradeableThings.Contains(thing) ||
                    CacheUtility.IsDesignatedJunk(thing, junkDesignations))
                {
                    continue;
                }

                var pos = thing.Position;
                if ((!thing.IsForbidden(playerFaction) || zoneManager.ZoneAt(pos) != null) &&
                    (fogGrid == null || !fogGrid.IsFogged(pos)))
                {
                    itemsOnMap.Add(thing);
                }
            }

            var sellDictionary = new Dictionary<Tradeable, int>();
            var buyDictionary = new Dictionary<Tradeable, int>();

            var pairings = new Dictionary<Tradeable, TradeRule>();
            bool scanEveryStack = Mod.Settings?.scanEveryStack ?? true;

            foreach (var rule in autoTrade.tradeRules)
            {
                if (rule is not { Enabled: true } || rule.search?.Children?.queries == null || rule.search.Children.queries.Count == 0)
                {
                    continue;
                }

                var items = scanEveryStack
                    ? CollectEntriesByScanningStacks(
                        deal.AllTradeables,
                        itemCache,
                        rule,
                        stack => stack != null &&
                                 !CacheUtility.IsDesignatedJunk(stack, junkDesignations) &&
                                 rule.search.AppliesTo(stack, stack.Map ?? stack.MapHeld))
                    : CollectEntriesByFirstItem(
                        itemCache,
                        rule,
                        junkDesignations,
                        thing => thing != null && rule.search.AppliesTo(thing, thing.Map ?? thing.MapHeld));

                ProcessRuleEntries(
                    rule,
                    items,
                    itemCache,
                    itemsOnMap,
                    doBuy,
                    InventoryAggregator,
                    OrderCalculator,
                    sellDictionary,
                    buyDictionary,
                    pairings,
                    mapItemMatcher: static (r, m) => r.search.AppliesTo(m, m.Map ?? m.MapHeld),
                    tradeContextMatcher: (r, entry, action) =>
                        r.search.TradeQueries.Length == 0 ||
                        r.search.AppliesTo(new TradeContext(deal, entry.Tradeable, action)),
                    initializeRuleStockFromMatches: true);
            }

            // Add junk-designated stacks after rule splitting so Tradeable.GetHashCode() never changes while keyed in sellDictionary.
            for (int i = 0; i < tradeables.Count; i++)
            {
                var tradeable = tradeables[i];
                if (!tradeable.TraderWillTrade ||
                    tradeable.ThingDef == null ||
                    tradeable.thingsColony == null ||
                    tradeable.thingsColony.Count == 0)
                {
                    continue;
                }

                int junkTotal = 0;
                for (int c = 0; c < tradeable.thingsColony.Count; c++)
                {
                    var colonyThing = tradeable.thingsColony[c];
                    if (CacheUtility.IsDesignatedJunk(colonyThing, junkDesignations))
                    {
                        junkTotal += colonyThing.stackCount;
                    }
                }

                if (junkTotal > 0)
                {
                    if (!sellDictionary.TryAdd(tradeable, junkTotal))
                    {
                        int maxColony = tradeable.CountHeldBy(Transactor.Colony);
                        sellDictionary[tradeable] = Math.Min(maxColony, sellDictionary[tradeable] + junkTotal);
                    }
                }
            }

            foreach (var (tradeable, toSell) in sellDictionary)
            {
                SetTradeCount(tradeable, -toSell);
            }

            foreach (var (tradeable, toBuy) in buyDictionary)
            {
                SetTradeCount(tradeable, toBuy);
            }

            deal.UpdateCurrencyCount();
            AddRuleLabelsToTradeUI.TradeWindow?.Notify_CommonSearchChanged();

            // Buying too much: trim from the end of buyOrdersList (O(1) removal at tail)
            if (deal.CurrencyTradeable != null)
            {
                var buyOrdersList = new List<SellItem>(buyDictionary.Count);
                foreach (var (tradeable, count) in buyDictionary)
                {
                    buyOrdersList.Add(new SellItem(tradeable, count));
                }

                int colonyCurrency = deal.CurrencyTradeable.CountHeldBy(Transactor.Colony);
                while (buyOrdersList.Count > 0 &&
                       deal.CurrencyTradeable.CountToTransfer < 0 &&
                       -deal.CurrencyTradeable.CountToTransfer > colonyCurrency)
                {
                    int gap = -deal.CurrencyTradeable.CountToTransfer - colonyCurrency;
                    if (!BudgetNormalizer.NormalizeStep(buyOrdersList, pairings, gap, InventoryAggregator, SetTradeCount))
                    {
                        break;
                    }

                    deal.UpdateCurrencyCount();
                }

                // Selling too much: trim from the end of sellOrdersList (O(1) removal at tail)
                var sellOrdersList = new List<SellItem>(sellDictionary.Count);
                foreach (var (tradeable, count) in sellDictionary)
                {
                    sellOrdersList.Add(new SellItem(tradeable, count));
                }

                int traderCurrency = deal.CurrencyTradeable.CountHeldBy(Transactor.Trader);
                while (sellOrdersList.Count > 0 &&
                       deal.CurrencyTradeable.CountToTransfer > traderCurrency)
                {
                    int gap = deal.CurrencyTradeable.CountToTransfer - traderCurrency;
                    if (!BudgetNormalizer.NormalizeStep(sellOrdersList, pairings, gap, InventoryAggregator, SetTradeCount))
                    {
                        break;
                    }

                    deal.UpdateCurrencyCount();
                }
            }

            // Sell marked items first: sort in-place only when there are multiple colony stacks.
            for (int i = 0; i < deal.AllTradeables.Count; i++)
            {
                SortColonyThingsJunkFirst(deal.AllTradeables[i].thingsColony, junkDesignations);
            }
        }

        /// <summary>
        /// Evaluates a single <paramref name="rule"/> against its matched <paramref name="items"/>, computing sell and buy
        /// quantities, updating <paramref name="aggregator"/> stock counts, removing claimed tradeables from
        /// <paramref name="itemCache"/>, and cleaning up unused UI rule labels.
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(E + M) where E is the number of matched trade entries and M is the number of non-tradeable map items.
        /// Space Complexity: O(E) for sell and buy order buffers.
        /// </remarks>
        internal static void ProcessRuleEntries(
            TradeRule rule,
            List<TradeEntry> items,
            List<Tradeable> itemCache,
            IReadOnlyList<Thing> itemsOnMap,
            bool doBuy,
            ITradeInventoryAggregator aggregator,
            ITradeOrderCalculator calculator,
            Dictionary<Tradeable, int> sellDictionary,
            Dictionary<Tradeable, int> buyDictionary,
            Dictionary<Tradeable, TradeRule> pairings,
            Func<TradeRule, Thing, bool> mapItemMatcher = null,
            Func<TradeRule, TradeEntry, TradeAction, bool> tradeContextMatcher = null,
            bool initializeRuleStockFromMatches = false)
        {
            if (rule == null || items == null)
            {
                return;
            }

            mapItemMatcher ??= static (r, m) => r.search != null && r.search.AppliesTo(m, m.Map ?? m.MapHeld);

            var coreItems = new List<TradeEntryCore<Tradeable, ThingDef>>(items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i];
                coreItems.Add(new TradeEntryCore<Tradeable, ThingDef>(e.Tradeable, e.ThingDef, e.ColonyCount, e.TraderCount));
            }

            Func<TradeRule, TradeEntryCore<Tradeable, ThingDef>, bool, bool> coreContextMatcher = tradeContextMatcher == null
                ? null
                : (r, coreEntry, isSell) => tradeContextMatcher(
                    r,
                    new TradeEntry(coreEntry.Tradeable, coreEntry.ThingDef, coreEntry.ColonyCount, coreEntry.TraderCount),
                    isSell ? TradeAction.PlayerSells : TradeAction.PlayerBuys);

            TradeDealCore.ProcessRuleEntries(
                rule,
                coreItems,
                itemCache,
                itemsOnMap,
                doBuy,
                aggregator,
                calculator,
                sellDictionary,
                buyDictionary,
                pairings,
                mapItemMatcher,
                static m => m.def,
                static m => m.stackCount,
                coreContextMatcher,
                static candidate => AddRuleLabelsToTradeUI.ExtraLabels.TryRemove(candidate, out _),
                initializeRuleStockFromMatches);
        }

        /// <summary>
        /// Partitions <paramref name="colonyList"/> in-place so that items designated as junk appear before non-junk items.
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(C) where C is the number of stacks in <paramref name="colonyList"/> (or O(1) when C &lt;= 1).
        /// Space Complexity: O(1) when already partitioned; O(C) worst case.
        /// </remarks>
        internal static void SortColonyThingsJunkFirst(List<Thing> colonyList, HashSet<Thing> junkDesignations)
        {
            TradeDealCore.SortJunkFirst(
                colonyList,
                thing => CacheUtility.IsDesignatedJunk(thing, junkDesignations));
        }

        internal static List<TradeEntry> CollectEntriesByScanningStacks(
            List<Tradeable> allTradeables,
            IReadOnlyList<Tradeable> itemCache,
            TradeRule rule,
            Func<Thing, bool> stackMatcher = null)
        {
            if (itemCache == null || rule == null)
            {
                return [];
            }

            stackMatcher ??= stack => stack != null && rule.search.AppliesTo(stack, stack.Map ?? stack.MapHeld);
            string ruleTag = null;
            string ruleName = rule.search?.name ?? string.Empty;

            var coreEntries = TradeDealCore.CollectEntriesByScanningStacks<Tradeable, Thing, ThingDef>(
                itemCache,
                static t => t.IsCurrency,
                static t => AddRuleLabelsToTradeUI.ExtraLabels.ContainsKey(t),
                static t => t.thingsColony,
                static t => t.thingsTrader,
                static t => t.ThingDef,
                static t => t.CountHeldBy(Transactor.Colony),
                static t => t.CountHeldBy(Transactor.Trader),
                stackMatcher,
                (tradeable, matchedColonyStacks, unmatchedColonyStacks, matchedTraderStacks, unmatchedTraderStacks) =>
                {
                    var claimedTradeable = tradeable is Tradeable_Pawn
                        ? new Tradeable_Pawn()
                        : new Tradeable();
                    claimedTradeable.thingsColony = matchedColonyStacks;
                    claimedTradeable.thingsTrader = matchedTraderStacks;

                    tradeable.thingsColony = unmatchedColonyStacks;
                    tradeable.thingsTrader = unmatchedTraderStacks;

                    if (!claimedTradeable.HasAnyThing || !tradeable.HasAnyThing)
                    {
                        throw new InvalidOperationException("Empty tradeable produced while splitting stacks.");
                    }

                    allTradeables?.Add(claimedTradeable);
                    return claimedTradeable;
                },
                claimed =>
                {
                    ruleTag ??= $"<i><color=#{Gray}> - ({ruleName})</color></i>";
                    AddRuleLabelsToTradeUI.ExtraLabels[claimed] = ruleTag;
                });

            var result = new List<TradeEntry>(coreEntries.Count);
            for (int i = 0; i < coreEntries.Count; i++)
            {
                var e = coreEntries[i];
                result.Add(new TradeEntry(e.Tradeable, e.ThingDef, e.ColonyCount, e.TraderCount));
            }

            return result;
        }

        internal static List<TradeEntry> CollectEntriesByFirstItem(
            IReadOnlyList<Tradeable> itemCache,
            TradeRule rule,
            HashSet<Thing> junkSet = null,
            Func<Thing, bool> itemMatcher = null)
        {
            if (itemCache == null || rule == null)
            {
                return [];
            }

            itemMatcher ??= thing => rule.search.AppliesTo(thing);

            var coreEntries = TradeDealCore.CollectEntriesByFirstItem<Tradeable, Thing, ThingDef>(
                itemCache,
                static t => t.IsCurrency,
                t =>
                {
                    bool found = t.AnyThingNotJunk(out var thing, junkSet);
                    return (found, thing);
                },
                itemMatcher,
                static t => t.ThingDef,
                static t => t.CountHeldBy(Transactor.Colony),
                static t => t.CountHeldBy(Transactor.Trader),
                t =>
                {
                    if (junkSet == null || t.thingsColony == null)
                    {
                        return 0;
                    }

                    int junkCount = 0;
                    for (int c = 0; c < t.thingsColony.Count; c++)
                    {
                        var colonyThing = t.thingsColony[c];
                        if (CacheUtility.IsDesignatedJunk(colonyThing, junkSet))
                        {
                            junkCount += colonyThing.stackCount;
                        }
                    }

                    return junkCount;
                });

            var result = new List<TradeEntry>(coreEntries.Count);
            for (int i = 0; i < coreEntries.Count; i++)
            {
                var e = coreEntries[i];
                result.Add(new TradeEntry(e.Tradeable, e.ThingDef, e.ColonyCount, e.TraderCount));
            }

            return result;
        }

        /// <summary>
        /// Partitions a list of <see cref="Thing"/> stacks into matching and non-matching lists in a single O(S) pass,
        /// allocating lists lazily only when elements exist for that partition.
        /// </summary>
        internal static void PartitionStacks(
            IReadOnlyList<Thing> source,
            Func<Thing, bool> predicate,
            out List<Thing> matched,
            out List<Thing> unmatched)
        {
            TradeDealCore.PartitionStacks(source, predicate, out matched, out unmatched);
        }

        private static void ExecuteSingleAutomatedTrade(
            ITrader trader,
            Pawn socialPawn,
            bool recordTrader,
            bool breakOnUnexecuted,
            TradeRulesGameComp comp = null)
        {
            TradeSession.SetupWith(trader, socialPawn, false);
            var deal = TradeSession.deal;
            DoTradeDeal(deal);
            if (AddRuleLabelsToTradeUI.TradeWindow == null)
            {
                AddRuleLabelsToTradeUI.ExtraLabels.Clear();
            }

            if (recordTrader && comp != null)
            {
                comp.RecordTrader(trader);
            }

            int silver = deal.CurrencyTradeable.CountToTransfer;
            ExtractExecutedTransfers(deal.AllTradeables, out var buy, out var sell);

            if (buy.Count == 0 && sell.Count == 0)
            {
                return;
            }

            if (!deal.TryExecute(out bool actuallyTraded))
            {
                return;
            }

            if (breakOnUnexecuted && !actuallyTraded)
            {
                Debugger.Break();
            }

            DoLetter(trader, socialPawn, deal, socialPawn.Position, buy, sell, silver);
        }

        internal static void ExtractExecutedTransfers(
            IReadOnlyList<Tradeable> allTradeables,
            out List<(string label, int count)> buy,
            out List<(string label, int count)> sell)
        {
            TradeDealCore.ExtractExecutedTransfers(
                allTradeables,
                static t => t.IsCurrency,
                static t => t.CountToTransfer,
                static t => t.ThingDef?.label ?? t.ThingDef?.defName ?? string.Empty,
                out buy,
                out sell);
        }

        /// <summary>
        /// Sets the transfer count on <paramref name="tradeable"/> directly via <see cref="Transferable.ForceTo(int)"/>
        /// without reflection.
        /// </summary>
        internal static void SetTradeCount(Tradeable tradeable, int count)
        {
            tradeable?.ForceTo(count);
        }

        /// <summary>
        /// Dispatches an in-game notification letter summarizing items bought, items sold, and net silver transferred.
        /// </summary>
        /// <param name="trader">The trader involved in the transaction.</param>
        /// <param name="pawn">The colonist negotiator who completed the trade.</param>
        /// <param name="deal">The executed <see cref="TradeDeal"/>.</param>
        /// <param name="location">The map cell location for the letter target.</param>
        /// <param name="buy">List of purchased item labels and quantities.</param>
        /// <param name="sell">List of sold item labels and quantities.</param>
        /// <param name="silver">Net currency transfer count.</param>
        public static void DoLetter(
            ITrader trader,
            Pawn pawn,
            TradeDeal deal,
            IntVec3 location,
            List<(string label, int count)> buy,
            List<(string label, int count)> sell,
            int silver)
        {
            if (buy.Count == 0 && sell.Count == 0)
            {
                return;
            }

            string word = silver > 0 ? Earned : Spent;
            float absSilver = Math.Abs(silver);

            string buySection = FormatTransferSection(Bought, buy);
            string sellSection = FormatTransferSection(Sold, sell);

            string pawnName = pawn.Name.ToStringShort.Colorize(ColoredText.NameColor);
            var traderColor = (trader?.Faction?.PlayerRelationKind ?? FactionRelationKind.Neutral).GetColor();
            string traderName = trader?.TraderName?.Colorize(traderColor) ?? "someone".Colorize(Color.magenta);
            string silverLabel = absSilver.ToStringMoney().Colorize(ColoredText.CurrencyColor);

            var body = "MGAutoSell.Letter".Translate(
                pawnName,
                traderName,
                silverLabel,
                word,
                buySection,
                sellSection);

            var globalTargetInfo = new GlobalTargetInfo(location, pawn.Map);

            Find.LetterStack.ReceiveLetter(
                "MGAutoSell.LetterTitle".Translate(traderName),
                body,
                LetterDefOf.PositiveEvent,
                globalTargetInfo);
        }

        private static string FormatTransferSection(string title, IReadOnlyList<(string label, int count)> entries)
        {
            if (entries == null || entries.Count == 0)
            {
                return string.Empty;
            }

            var sb = new StringBuilder();
            sb.AppendLine(title.Colorize(ColoredText.TipSectionTitleColor));
            for (int i = 0; i < entries.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append('\n');
                }

                var (label, count) = entries[i];
                sb.Append("  ").Append(label).Append(" x").Append(Math.Abs(count));
            }

            return sb.ToString();
        }
    }
}
