using System;
using System.Collections.Generic;

namespace MGAutoSell.Caravans
{
    /// <summary>
    /// Thread-safe cache and filter for computing inter-tile distances from maps to settlements.
    /// </summary>
    /// <typeparam name="TMap">The origin map key type.</typeparam>
    /// <typeparam name="TSettlement">The destination settlement key type.</typeparam>
    public sealed class SettlementDistanceCache<TMap, TSettlement>
        where TMap : class
        where TSettlement : class
    {
        private readonly object _syncRoot = new();
        private readonly Dictionary<(TMap Map, TSettlement Settlement), float> _cache = new();

        /// <summary>
        /// Computes or retrieves cached distances from <paramref name="map"/> to eligible settlements in <paramref name="settlements"/>.
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(S) single pass over <paramref name="settlements"/>.
        /// Space Complexity: O(K) where K is the number of eligible settlements within range.
        /// </remarks>
        public Dictionary<TSettlement, float> GetDistances(
            TMap map,
            IEnumerable<TSettlement> settlements,
            Func<TMap, TSettlement, float> distanceCalculator,
            Predicate<TSettlement> settlementPredicate = null,
            Func<TSettlement, bool> canTradeWith = null,
            Func<TSettlement, float> maxDistanceForSettlement = null)
        {
            var distances = new Dictionary<TSettlement, float>();
            if (map == null || settlements == null || distanceCalculator == null)
            {
                return distances;
            }

            foreach (var settlement in settlements)
            {
                if (settlement == null)
                {
                    continue;
                }

                if (settlementPredicate != null && settlementPredicate(settlement))
                {
                    continue;
                }

                if (canTradeWith != null && !canTradeWith(settlement))
                {
                    continue;
                }

                float distance;
                bool found;
                lock (_syncRoot)
                {
                    found = _cache.TryGetValue((map, settlement), out distance);
                }

                if (!found)
                {
                    float computed = distanceCalculator(map, settlement);
                    lock (_syncRoot)
                    {
                        if (!_cache.TryGetValue((map, settlement), out distance))
                        {
                            distance = computed;
                            _cache[(map, settlement)] = distance;
                        }
                    }
                }

                if (maxDistanceForSettlement != null && distance > maxDistanceForSettlement(settlement))
                {
                    continue;
                }

                distances[settlement] = distance;
            }

            return distances;
        }
    }

    /// <summary>
    /// Provides pure selection and stock-counting helpers for shuttle trade routing.
    /// </summary>
    public static class SettlementRoutingCore
    {
        /// <summary>
        /// Selects the best shuttle on <paramref name="map"/>, prioritizing full-health shuttles first and higher fuel second.
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(N) single pass. Space Complexity: O(1).
        /// </remarks>
        public static TShuttle GetBestShuttleForMap<TShuttle, TMap>(
            IEnumerable<TShuttle> shuttles,
            TMap map,
            Func<TShuttle, TMap> mapGetter,
            Func<TShuttle, float> fuelGetter,
            Func<TShuttle, bool> isFullHealthEvaluator)
            where TShuttle : class
            where TMap : class
        {
            if (map == null || shuttles == null || mapGetter == null || fuelGetter == null || isFullHealthEvaluator == null)
            {
                return null;
            }

            TShuttle best = null;
            bool bestIsFullHealth = false;
            float bestFuel = 0f;

            foreach (var shuttle in shuttles)
            {
                if (shuttle == null || !ReferenceEquals(mapGetter(shuttle), map))
                {
                    continue;
                }

                bool isFullHealth = isFullHealthEvaluator(shuttle);
                float fuel = fuelGetter(shuttle);
                if (best == null)
                {
                    best = shuttle;
                    bestIsFullHealth = isFullHealth;
                    bestFuel = fuel;
                    continue;
                }

                if (isFullHealth != bestIsFullHealth)
                {
                    if (isFullHealth)
                    {
                        best = shuttle;
                        bestIsFullHealth = true;
                        bestFuel = fuel;
                    }

                    continue;
                }

                if (fuel > bestFuel)
                {
                    best = shuttle;
                    bestFuel = fuel;
                }
            }

            return best;
        }

        /// <summary>
        /// Returns the stack count of the first stack matching <paramref name="silverDef"/> in <paramref name="stock"/>.
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(N) worst case. Space Complexity: O(1).
        /// </remarks>
        public static int GetSilverCountFromStock<TThing, TDef>(
            IReadOnlyList<TThing> stock,
            TDef silverDef,
            Func<TThing, TDef> getDef,
            Func<TThing, int> getStackCount)
            where TThing : class
            where TDef : class
        {
            if (stock == null || stock.Count == 0 || silverDef == null || getDef == null || getStackCount == null)
            {
                return 0;
            }

            for (int i = 0; i < stock.Count; i++)
            {
                var thing = stock[i];
                if (thing != null && ReferenceEquals(getDef(thing), silverDef))
                {
                    return getStackCount(thing);
                }
            }

            return 0;
        }
    }
}
