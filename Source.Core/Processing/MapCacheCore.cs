using System;
using System.Collections.Generic;
using MGAutoSell.Filter;
using MGAutoSell.Records;

namespace MGAutoSell.Processing
{
    /// <summary>
    /// Provides RimWorld-independent O(N) algorithms for map item partitioning, rule matching, sell entry calculation,
    /// rule count aggregation, potential item deduplication, and negotiator selection.
    /// </summary>
    public static class MapCacheCore
    {
        /// <summary>
        /// Extracts all items matching <paramref name="isJunk"/> from <paramref name="allItems"/> in-place in O(N) time.
        /// </summary>
        public static List<T> ExtractJunkItemsInPlace<T>(List<T> allItems, Func<T, bool> isJunk)
        {
            if (allItems == null || allItems.Count == 0 || isJunk == null)
            {
                return [];
            }

            var junk = new List<T>();
            int writeIndex = 0;

            for (int readIndex = 0; readIndex < allItems.Count; readIndex++)
            {
                var item = allItems[readIndex];
                if (isJunk(item))
                {
                    junk.Add(item);
                }
                else
                {
                    allItems[writeIndex++] = item;
                }
            }

            if (writeIndex < allItems.Count)
            {
                allItems.RemoveRange(writeIndex, allItems.Count - writeIndex);
            }

            return junk;
        }

        /// <summary>
        /// Extracts all items matching <paramref name="isJunk"/> from <paramref name="allItems"/> in-place
        /// and inserts them directly into <paramref name="thingDictionary"/> keyed by <paramref name="getDef"/>.
        /// </summary>
        public static void ExtractJunkInto<T, TDef>(
            List<T> allItems,
            Dictionary<TDef, List<T>> thingDictionary,
            Func<T, TDef> getDef,
            Func<T, bool> isJunk)
            where TDef : notnull
        {
            if (allItems == null || allItems.Count == 0 || thingDictionary == null || getDef == null || isJunk == null)
            {
                return;
            }

            int writeIndex = 0;
            for (int readIndex = 0; readIndex < allItems.Count; readIndex++)
            {
                var item = allItems[readIndex];
                if (isJunk(item))
                {
                    var def = getDef(item);
                    if (!thingDictionary.TryGetValue(def, out var list))
                    {
                        list = [];
                        thingDictionary[def] = list;
                    }

                    list.Add(item);
                }
                else
                {
                    allItems[writeIndex++] = item;
                }
            }

            if (writeIndex < allItems.Count)
            {
                allItems.RemoveRange(writeIndex, allItems.Count - writeIndex);
            }
        }

        /// <summary>
        /// Evaluates enabled <paramref name="rules"/> against <paramref name="allItems"/> in priority order,
        /// populating matched items per rule and aggregating sellable items by <typeparamref name="TDef"/>.
        /// </summary>
        public static Dictionary<TDef, int> DoRules<T, TDef, TRule>(
            List<T> allItems,
            IEnumerable<TRule> rules,
            ref Dictionary<TDef, List<T>> thingDictionary,
            ref Dictionary<TRule, List<T>> ruleDictionary,
            Func<T, TDef> getDef,
            Func<TRule, bool> hasQueries,
            Func<TRule, T, bool> itemMatcher,
            Func<TDef, bool> isSellable)
            where TDef : notnull
            where TRule : class, ITradeRuleSpec
        {
            var sellDictionary = new Dictionary<TDef, int>();
            if (allItems == null || allItems.Count == 0 || rules == null)
            {
                return sellDictionary;
            }

            thingDictionary ??= new Dictionary<TDef, List<T>>();
            ruleDictionary ??= new Dictionary<TRule, List<T>>();

            foreach (var rule in rules)
            {
                if (rule is not { Enabled: true } || (hasQueries != null && !hasQueries(rule)))
                {
                    continue;
                }

                List<T> matchedForRule = null;
                bool allowSell = TradeRulePolicy.AllowsSell(rule.Mode, rule.Import, rule.Export);
                int writeIndex = 0;

                for (int readIndex = 0; readIndex < allItems.Count; readIndex++)
                {
                    var item = allItems[readIndex];
                    if (!itemMatcher(rule, item))
                    {
                        if (allowSell)
                        {
                            allItems[writeIndex++] = item;
                        }

                        continue;
                    }

                    matchedForRule ??= [];
                    matchedForRule.Add(item);

                    if (!allowSell)
                    {
                        continue;
                    }

                    var def = getDef(item);
                    if (!isSellable(def))
                    {
                        matchedForRule.RemoveAt(matchedForRule.Count - 1);
                        allItems[writeIndex++] = item;
                        continue;
                    }

                    if (!thingDictionary.TryGetValue(def, out var defItems))
                    {
                        defItems = [];
                        thingDictionary[def] = defItems;
                    }

                    defItems.Add(item);
                    sellDictionary.TryAdd(def, rule.Export);
                }

                if (matchedForRule is { Count: > 0 })
                {
                    ruleDictionary[rule] = matchedForRule;
                }

                if (allowSell && writeIndex < allItems.Count)
                {
                    allItems.RemoveRange(writeIndex, allItems.Count - writeIndex);
                }
            }

            return sellDictionary;
        }

        /// <summary>
        /// Computes sorted sell preview entries from <paramref name="thingDictionary"/> and <paramref name="sellDictionary"/>,
        /// removing empty keys from <paramref name="thingDictionary"/>.
        /// </summary>
        public static List<TEntry> GetEntries<T, TDef, TEntry>(
            Dictionary<TDef, int> sellDictionary,
            Dictionary<TDef, List<T>> thingDictionary,
            ITradeOrderCalculator calculator,
            Func<T, float> unitPriceEvaluator,
            Func<T, int> getStackCount,
            Func<float, string> moneyFormatter,
            Func<TDef, int, ItemAndLabel<float>, ItemAndLabel<float>, TEntry> entryFactory,
            Func<TEntry, float> entryTotalSelector)
            where TDef : notnull
        {
            if (thingDictionary == null || thingDictionary.Count == 0)
            {
                return [];
            }

            var sellEntries = new List<TEntry>(thingDictionary.Count);
            var emptyKeys = new List<TDef>();

            foreach (var (def, items) in thingDictionary)
            {
                if (items == null || items.Count == 0)
                {
                    emptyKeys.Add(def);
                    continue;
                }

                float priceTotal = 0f;
                int itemsTotal = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    int stackCount = getStackCount(item);
                    priceTotal += unitPriceEvaluator(item) * stackCount;
                    itemsTotal += stackCount;
                }

                int sellDown = sellDictionary != null && sellDictionary.TryGetValue(def, out int exportLimit)
                    ? exportLimit
                    : 0;

                if (!calculator.TryCalculateSellValuation(
                        priceTotal,
                        itemsTotal,
                        sellDown,
                        out int sellableCount,
                        out float roundedTotal,
                        out float unitPrice))
                {
                    continue;
                }

                var total = new ItemAndLabel<float>(roundedTotal, moneyFormatter(roundedTotal));
                var pricePerItem = new ItemAndLabel<float>(unitPrice, moneyFormatter(unitPrice));
                sellEntries.Add(entryFactory(def, sellableCount, total, pricePerItem));
            }

            for (int i = 0; i < emptyKeys.Count; i++)
            {
                thingDictionary.Remove(emptyKeys[i]);
            }

            sellEntries.Sort((a, b) => entryTotalSelector(b).CompareTo(entryTotalSelector(a)));
            return sellEntries;
        }

        /// <summary>
        /// Computes rule usage statistics (grouped counts and min/max ranges) for each rule in <paramref name="ruleDictionary"/>.
        /// </summary>
        public static Dictionary<TRule, TUsage> GetRuleCounts<T, TDef, TRule, TRecord, TUsage>(
            Dictionary<TRule, List<T>> ruleDictionary,
            ITradeOrderCalculator calculator,
            Func<T, TDef> getDef,
            Func<T, int> getStackCount,
            Func<TDef, int, TRecord> recordFactory,
            Func<List<TRecord>, (ItemAndLabel<int> min, ItemAndLabel<int> max), TUsage> usageFactory)
            where TRule : class, ITradeRuleSpec
            where TDef : notnull
            where TRecord : ICountEntry
        {
            if (ruleDictionary == null || ruleDictionary.Count == 0)
            {
                return [];
            }

            var result = new Dictionary<TRule, TUsage>(ruleDictionary.Count);
            var countsByDef = new Dictionary<TDef, int>();

            foreach (var (rule, items) in ruleDictionary)
            {
                if (items == null || items.Count == 0)
                {
                    continue;
                }

                countsByDef.Clear();
                int totalCount = 0;

                for (int i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    int stackCount = getStackCount(item);
                    totalCount += stackCount;

                    var def = getDef(item);
                    if (countsByDef.TryGetValue(def, out int existing))
                    {
                        countsByDef[def] = existing + stackCount;
                    }
                    else
                    {
                        countsByDef[def] = stackCount;
                    }
                }

                if (totalCount <= 0)
                {
                    continue;
                }

                var grouped = new List<TRecord>(countsByDef.Count);
                foreach (var (def, count) in countsByDef)
                {
                    grouped.Add(recordFactory(def, count));
                }

                var (min, max) = calculator.CalculateRuleRange(rule.Aggregation, (IReadOnlyList<ICountEntry>)grouped, totalCount);
                if (max <= 0)
                {
                    continue;
                }

                var range = (new ItemAndLabel<int>(min, "x" + min), new ItemAndLabel<int>(max, "x" + max));
                result[rule] = usageFactory(grouped, range);
            }

            return result;
        }

        /// <summary>
        /// Evaluates cached prototype items against a predicate, returning matched definitions and compacting out items
        /// that throw exceptions during evaluation.
        /// </summary>
        public static List<TDef> GetPossibleItems<T, TDef>(
            List<T> itemCache,
            Func<T, bool> matches,
            Func<T, TDef> getDef,
            Action<T, Exception> onItemError = null)
        {
            if (itemCache == null || matches == null || getDef == null)
            {
                return [];
            }

            var possibleItems = new List<TDef>();
            int writeIndex = 0;

            for (int readIndex = 0; readIndex < itemCache.Count; readIndex++)
            {
                var candidate = itemCache[readIndex];
                try
                {
                    if (matches(candidate))
                    {
                        possibleItems.Add(getDef(candidate));
                    }

                    itemCache[writeIndex++] = candidate;
                }
                catch (Exception ex)
                {
                    onItemError?.Invoke(candidate, ex);
                }
            }

            if (writeIndex < itemCache.Count)
            {
                itemCache.RemoveRange(writeIndex, itemCache.Count - writeIndex);
            }

            return possibleItems;
        }

        /// <summary>
        /// Resolves a deduplicated list of potential buyable items across enabled buy rules, excluding defs in <paramref name="soldDefs"/>.
        /// </summary>
        public static List<TPotential> GetPossibleItemsList<TRule, TDef, TPotential>(
            IReadOnlyList<TRule> rules,
            HashSet<TDef> soldDefs,
            Func<TRule, IReadOnlyList<TDef>> getPossibleDefs,
            Func<TRule, string> getRuleName,
            Func<TDef, string, TPotential> potentialFactory)
            where TRule : class, ITradeRuleSpec
        {
            if (rules == null || rules.Count == 0)
            {
                return [];
            }

            var seen = new HashSet<TPotential>();
            var potentialItems = new List<TPotential>();

            for (int i = 0; i < rules.Count; i++)
            {
                var rule = rules[i];
                if (rule is not { Enabled: true } || !TradeRulePolicy.AllowsBuy(rule.Mode, rule.Import))
                {
                    continue;
                }

                var possibleDefs = getPossibleDefs(rule);
                if (possibleDefs == null || possibleDefs.Count == 0)
                {
                    continue;
                }

                string formattedRuleName = $"<i>({getRuleName(rule)})</i>";
                for (int j = 0; j < possibleDefs.Count; j++)
                {
                    var def = possibleDefs[j];
                    if (soldDefs != null && soldDefs.Contains(def))
                    {
                        continue;
                    }

                    var candidate = potentialFactory(def, formattedRuleName);
                    if (seen.Add(candidate))
                    {
                        potentialItems.Add(candidate);
                    }
                }
            }

            return potentialItems;
        }

        /// <summary>
        /// Filters candidate traders to those whose ID is contained in <paramref name="autoTraderIDs"/> when <paramref name="autoTrade"/> is enabled,
        /// falling back to the original list if no allowed traders match.
        /// </summary>
        public static List<TRecord> FilterAllowedTraders<TRecord>(
            List<TRecord> traders,
            bool autoTrade,
            HashSet<int> autoTraderIDs,
            Func<TRecord, int?> getPawnId)
        {
            if (traders == null || traders.Count == 0 || !autoTrade || autoTraderIDs == null || autoTraderIDs.Count == 0)
            {
                return traders ?? [];
            }

            var allowedTraders = new List<TRecord>(traders.Count);
            for (int i = 0; i < traders.Count; i++)
            {
                var candidate = traders[i];
                int? pawnId = candidate != null ? getPawnId(candidate) : null;
                if (pawnId.HasValue && autoTraderIDs.Contains(pawnId.Value))
                {
                    allowedTraders.Add(candidate);
                }
            }

            return allowedTraders.Count > 0 ? allowedTraders : traders;
        }

        /// <summary>
        /// Selects the negotiator with the highest improvement score from <paramref name="traders"/>.
        /// </summary>
        public static TPawn SelectBestNegotiator<TRecord, TPawn>(
            IReadOnlyList<TRecord> traders,
            Func<TRecord, float> getImprovement,
            Func<TRecord, TPawn> getPawn)
            where TPawn : class
        {
            if (traders == null || traders.Count == 0)
            {
                return null;
            }

            var best = traders[0];
            float bestImprovement = getImprovement(best);
            for (int i = 1; i < traders.Count; i++)
            {
                float candidateImprovement = getImprovement(traders[i]);
                if (candidateImprovement > bestImprovement)
                {
                    best = traders[i];
                    bestImprovement = candidateImprovement;
                }
            }

            return getPawn(best);
        }

        /// <summary>
        /// Sums entry silver values and rounds to the nearest whole number.
        /// </summary>
        public static float CalculateTotalSilver<TEntry>(IReadOnlyList<TEntry> entries, Func<TEntry, float> getTotalValue)
        {
            if (entries == null || entries.Count == 0)
            {
                return 0f;
            }

            float rawTotalSilver = 0f;
            for (int i = 0; i < entries.Count; i++)
            {
                rawTotalSilver += getTotalValue(entries[i]);
            }

            return (float)Math.Round(rawTotalSilver, 0);
        }
    }
}
