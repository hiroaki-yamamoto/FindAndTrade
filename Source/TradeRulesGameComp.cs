using System.Collections.Generic;
using System.Threading;
using MGAutoSell.Caravans;
using MGAutoSell.Filter;
using MGAutoSell.Records;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace MGAutoSell
{
    /// <summary>
    /// Represents a candidate shuttle trade route to a world settlement along with its distance, expected silver, fuel cost, and priority.
    /// </summary>
    /// <param name="Settlement">The destination world settlement.</param>
    /// <param name="Distance">Approximate distance in world tiles.</param>
    /// <param name="Silver">Expected silver revenue from trading at the settlement.</param>
    /// <param name="FuelRequirement">Amount of chemfuel required to launch to the settlement.</param>
    /// <param name="Priority">Calculated priority tier for the route.</param>
    public record TradeRoute(
        Settlement Settlement,
        float Distance,
        float Silver,
        float FuelRequirement,
        SettlementTradePriority Priority) : ITradeRoute;

    /// <summary>
    /// Game-wide component managing trade rules, processed traders, map sell caches, and scheduled background cache refreshes.
    /// </summary>
    public class TradeRulesGameComp : GameComponent
    {
        private static volatile ITradeRouteCalculator _routeCalculator = TradeRouteCalculator.Instance;

        /// <summary>
        /// Gets or sets the <see cref="ITradeRouteCalculator"/> used to score and select shuttle trade routes.
        /// </summary>
        public static ITradeRouteCalculator RouteCalculator
        {
            get => _routeCalculator;
            set => _routeCalculator = value;
        }

        /// <summary>
        /// Ordered collection of user-defined trade rules.
        /// </summary>
        public TradeRulesGroup tradeRules = new();

        /// <summary>
        /// Set of traders that have already been traded with during their current visit.
        /// </summary>
        public HashSet<ITrader> traders = new();

        /// <summary>
        /// Indicates whether colonists should automatically initiate trade jobs.
        /// </summary>
        public bool autoTrade = false;

        /// <summary>
        /// Set of colonist <see cref="Thing.thingIDNumber"/> values permitted to perform autonomous bartering.
        /// </summary>
        public HashSet<int> autoTraderIDs = new();

        /// <summary>
        /// Cached <see cref="ItemsToSell"/> preview per map.
        /// </summary>
        public Dictionary<Map, ItemsToSell> SellCache = [];

        /// <summary>
        /// Optional manual negotiator override pawn per map.
        /// </summary>
        public Dictionary<Map, Pawn> SellerOverride = [];

        /// <summary>
        /// Best calculated shuttle trade route per map when experimental shuttle trading is enabled.
        /// </summary>
        public Dictionary<Map, TradeRoute> NextTradeRoute = [];

        private object _syncRoot;
        private Queue<Map> _cacheOrder;
        private HashSet<Map> _queuedMaps;
        private int nextTick = -1;

        private object SyncRoot => LazyInitializer.EnsureInitialized(ref _syncRoot);
        private int TickWait => 2500 / Mathf.Max(SellCache?.Count ?? 0, 1);

        /// <summary>
        /// Initializes a new instance of the <see cref="TradeRulesGameComp"/> class for the specified <paramref name="game"/>.
        /// </summary>
        /// <param name="game">The active RimWorld <see cref="Game"/> instance.</param>
        public TradeRulesGameComp(Game game)
        {
            tradeRules ??= new();
            traders ??= new();
            _cacheOrder = new Queue<Map>();
            _queuedMaps = new HashSet<Map>();
        }

        /// <summary>
        /// Initializes potential item caches and populates the initial sell cache for each active map after game load.
        /// </summary>
        public override void FinalizeInit()
        {
            LongEventHandler.ExecuteWhenFinished(() => tradeRules.GetPossibleItemsList([]));
            LongEventHandler.ExecuteWhenFinished(() =>
            {
                foreach (var map in Find.Maps)
                {
                    var cache = CacheUtility.Cache(this, map, out _);
                    lock (SyncRoot)
                    {
                        SellCache ??= [];
                        SellCache[map] = cache;
                        EnqueueMapLocked(map);
                    }
                }
            });
        }

        /// <summary>
        /// Retrieves the cached <see cref="ItemsToSell"/> for <paramref name="map"/>, or recomputes it when <paramref name="refresh"/> is <c>true</c>.
        /// </summary>
        /// <param name="map">The map to fetch the sell cache for.</param>
        /// <param name="refresh">If <c>true</c>, forces an immediate cache recomputation.</param>
        /// <returns>The cached or freshly computed <see cref="ItemsToSell"/>.</returns>
        public ItemsToSell Fetch(Map map, bool refresh = false)
        {
            Pawn seller = null;
            lock (SyncRoot)
            {
                if (!refresh && SellCache != null && SellCache.TryGetValue(map, out var existingCache))
                {
                    return existingCache;
                }

                SellerOverride?.TryGetValue(map, out seller);
            }

            var cache = CacheUtility.Cache(this, map, out _, seller);
            lock (SyncRoot)
            {
                SellCache ??= [];
                SellCache[map] = cache;
                EnqueueMapLocked(map);
            }

            return cache;
        }

        /// <summary>
        /// Removes all cached state associated with a removed <paramref name="map"/> in a thread-safe manner.
        /// </summary>
        /// <param name="map">The map being removed from the game.</param>
        public void RemoveMap(Map map)
        {
            if (map == null)
            {
                return;
            }

            lock (SyncRoot)
            {
                SellCache?.Remove(map);
                SellerOverride?.Remove(map);
                NextTradeRoute?.Remove(map);
                _queuedMaps?.Remove(map);
            }
        }

        /// <summary>
        /// Records <paramref name="trader"/> as already traded in a thread-safe manner.
        /// </summary>
        /// <param name="trader">The trader to record.</param>
        public void RecordTrader(ITrader trader)
        {
            if (trader == null)
            {
                return;
            }

            lock (SyncRoot)
            {
                traders ??= new();
                traders.Add(trader);
            }
        }

        /// <summary>
        /// Determines whether <paramref name="trader"/> has already been traded with in a thread-safe manner.
        /// </summary>
        /// <param name="trader">The trader to check.</param>
        /// <returns><c>true</c> if <paramref name="trader"/> is recorded; otherwise, <c>false</c>.</returns>
        public bool ContainsTrader(ITrader trader)
        {
            if (trader == null)
            {
                return false;
            }

            lock (SyncRoot)
            {
                return traders != null && traders.Contains(trader);
            }
        }

        /// <summary>
        /// Removes <paramref name="trader"/> from the processed traders set in a thread-safe manner.
        /// </summary>
        /// <param name="trader">The trader to remove.</param>
        public void RemoveTrader(ITrader trader)
        {
            if (trader == null)
            {
                return;
            }

            lock (SyncRoot)
            {
                traders?.Remove(trader);
            }
        }

        /// <summary>
        /// Sets or clears the negotiator override pawn for <paramref name="map"/> in a thread-safe manner.
        /// </summary>
        /// <param name="map">The target map.</param>
        /// <param name="seller">The override pawn, or <c>null</c> to revert to automatic selection.</param>
        public void SetSellerOverride(Map map, Pawn seller)
        {
            if (map == null)
            {
                return;
            }

            lock (SyncRoot)
            {
                SellerOverride ??= [];
                if (seller != null)
                {
                    SellerOverride[map] = seller;
                }
                else
                {
                    SellerOverride.Remove(map);
                }
            }
        }

        /// <summary>
        /// Attempts to retrieve the manual negotiator override pawn for <paramref name="map"/> in a thread-safe manner.
        /// </summary>
        /// <param name="map">The target map.</param>
        /// <param name="seller">When this method returns <c>true</c>, contains the override pawn.</param>
        /// <returns><c>true</c> if an override is configured for <paramref name="map"/>; otherwise, <c>false</c>.</returns>
        public bool TryGetSellerOverride(Map map, out Pawn seller)
        {
            if (map == null)
            {
                seller = null;
                return false;
            }

            lock (SyncRoot)
            {
                if (SellerOverride != null && SellerOverride.TryGetValue(map, out seller))
                {
                    return true;
                }

                seller = null;
                return false;
            }
        }

        /// <summary>
        /// Removes <paramref name="pawn"/> from the tracked traders set and any per-map negotiator overrides in a thread-safe manner.
        /// </summary>
        /// <param name="pawn">The despawned pawn to clean up.</param>
        public void CleanupPawn(Pawn pawn)
        {
            if (pawn == null)
            {
                return;
            }

            lock (SyncRoot)
            {
                traders?.Remove(pawn);
                if (SellerOverride == null || SellerOverride.Count == 0)
                {
                    return;
                }

                List<Map> mapsToRemove = null;
                foreach (var (map, overridePawn) in SellerOverride)
                {
                    if (ReferenceEquals(overridePawn, pawn))
                    {
                        mapsToRemove ??= [];
                        mapsToRemove.Add(map);
                    }
                }

                if (mapsToRemove != null)
                {
                    for (int i = 0; i < mapsToRemove.Count; i++)
                    {
                        SellerOverride.Remove(mapsToRemove[i]);
                    }
                }
            }
        }

        private void EnqueueMapLocked(Map map)
        {
            if (map == null)
            {
                return;
            }

            _cacheOrder ??= new Queue<Map>();
            _queuedMaps ??= new HashSet<Map>();
            if (_queuedMaps.Add(map))
            {
                _cacheOrder.Enqueue(map);
            }
        }

        /// <summary>
        /// Periodically refreshes the sell cache for maps in round-robin order.
        /// </summary>
        public override void GameComponentTick()
        {
            int currentTick = Find.TickManager.TicksGame;
            Map map;
            Pawn seller = null;

            lock (SyncRoot)
            {
                if (nextTick > currentTick)
                {
                    return;
                }

                nextTick = currentTick + TickWait;

                if (_cacheOrder == null || _cacheOrder.Count == 0)
                {
                    return;
                }

                map = _cacheOrder.Dequeue();
                if (map == null || _queuedMaps == null || !_queuedMaps.Contains(map))
                {
                    return;
                }

                SellerOverride?.TryGetValue(map, out seller);
            }

            try
            {
                var cache = CacheUtility.Cache(this, map, out _, seller);
                lock (SyncRoot)
                {
                    SellCache ??= [];
                    SellCache[map] = cache;
                }

                if (ModsConfig.OdysseyActive && Settings.FF_Shuttles)
                {
                    var comp = Find.World.GetComponent<SettlementTracker>();
                    var shuttle = comp.GetBestForMap(map);

                    var tradeRoute = GetTradeRoute(shuttle, cache, comp);
                    if (tradeRoute != null)
                    {
                        lock (SyncRoot)
                        {
                            NextTradeRoute ??= [];
                            NextTradeRoute[map] = tradeRoute;
                        }
                    }
                }
            }
            finally
            {
                lock (SyncRoot)
                {
                    if (_queuedMaps != null && _queuedMaps.Contains(map))
                    {
                        _cacheOrder ??= new Queue<Map>();
                        _cacheOrder.Enqueue(map);
                    }
                }
            }
        }

        /// <summary>
        /// Evaluates reachable settlements and selects the highest-priority shuttle <see cref="TradeRoute"/> in O(S) time.
        /// </summary>
        private TradeRoute GetTradeRoute(Building_PassengerShuttle shuttle, ItemsToSell cache, SettlementTracker comp)
        {
            if (shuttle == null)
            {
                return null;
            }

            float minFuel = shuttle.LaunchableComp.Props.minFuelCost;
            if (shuttle.FuelLevel < minFuel + 5f)
            {
                return null;
            }

            float total = cache.TotalSilver.Value;
            if (total < minFuel * 4f)
            {
                return null;
            }

            float fuelWithBuffer = shuttle.FuelLevel - 5f;

            var distances = comp.GetDistances(
                shuttle.Map,
                maxDistance: layer =>
                {
                    float maxDistance = shuttle.LaunchableComp.MaxLaunchDistanceAtFuelLevel(fuelWithBuffer, layer);
                    if (shuttle.LaunchableComp.Props.fixedLaunchDistanceMax >= 0)
                    {
                        maxDistance = Mathf.Min(maxDistance, shuttle.LaunchableComp.Props.fixedLaunchDistanceMax);
                    }

                    return maxDistance;
                },
                settlementPredicate: settlement =>
                    ContainsTrader(settlement) ||
                    settlement.TradeCurrency == TradeCurrency.Favor ||
                    GetTraderSilverCount(settlement) < 200);

            if (distances.Count == 0)
            {
                return null;
            }

            TradeRoute bestRoute = null;
            foreach (var (settlement, distance) in distances)
            {
                var traderKind = settlement.trader.TraderKind;
                float traderTotal = 0f;
                for (int i = 0; i < cache.Items.Count; i++)
                {
                    var sellRecord = cache.Items[i];
                    if (traderKind.WillTrade(sellRecord.Item))
                    {
                        traderTotal += sellRecord.Total.Value;
                    }
                }

                float traderSilver = GetTraderSilverCount(settlement);
                float sales = RouteCalculator.CalculateExpectedSales(traderTotal, traderSilver, total);
                float fuelCost = shuttle.LaunchableComp.FuelNeededToLaunchAtDist(distance, settlement.Tile.Layer);
                var priority = RouteCalculator.EvaluatePriority(sales, fuelCost, traderSilver);

                var candidate = new TradeRoute(settlement, distance, sales, fuelCost, priority);
                if (bestRoute == null || TradeRouteCalculator.IsBetterRoute(candidate, bestRoute))
                {
                    bestRoute = candidate;
                }
            }

            return bestRoute;
        }

        internal static int GetTraderSilverCount(Settlement settlement, ThingDef silverDef = null)
        {
            return GetSilverCountFromStock(settlement?.trader?.StockListForReading, silverDef);
        }

        /// <summary>
        /// Counts the stack count of the first silver stack in <paramref name="stock"/> in O(N) time.
        /// </summary>
        /// <param name="stock">The trader's stock list.</param>
        /// <param name="silverDef">Optional override for <see cref="ThingDefOf.Silver"/> in unit tests.</param>
        /// <returns>The quantity of silver held, or <c>0</c> if none is present.</returns>
        internal static int GetSilverCountFromStock(IReadOnlyList<Thing> stock, ThingDef silverDef = null)
        {
            return SettlementRoutingCore.GetSilverCountFromStock(
                stock,
                silverDef ?? ThingDefOf.Silver,
                static t => t.def,
                static t => t.stackCount);
        }

        /// <summary>
        /// Serializes and deserializes trade rules, processed traders, and auto-trade settings using RimWorld's Scribe system.
        /// </summary>
        public override void ExposeData()
        {
            lock (SyncRoot)
            {
                traders?.RemoveWhere(static x => x is not ILoadReferenceable);

                Scribe_Deep.Look(ref tradeRules, nameof(tradeRules));
                Scribe_Collections.Look(ref traders, nameof(traders), LookMode.Reference);

                Scribe_Values.Look(ref autoTrade, nameof(autoTrade));
                Scribe_Collections.Look(ref autoTraderIDs, nameof(autoTraderIDs));

                tradeRules ??= new();
                traders ??= new();
                autoTraderIDs ??= new();
            }
        }
    }
}
