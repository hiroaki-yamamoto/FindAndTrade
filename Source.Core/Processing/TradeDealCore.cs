using System;
using System.Collections.Generic;
using MGAutoSell.Filter;

namespace MGAutoSell.Processing
{
    /// <summary>
    /// Represents a RimWorld-independent tradeable item entry along with colony and trader stack quantities.
    /// </summary>
    /// <typeparam name="TTradeable">The tradeable row type.</typeparam>
    /// <typeparam name="TDef">The item definition key type.</typeparam>
    public readonly record struct TradeEntryCore<TTradeable, TDef>(
        TTradeable Tradeable,
        TDef ThingDef,
        int ColonyCount,
        int TraderCount);

    /// <summary>
    /// Provides pure, RimWorld-independent algorithms for partitioning stacks, collecting trade entries,
    /// evaluating rules into buy/sell orders, sorting junk items first, and extracting executed transfers.
    /// </summary>
    public static class TradeDealCore
    {
        /// <summary>
        /// Partitions <paramref name="source"/> into matching and non-matching lists in a single O(S) pass,
        /// allocating lists lazily only when elements exist for that partition.
        /// </summary>
        public static void PartitionStacks<T>(
            IReadOnlyList<T> source,
            Func<T, bool> predicate,
            out List<T> matched,
            out List<T> unmatched)
        {
            matched = null;
            unmatched = null;
            if (source == null || source.Count == 0 || predicate == null)
            {
                return;
            }

            for (int i = 0; i < source.Count; i++)
            {
                var stack = source[i];
                if (predicate(stack))
                {
                    matched ??= [];
                    matched.Add(stack);
                }
                else
                {
                    unmatched ??= [];
                    unmatched.Add(stack);
                }
            }
        }

        /// <summary>
        /// Partitions <paramref name="items"/> in-place so items matching <paramref name="isJunk"/> appear first
        /// while preserving relative order within both partitions.
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(C) single pass where C is the number of stacks, evaluating <paramref name="isJunk"/> once per item.
        /// Space Complexity: O(1) when already partitioned (e.g., no junk items); O(C) worst-case for non-junk buffer.
        /// </remarks>
        public static void SortJunkFirst<T>(List<T> items, Func<T, bool> isJunk)
        {
            if (items is not { Count: > 1 } || isJunk == null)
            {
                return;
            }

            int junkWriteIndex = 0;
            List<T> nonJunk = null;

            for (int i = 0; i < items.Count; i++)
            {
                var current = items[i];
                if (isJunk(current))
                {
                    if (nonJunk != null)
                    {
                        items[junkWriteIndex] = current;
                    }

                    junkWriteIndex++;
                }
                else
                {
                    nonJunk ??= new List<T>(items.Count - i);
                    nonJunk.Add(current);
                }
            }

            if (nonJunk == null || junkWriteIndex == 0)
            {
                return;
            }

            for (int i = 0; i < nonJunk.Count; i++)
            {
                items[junkWriteIndex + i] = nonJunk[i];
            }
        }

        /// <summary>
        /// Attempts to find any item in a tradeable's colony or trader collections that is not designated as junk.
        /// </summary>
        public static bool AnyThingNotJunk<TThing>(
            bool hasAnyThing,
            TThing anyThing,
            TThing firstThingTrader,
            IReadOnlyList<TThing> colonyThings,
            Func<TThing, bool> isJunk,
            out TThing item)
            where TThing : class
        {
            if (!hasAnyThing || anyThing == null)
            {
                item = null;
                return false;
            }

            item = anyThing;
            if (!isJunk(item))
            {
                return true;
            }

            item = firstThingTrader;
            if (item != null)
            {
                return true;
            }

            if (colonyThings != null)
            {
                for (int i = 0; i < colonyThings.Count; i++)
                {
                    var candidate = colonyThings[i];
                    if (candidate != null && !isJunk(candidate))
                    {
                        item = candidate;
                        return true;
                    }
                }
            }

            item = null;
            return false;
        }

        /// <summary>
        /// Partitions non-currency tradeables with non-zero transfer counts into bought (positive) and sold (negative) summary entries.
        /// </summary>
        public static void ExtractExecutedTransfers<TTradeable>(
            IReadOnlyList<TTradeable> allTradeables,
            Func<TTradeable, bool> isCurrency,
            Func<TTradeable, int> getTransferCount,
            Func<TTradeable, string> getLabel,
            out List<(string label, int count)> buy,
            out List<(string label, int count)> sell)
            where TTradeable : class
        {
            buy = [];
            sell = [];
            if (allTradeables == null)
            {
                return;
            }

            for (int i = 0; i < allTradeables.Count; i++)
            {
                var tradeable = allTradeables[i];
                if (tradeable == null || isCurrency(tradeable))
                {
                    continue;
                }

                int count = getTransferCount(tradeable);
                if (count == 0)
                {
                    continue;
                }

                string label = getLabel(tradeable) ?? string.Empty;
                if (count > 0)
                {
                    buy.Add((label, count));
                }
                else
                {
                    sell.Add((label, count));
                }
            }
        }

        /// <summary>
        /// Collects matching trade entries by inspecting every colony and trader stack and splitting mixed tradeables.
        /// </summary>
        public static List<TradeEntryCore<TTradeable, TDef>> CollectEntriesByScanningStacks<TTradeable, TThing, TDef>(
            IReadOnlyList<TTradeable> itemCache,
            Func<TTradeable, bool> isCurrency,
            Func<TTradeable, bool> hasExtraLabel,
            Func<TTradeable, IReadOnlyList<TThing>> getColonyStacks,
            Func<TTradeable, IReadOnlyList<TThing>> getTraderStacks,
            Func<TTradeable, TDef> getDef,
            Func<TTradeable, int> getColonyCount,
            Func<TTradeable, int> getTraderCount,
            Func<TThing, bool> stackMatcher,
            Func<TTradeable, List<TThing>, List<TThing>, TTradeable> splitTradeable,
            Action<TTradeable> onClaimedLabel)
            where TTradeable : class
        {
            return CollectEntriesByScanningStacks(
                itemCache,
                isCurrency,
                hasExtraLabel,
                getColonyStacks,
                getTraderStacks,
                getDef,
                getColonyCount,
                getTraderCount,
                stackMatcher,
                splitTradeable == null
                    ? null
                    : (tradeable, matchedColony, _, matchedTrader, _) => splitTradeable(tradeable, matchedColony, matchedTrader),
                onClaimedLabel);
        }

        /// <summary>
        /// Collects matching trade entries by inspecting every colony and trader stack in a single pass per stack
        /// and supplying both matched and unmatched partitions to <paramref name="splitTradeable"/>.
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(S) where S is the total number of stacks across <paramref name="itemCache"/>, evaluating
        /// <paramref name="stackMatcher"/> at most once per stack.
        /// </remarks>
        public static List<TradeEntryCore<TTradeable, TDef>> CollectEntriesByScanningStacks<TTradeable, TThing, TDef>(
            IReadOnlyList<TTradeable> itemCache,
            Func<TTradeable, bool> isCurrency,
            Func<TTradeable, bool> hasExtraLabel,
            Func<TTradeable, IReadOnlyList<TThing>> getColonyStacks,
            Func<TTradeable, IReadOnlyList<TThing>> getTraderStacks,
            Func<TTradeable, TDef> getDef,
            Func<TTradeable, int> getColonyCount,
            Func<TTradeable, int> getTraderCount,
            Func<TThing, bool> stackMatcher,
            Func<TTradeable, List<TThing>, List<TThing>, List<TThing>, List<TThing>, TTradeable> splitTradeable,
            Action<TTradeable> onClaimedLabel)
            where TTradeable : class
        {
            var items = new List<TradeEntryCore<TTradeable, TDef>>();
            if (itemCache == null || stackMatcher == null)
            {
                return items;
            }

            for (int i = 0; i < itemCache.Count; i++)
            {
                var tradeable = itemCache[i];
                if (tradeable == null || isCurrency(tradeable) || hasExtraLabel(tradeable))
                {
                    continue;
                }

                PartitionStacks(getColonyStacks(tradeable), stackMatcher, out var matchedColonyStacks, out var unmatchedColonyStacks);
                PartitionStacks(getTraderStacks(tradeable), stackMatcher, out var matchedTraderStacks, out var unmatchedTraderStacks);

                bool matchedColony = matchedColonyStacks is { Count: > 0 };
                bool unmatchedColony = unmatchedColonyStacks is { Count: > 0 };
                bool matchedTrader = matchedTraderStacks is { Count: > 0 };
                bool unmatchedTrader = unmatchedTraderStacks is { Count: > 0 };

                if (!matchedColony && !matchedTrader)
                {
                    continue;
                }

                if (!unmatchedColony && !unmatchedTrader)
                {
                    onClaimedLabel?.Invoke(tradeable);
                    items.Add(new TradeEntryCore<TTradeable, TDef>(
                        tradeable,
                        getDef(tradeable),
                        getColonyCount(tradeable),
                        getTraderCount(tradeable)));
                }
                else
                {
                    var claimedTradeable = splitTradeable(
                        tradeable,
                        matchedColonyStacks ?? [],
                        unmatchedColonyStacks ?? [],
                        matchedTraderStacks ?? [],
                        unmatchedTraderStacks ?? []);
                    onClaimedLabel?.Invoke(claimedTradeable);
                    items.Add(new TradeEntryCore<TTradeable, TDef>(
                        claimedTradeable,
                        getDef(claimedTradeable),
                        getColonyCount(claimedTradeable),
                        getTraderCount(claimedTradeable)));
                }
            }

            return items;
        }

        /// <summary>
        /// Collects matching trade entries by inspecting only the first non-junk item of each tradeable.
        /// </summary>
        public static List<TradeEntryCore<TTradeable, TDef>> CollectEntriesByFirstItem<TTradeable, TThing, TDef>(
            IReadOnlyList<TTradeable> itemCache,
            Func<TTradeable, bool> isCurrency,
            Func<TTradeable, (bool Found, TThing Item)> tryGetFirstNonJunk,
            Func<TThing, bool> itemMatcher,
            Func<TTradeable, TDef> getDef,
            Func<TTradeable, int> getColonyCount,
            Func<TTradeable, int> getTraderCount,
            Func<TTradeable, int> getJunkColonyCount)
            where TTradeable : class
        {
            var items = new List<TradeEntryCore<TTradeable, TDef>>();
            if (itemCache == null || itemMatcher == null)
            {
                return items;
            }

            for (int i = 0; i < itemCache.Count; i++)
            {
                var tradeable = itemCache[i];
                if (tradeable == null || isCurrency(tradeable))
                {
                    continue;
                }

                var (found, firstItem) = tryGetFirstNonJunk(tradeable);
                if (!found || !itemMatcher(firstItem))
                {
                    continue;
                }

                int colonyCount = Math.Max(0, getColonyCount(tradeable) - getJunkColonyCount(tradeable));
                items.Add(new TradeEntryCore<TTradeable, TDef>(
                    tradeable,
                    getDef(tradeable),
                    colonyCount,
                    getTraderCount(tradeable)));
            }

            return items;
        }

        /// <summary>
        /// Evaluates a single <paramref name="rule"/> against its matched <paramref name="items"/>, computing sell and buy
        /// quantities, updating <paramref name="aggregator"/> stock counts, removing claimed tradeables from
        /// <paramref name="itemCache"/>, and cleaning up unused labels.
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(E + M) where E is the number of matched trade entries and M is the number of non-tradeable map items.
        /// Space Complexity: O(E) for sell and buy order buffers.
        /// </remarks>
        public static void ProcessRuleEntries<TTradeable, TThing, TDef, TRule>(
            TRule rule,
            List<TradeEntryCore<TTradeable, TDef>> items,
            List<TTradeable> itemCache,
            IReadOnlyList<TThing> itemsOnMap,
            bool doBuy,
            ITradeInventoryAggregator<TRule, TDef> aggregator,
            ITradeOrderCalculator calculator,
            Dictionary<TTradeable, int> sellDictionary,
            Dictionary<TTradeable, int> buyDictionary,
            Dictionary<TTradeable, TRule> pairings,
            Func<TRule, TThing, bool> mapItemMatcher,
            Func<TThing, TDef> getThingDef,
            Func<TThing, int> getThingStackCount,
            Func<TRule, TradeEntryCore<TTradeable, TDef>, bool, bool> tradeContextMatcher,
            Action<TTradeable> onUnusedLabelRemoved = null,
            bool initializeRuleStockFromMatches = false)
            where TTradeable : class
            where TThing : class
            where TDef : class
            where TRule : class, ITradeRuleSpec
        {
            if (rule == null || items == null)
            {
                return;
            }

            tradeContextMatcher ??= static (_, _, _) => true;

            if (initializeRuleStockFromMatches)
            {
                InitializeRuleStock(
                    rule,
                    items,
                    itemsOnMap,
                    aggregator,
                    mapItemMatcher,
                    getThingDef,
                    getThingStackCount);
            }
            else if (rule.Aggregation == TradeRuleAggregation.Rule)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var entry = items[i];
                    aggregator.AddCount(rule, entry.ThingDef, entry.ColonyCount);
                }
            }

            bool allowSell = TradeRulePolicy.AllowsSell(rule.Mode, rule.Import, rule.Export);
            bool allowBuy = TradeRulePolicy.AllowsBuy(rule.Mode, rule.Import);

            var claimedTradeables = new HashSet<TTradeable>();
            var sellOrders = new List<(TTradeable Tradeable, int Count)>();

            if (allowSell)
            {
                int writeIdx = 0;

                for (int i = 0; i < items.Count; i++)
                {
                    var entry = items[i];
                    int currentStock = aggregator.GetCount(rule, entry.ThingDef);
                    if (currentStock > rule.Export && tradeContextMatcher(rule, entry, true))
                    {
                        int sellQty = calculator.CalculateSellQuantity(currentStock, rule.Export, entry.ColonyCount);
                        if (sellQty > 0)
                        {
                            aggregator.AddCount(rule, entry.ThingDef, -sellQty);
                            sellOrders.Add((entry.Tradeable, sellQty));
                            claimedTradeables.Add(entry.Tradeable);
                            pairings?.TryAdd(entry.Tradeable, rule);
                            continue;
                        }
                    }

                    items[writeIdx++] = entry;
                }

                if (writeIdx < items.Count)
                {
                    items.RemoveRange(writeIdx, items.Count - writeIdx);
                }

                if (claimedTradeables.Count > 0 && itemCache != null)
                {
                    itemCache.RemoveAll(claimedTradeables.Contains);
                }
            }

            for (int i = 0; i < sellOrders.Count; i++)
            {
                var (tradeable, count) = sellOrders[i];
                if (!sellDictionary.TryAdd(tradeable, count))
                {
                    sellDictionary[tradeable] += count;
                }
            }

            if (!initializeRuleStockFromMatches && itemsOnMap != null && mapItemMatcher != null)
            {
                for (int i = 0; i < itemsOnMap.Count; i++)
                {
                    var mapItem = itemsOnMap[i];
                    if (mapItem != null && mapItemMatcher(rule, mapItem))
                    {
                        aggregator.AddCount(rule, getThingDef(mapItem), getThingStackCount(mapItem));
                    }
                }
            }

            var buyOrders = new List<(TTradeable Tradeable, int Count)>();
            if (doBuy && allowBuy)
            {
                claimedTradeables.Clear();

                for (int i = 0; i < items.Count; i++)
                {
                    var entry = items[i];
                    int currentStock = aggregator.GetCount(rule, entry.ThingDef);
                    if (currentStock < rule.Import && tradeContextMatcher(rule, entry, false))
                    {
                        int buyQty = calculator.CalculateBuyQuantity(currentStock, rule.Import, entry.TraderCount);
                        if (buyQty > 0)
                        {
                            aggregator.AddCount(rule, entry.ThingDef, buyQty);
                            buyOrders.Add((entry.Tradeable, buyQty));
                            claimedTradeables.Add(entry.Tradeable);
                            pairings?.TryAdd(entry.Tradeable, rule);
                        }
                    }
                }

                if (claimedTradeables.Count > 0 && itemCache != null)
                {
                    itemCache.RemoveAll(claimedTradeables.Contains);
                }
            }

            for (int i = 0; i < buyOrders.Count; i++)
            {
                var (tradeable, count) = buyOrders[i];
                if (!buyDictionary.TryAdd(tradeable, count))
                {
                    buyDictionary[tradeable] += count;
                }
            }

            var soldOrBoughtTradeables = new HashSet<TTradeable>(sellOrders.Count + buyOrders.Count, ReferenceEqualityComparer.Instance);
            for (int s = 0; s < sellOrders.Count; s++)
            {
                soldOrBoughtTradeables.Add(sellOrders[s].Tradeable);
            }

            for (int b = 0; b < buyOrders.Count; b++)
            {
                soldOrBoughtTradeables.Add(buyOrders[b].Tradeable);
            }

            HashSet<TTradeable> itemCacheSet = null;
            for (int i = 0; i < items.Count; i++)
            {
                var candidate = items[i].Tradeable;
                if (soldOrBoughtTradeables.Contains(candidate))
                {
                    continue;
                }

                onUnusedLabelRemoved?.Invoke(candidate);
                if (itemCache != null)
                {
                    itemCacheSet ??= [.. itemCache];
                    if (itemCacheSet.Add(candidate))
                    {
                        itemCache.Add(candidate);
                    }
                }
            }
        }

        private static void InitializeRuleStock<TTradeable, TThing, TDef, TRule>(
            TRule rule,
            IReadOnlyList<TradeEntryCore<TTradeable, TDef>> items,
            IReadOnlyList<TThing> itemsOnMap,
            ITradeInventoryAggregator<TRule, TDef> aggregator,
            Func<TRule, TThing, bool> mapItemMatcher,
            Func<TThing, TDef> getThingDef,
            Func<TThing, int> getThingStackCount)
            where TThing : class
            where TDef : class
            where TRule : class, ITradeRuleSpec
        {
            if (rule.Aggregation == TradeRuleAggregation.Rule)
            {
                int totalCount = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    totalCount += items[i].ColonyCount;
                }

                if (itemsOnMap != null && mapItemMatcher != null)
                {
                    for (int i = 0; i < itemsOnMap.Count; i++)
                    {
                        var mapItem = itemsOnMap[i];
                        if (mapItem != null && mapItemMatcher(rule, mapItem))
                        {
                            totalCount += getThingStackCount(mapItem);
                        }
                    }
                }

                aggregator.TryAddInitialCount(rule, null, totalCount);
                return;
            }

            var initialByDef = new Dictionary<TDef, int>();
            for (int i = 0; i < items.Count; i++)
            {
                var entry = items[i];
                if (entry.ThingDef == null)
                {
                    continue;
                }

                if (initialByDef.TryGetValue(entry.ThingDef, out int existing))
                {
                    initialByDef[entry.ThingDef] = existing + entry.ColonyCount;
                }
                else
                {
                    initialByDef[entry.ThingDef] = entry.ColonyCount;
                }
            }

            if (itemsOnMap != null && mapItemMatcher != null)
            {
                for (int i = 0; i < itemsOnMap.Count; i++)
                {
                    var mapItem = itemsOnMap[i];
                    if (mapItem == null)
                    {
                        continue;
                    }

                    var def = getThingDef(mapItem);
                    if (def != null && mapItemMatcher(rule, mapItem))
                    {
                        int stackCount = getThingStackCount(mapItem);
                        if (initialByDef.TryGetValue(def, out int existing))
                        {
                            initialByDef[def] = existing + stackCount;
                        }
                        else
                        {
                            initialByDef[def] = stackCount;
                        }
                    }
                }
            }

            foreach (var (def, count) in initialByDef)
            {
                aggregator.TryAddInitialCount(rule, def, count);
            }
        }
    }
}
