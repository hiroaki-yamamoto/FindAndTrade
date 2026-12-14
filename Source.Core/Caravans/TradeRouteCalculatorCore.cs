using System.Collections.Generic;

namespace MGAutoSell.Caravans
{
    /// <summary>
    /// Represents a RimWorld-independent trade route summary used for priority comparison and optimal route selection.
    /// </summary>
    public interface ITradeRoute
    {
        /// <summary>
        /// Gets the expected silver revenue from trading at the destination.
        /// </summary>
        float Silver { get; }

        /// <summary>
        /// Gets the evaluated priority tier for the route.
        /// </summary>
        SettlementTradePriority Priority { get; }
    }

    /// <summary>
    /// RimWorld-independent trade route value object for pure unit testing and route evaluation.
    /// </summary>
    /// <typeparam name="TSettlement">The destination settlement type.</typeparam>
    public sealed record TradeRouteData<TSettlement>(
        TSettlement Settlement,
        float Distance,
        float Silver,
        float FuelRequirement,
        SettlementTradePriority Priority) : ITradeRoute;

    /// <summary>
    /// Evaluates settlement trade route priorities and selects the optimal route in O(N) time and O(1) space.
    /// </summary>
    public static class TradeRouteCalculatorCore
    {
        /// <summary>
        /// Calculates the expected silver sales for a settlement given what the trader is willing to buy,
        /// the trader's available silver, and the colony's total sellable silver value.
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(1). Space Complexity: O(1).
        /// </remarks>
        public static float CalculateExpectedSales(float traderWillingTotal, float traderSilver, float colonyTotalSilver)
        {
            return traderWillingTotal > traderSilver ? traderSilver : colonyTotalSilver;
        }

        /// <summary>
        /// Evaluates the <see cref="SettlementTradePriority"/> for a trade route based on its sales-to-fuel ratio
        /// and the settlement's remaining silver reserves.
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(1). Space Complexity: O(1).
        /// </remarks>
        public static SettlementTradePriority EvaluatePriority(float sales, float fuelCost, float traderSilver)
        {
            if (fuelCost <= 0f)
            {
                return SettlementTradePriority.Backup;
            }

            float ratio = sales / fuelCost;
            return ratio switch
            {
                > 4f when traderSilver > sales => SettlementTradePriority.High,
                >= 4f => SettlementTradePriority.Medium,
                > 2f => SettlementTradePriority.Low,
                _ => SettlementTradePriority.Backup
            };
        }

        /// <summary>
        /// Selects the single best route from <paramref name="routes"/>, prioritizing higher <see cref="ITradeRoute.Priority"/>
        /// first and higher <see cref="ITradeRoute.Silver"/> second.
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(N) single pass. Space Complexity: O(1).
        /// </remarks>
        public static TRoute SelectBestRoute<TRoute>(IEnumerable<TRoute> routes) where TRoute : class, ITradeRoute
        {
            if (routes == null)
            {
                return null;
            }

            TRoute best = null;
            foreach (var candidate in routes)
            {
                if (candidate == null)
                {
                    continue;
                }

                if (best == null || IsBetterRoute(candidate, best))
                {
                    best = candidate;
                }
            }

            return best;
        }

        /// <summary>
        /// Determines whether <paramref name="candidate"/> ranks strictly higher than <paramref name="currentBest"/>.
        /// </summary>
        public static bool IsBetterRoute<TRoute>(TRoute candidate, TRoute currentBest) where TRoute : class, ITradeRoute
        {
            if (currentBest == null)
            {
                return candidate != null;
            }

            if (candidate == null)
            {
                return false;
            }

            int priorityComparison = candidate.Priority.CompareTo(currentBest.Priority);
            if (priorityComparison != 0)
            {
                return priorityComparison > 0;
            }

            return candidate.Silver > currentBest.Silver;
        }
    }
}
