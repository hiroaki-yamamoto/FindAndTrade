using System.Collections.Generic;
using MGAutoSell.Common;
using RimWorld;
using Verse;
using Verse.AI;

namespace MGAutoSell.AI
{
    /// <summary>
    /// WorkGiver that dispatches autonomous colonist negotiators to visiting traders or comms consoles when active trade rules exist.
    /// </summary>
    public class WorkGiver_Barter : WorkGiver_Scanner
    {
        /// <inheritdoc />
        public override PathEndMode PathEndMode => PathEndMode.InteractionCell;

        /// <inheritdoc />
        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            var consoles = pawn.Map.listerBuildings.AllBuildingsColonistOfClass<Building_CommsConsole>();
            foreach (var console in consoles)
            {
                yield return console;
            }

            var spawnedPawns = pawn.Map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < spawnedPawns.Count; i++)
            {
                var candidate = spawnedPawns[i];
                if (candidate.trader != null)
                {
                    yield return candidate;
                }
            }
        }

        /// <inheritdoc />
        public override bool ShouldSkip(Pawn pawn, bool forced = false)
        {
            var comp = Current.Game?.GetComponent<TradeRulesGameComp>();
            return ShouldSkipForPawn(comp, pawn?.thingIDNumber ?? -1, forced);
        }

        /// <summary>
        /// Evaluates whether autonomous bartering should be skipped for the specified <paramref name="pawnThingId"/>.
        /// </summary>
        /// <param name="comp">The active <see cref="TradeRulesGameComp"/>.</param>
        /// <param name="pawnThingId">The colonist's <see cref="Thing.thingIDNumber"/>.</param>
        /// <param name="forced">Whether the job was manually prioritized by the player.</param>
        /// <returns><c>true</c> if bartering should be skipped; otherwise, <c>false</c>.</returns>
        internal static bool ShouldSkipForPawn(TradeRulesGameComp comp, int pawnThingId, bool forced = false)
        {
            bool hasRules = comp?.tradeRules is { Count: > 0 };
            bool isAllowedTrader = comp?.autoTraderIDs != null && comp.autoTraderIDs.Contains(pawnThingId);
            return DomainHelpers.ShouldSkipBarterForPawn(hasRules, comp?.autoTrade ?? false, isAllowedTrader, forced);
        }

        /// <inheritdoc />
        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false) =>
            new(AIDefOf.MGJob_Barter, t);

        /// <inheritdoc />
        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            var map = t.Map;
            var comp = Current.Game.GetComponent<TradeRulesGameComp>();
            switch (t)
            {
                case Building_CommsConsole commsConsole:
                    var passingShips = commsConsole.Map.passingShipManager.passingShips;
                    if (commsConsole.Faction != pawn.Faction || commsConsole.IsBurning() ||
                        commsConsole.IsForbidden(pawn) || !commsConsole.CanUseCommsNow ||
                        !pawn.CanReserveAndReach((LocalTargetInfo)commsConsole, PathEndMode.InteractionCell, Danger.Some) ||
                        passingShips == null || passingShips.Count == 0)
                    {
                        return false;
                    }

                    bool hasPassingShip = false;
                    for (int i = 0; i < passingShips.Count; i++)
                    {
                        if (passingShips[i] is TradeShip tradeShip &&
                            pawn.CanTradeWith(tradeShip.Faction, ((ITrader)tradeShip).TraderKind) &&
                            (forced || !comp.ContainsTrader(tradeShip)))
                        {
                            hasPassingShip = true;
                            break;
                        }
                    }

                    if (hasPassingShip && forced)
                    {
                        for (int i = 0; i < passingShips.Count; i++)
                        {
                            if (passingShips[i] is ITrader shipTrader)
                            {
                                comp.RemoveTrader(shipTrader);
                            }
                        }
                    }

                    return hasPassingShip;

                case Pawn trader:
                    return trader.CanTradeNow && pawn.CanTradeWith(trader.Faction, trader.TraderKind) &&
                           pawn.CanReserveAndReach(trader, PathEndMode.Touch, Danger.Some) &&
                           (forced || !comp.ContainsTrader(trader));

                default:
                    return false;
            }
        }
    }
}
