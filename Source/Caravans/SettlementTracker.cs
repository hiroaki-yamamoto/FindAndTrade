using System;
using System.Collections.Generic;
using System.Threading;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MGAutoSell.Caravans
{
    /// <summary>
    /// World component that tracks player-selected settlements and shuttles for automated shuttle trading,
    /// caching inter-tile distances in a thread-safe manner for fast route evaluation.
    /// </summary>
    public class SettlementTracker(World world) : WorldComponent(world)
    {
        /// <summary>
        /// Set of world settlements opted into automated shuttle trading.
        /// </summary>
        public HashSet<Settlement> Settlements = [];

        /// <summary>
        /// Set of player shuttles opted into automated trading.
        /// </summary>
        public HashSet<Building_PassengerShuttle> Shuttles = [];

        private object _syncRoot;
        private SettlementDistanceCache<Map, Settlement> _distanceCache = new();

        private object SyncRoot => LazyInitializer.EnsureInitialized(ref _syncRoot);
        private SettlementDistanceCache<Map, Settlement> DistanceCache => LazyInitializer.EnsureInitialized(ref _distanceCache);

        internal void InitializeForTest()
        {
            lock (SyncRoot)
            {
                Settlements ??= [];
                Shuttles ??= [];
                _distanceCache ??= new SettlementDistanceCache<Map, Settlement>();
            }
        }

        /// <summary>
        /// Computes or retrieves cached tile distances from <paramref name="map"/> to all tracked <see cref="Settlements"/>
        /// that pass the optional <paramref name="settlementPredicate"/> exclusion filter and <paramref name="maxDistance"/> limit.
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(S) single pass over <see cref="Settlements"/>.
        /// Space Complexity: O(S) snapshot for thread-safe iteration and O(K) output dictionary.
        /// </remarks>
        /// <param name="map">The origin map.</param>
        /// <param name="trader">Optional colonist negotiator to verify trade eligibility with each settlement.</param>
        /// <param name="maxDistance">Optional callback returning the maximum allowed launch distance for a given <see cref="PlanetLayer"/>.</param>
        /// <param name="settlementPredicate">Optional exclusion predicate; settlements returning <c>true</c> are skipped.</param>
        /// <param name="distanceCalculator">Optional delegate to calculate tile distance when not yet cached; defaults to <see cref="WorldGrid.ApproxDistanceInTiles"/>.</param>
        /// <returns>A dictionary mapping each eligible <see cref="Settlement"/> to its distance in tiles.</returns>
        public Dictionary<Settlement, float> GetDistances(
            Map map,
            Pawn trader = null,
            Func<PlanetLayer, float> maxDistance = null,
            Predicate<Settlement> settlementPredicate = null,
            Func<Map, Settlement, float> distanceCalculator = null)
        {
            if (map == null)
            {
                return new Dictionary<Settlement, float>();
            }

            List<Settlement> snapshot;
            lock (SyncRoot)
            {
                if (Settlements == null || Settlements.Count == 0)
                {
                    return new Dictionary<Settlement, float>();
                }

                snapshot = [.. Settlements];
            }

            distanceCalculator ??= static (m, s) => Find.WorldGrid.ApproxDistanceInTiles(m.Tile, s.Tile);

            return DistanceCache.GetDistances(
                map,
                snapshot,
                distanceCalculator,
                settlementPredicate,
                canTradeWith: trader is not null
                    ? settlement => trader.CanTradeWith(settlement.Faction, settlement.trader.TraderKind)
                    : null,
                maxDistanceForSettlement: maxDistance != null
                    ? settlement => maxDistance(Find.World != null ? settlement.Tile.Layer : null)
                    : null);
        }

        /// <summary>
        /// Selects the best available <see cref="Building_PassengerShuttle"/> spawned on <paramref name="map"/>,
        /// prioritizing undamaged shuttles first and higher fuel levels second.
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(N) single pass over <see cref="Shuttles"/> instead of O(N log N) sorting.
        /// Space Complexity: O(N) snapshot for thread-safe iteration.
        /// </remarks>
        /// <param name="map">The map to search for shuttles.</param>
        /// <param name="fuelGetter">Optional delegate to retrieve a shuttle's fuel level; defaults to <see cref="Building_PassengerShuttle.FuelLevel"/>.</param>
        /// <param name="mapGetter">Optional delegate to retrieve a shuttle's map; defaults to <see cref="Thing.Map"/>.</param>
        /// <param name="isFullHealthEvaluator">Optional delegate to determine whether a shuttle is at full health; defaults to <c>HitPoints &gt;= BaseMaxHitPoints</c>.</param>
        /// <returns>The best <see cref="Building_PassengerShuttle"/> on <paramref name="map"/>, or <c>null</c> if none are found.</returns>
        public Building_PassengerShuttle GetBestForMap(
            Map map,
            Func<Building_PassengerShuttle, float> fuelGetter = null,
            Func<Building_PassengerShuttle, Map> mapGetter = null,
            Func<Building_PassengerShuttle, bool> isFullHealthEvaluator = null)
        {
            if (map == null)
            {
                return null;
            }

            List<Building_PassengerShuttle> snapshot;
            lock (SyncRoot)
            {
                if (Shuttles == null || Shuttles.Count == 0)
                {
                    return null;
                }

                snapshot = [.. Shuttles];
            }

            return SettlementRoutingCore.GetBestShuttleForMap(
                snapshot,
                map,
                mapGetter ?? (static s => s.Map),
                fuelGetter ?? (static s => s.FuelLevel),
                isFullHealthEvaluator ?? (static s => s.HitPoints >= s.def.BaseMaxHitPoints));
        }

        /// <summary>
        /// Serializes and deserializes tracked settlements and shuttles.
        /// </summary>
        public override void ExposeData()
        {
            lock (SyncRoot)
            {
                Scribe_Collections.Look(ref Settlements, "settlements", LookMode.Reference);
                Scribe_Collections.Look(ref Shuttles, "shuttles", LookMode.Reference);

                Settlements ??= [];
                Shuttles ??= [];
            }
        }
    }
}
