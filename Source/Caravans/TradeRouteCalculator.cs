using System.Collections.Generic;

namespace MGAutoSell.Caravans
{
    /// <summary>
    /// Evaluates settlement trade route priorities and selects the optimal route in O(N) time and O(1) space,
    /// delegating pure calculations to <see cref="TradeRouteCalculatorCore"/>.
    /// </summary>
    public sealed class TradeRouteCalculator : ITradeRouteCalculator
    {
        /// <summary>
        /// Gets the shared singleton instance of <see cref="TradeRouteCalculator"/>.
        /// </summary>
        public static readonly TradeRouteCalculator Instance = new();

        /// <inheritdoc />
        public float CalculateExpectedSales(float traderWillingTotal, float traderSilver, float colonyTotalSilver) =>
            TradeRouteCalculatorCore.CalculateExpectedSales(traderWillingTotal, traderSilver, colonyTotalSilver);

        /// <inheritdoc />
        public SettlementTradePriority EvaluatePriority(float sales, float fuelCost, float traderSilver) =>
            TradeRouteCalculatorCore.EvaluatePriority(sales, fuelCost, traderSilver);

        /// <inheritdoc />
        public TradeRoute SelectBestRoute(IEnumerable<TradeRoute> routes) =>
            TradeRouteCalculatorCore.SelectBestRoute(routes);

        /// <summary>
        /// Determines whether <paramref name="candidate"/> is strictly better than <paramref name="currentBest"/>.
        /// </summary>
        public static bool IsBetterRoute(TradeRoute candidate, TradeRoute currentBest) =>
            TradeRouteCalculatorCore.IsBetterRoute(candidate, currentBest);
    }
}
