using System;
using System.Collections.Generic;
using MGAutoSell.Filter;
using RimWorld;

namespace MGAutoSell.Processing
{
    /// <summary>
    /// Normalizes over-budget buy and sell orders in O(1) time per step by trimming from the end of the order list,
    /// delegating pure calculation and trimming to <see cref="TradeBudgetNormalizerCore"/>.
    /// </summary>
    public sealed class TradeBudgetNormalizer : ITradeBudgetNormalizer
    {
        /// <summary>
        /// Gets the shared singleton instance of <see cref="TradeBudgetNormalizer"/>.
        /// </summary>
        public static readonly TradeBudgetNormalizer Instance = new();

        /// <inheritdoc />
        public bool CalculateTrimmedOrder(
            int currentTransferCount,
            int itemOrderCount,
            float totalCurrencyCost,
            int currencyGap,
            out int newTransferCount,
            out int inventoryAdjustment)
        {
            return TradeBudgetNormalizerCore.CalculateTrimmedOrder(
                currentTransferCount,
                itemOrderCount,
                totalCurrencyCost,
                currencyGap,
                out newTransferCount,
                out inventoryAdjustment);
        }

        /// <inheritdoc />
        public bool NormalizeStep(
            List<SellItem> orders,
            Dictionary<Tradeable, TradeRule> pairings,
            int currencyGap,
            ITradeInventoryAggregator aggregator,
            Action<Tradeable, int> setTradeCount,
            Func<Tradeable, float> costEvaluator = null)
        {
            return TradeBudgetNormalizerCore.NormalizeStep(
                orders,
                static item => item.Tradeable,
                static item => item.Count,
                static (item, count) => item.Count = count,
                static tradeable => tradeable.CountToTransfer,
                static tradeable => tradeable.ThingDef,
                pairings,
                currencyGap,
                aggregator,
                setTradeCount,
                costEvaluator ?? DefaultCostEvaluator);
        }

        private static float DefaultCostEvaluator(Tradeable tradeable) =>
            Math.Max(tradeable.CurTotalCurrencyCostForSource, tradeable.CurTotalCurrencyCostForDestination);
    }
}
