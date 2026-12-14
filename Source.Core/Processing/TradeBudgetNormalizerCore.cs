using System;
using System.Collections.Generic;
using MGAutoSell.Filter;

namespace MGAutoSell.Processing
{
    /// <summary>
    /// Represents a mutable queued buy or sell order entry tracked during budget normalization.
    /// </summary>
    /// <typeparam name="TTradeable">The tradeable row identifier type.</typeparam>
    public sealed class TradeOrderEntry<TTradeable>
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="TradeOrderEntry{TTradeable}"/> class.
        /// </summary>
        public TradeOrderEntry(TTradeable tradeable, int count)
        {
            Tradeable = tradeable;
            Count = count;
        }

        /// <summary>
        /// Gets or sets the target tradeable.
        /// </summary>
        public TTradeable Tradeable { get; set; }

        /// <summary>
        /// Gets or sets the positive order quantity remaining.
        /// </summary>
        public int Count { get; set; }
    }

    /// <summary>
    /// Provides RimWorld-independent O(1)-per-step order trimming logic for over-budget buy and sell deals.
    /// </summary>
    public static class TradeBudgetNormalizerCore
    {
        /// <summary>
        /// Calculates the adjusted transfer count and reduction delta needed to close a currency gap.
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(1). Space Complexity: O(1).
        /// </remarks>
        public static bool CalculateTrimmedOrder(
            int currentTransferCount,
            int itemOrderCount,
            float totalCurrencyCost,
            int currencyGap,
            out int newTransferCount,
            out int inventoryAdjustment)
        {
            if (itemOrderCount <= 1 || currentTransferCount == 0 || totalCurrencyCost <= 0f || totalCurrencyCost < currencyGap)
            {
                newTransferCount = 0;
                inventoryAdjustment = -1;
                return true;
            }

            float costPer = totalCurrencyCost / currentTransferCount;
            int reduction = (int)(currentTransferCount < 0
                ? Math.Floor(currencyGap / costPer)
                : Math.Ceiling(currencyGap / costPer));

            if (reduction == 0)
            {
                reduction = currentTransferCount < 0 ? -1 : 1;
            }

            newTransferCount = currentTransferCount - reduction;

            // If reduction would flip the sign of the transfer or reduce it to zero, remove the order entirely.
            if ((currentTransferCount > 0 && newTransferCount <= 0) ||
                (currentTransferCount < 0 && newTransferCount >= 0))
            {
                newTransferCount = 0;
                inventoryAdjustment = -1;
                return true;
            }

            inventoryAdjustment = -reduction;
            return false;
        }

        /// <summary>
        /// Executes a single normalization step by trimming or removing the lowest-priority order at the tail of <paramref name="orders"/>.
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(1) amortized via <see cref="List{T}.RemoveAt"/> at tail. Space Complexity: O(1).
        /// </remarks>
        public static bool NormalizeStep<TOrder, TTradeable, TRule, TDef>(
            IList<TOrder> orders,
            Func<TOrder, TTradeable> getTradeable,
            Func<TOrder, int> getOrderCount,
            Action<TOrder, int> setOrderCount,
            Func<TTradeable, int> getTransferCount,
            Func<TTradeable, TDef> getDef,
            IDictionary<TTradeable, TRule> pairings,
            int currencyGap,
            ITradeInventoryAggregator<TRule, TDef> aggregator,
            Action<TTradeable, int> setTradeCount,
            Func<TTradeable, float> costEvaluator)
            where TOrder : class
            where TTradeable : class
            where TRule : class, ITradeRuleSpec
            where TDef : class
        {
            if (orders == null || orders.Count == 0 || setTradeCount == null || costEvaluator == null)
            {
                return false;
            }

            int lastIndex = orders.Count - 1;
            var item = orders[lastIndex];
            var tradeable = item != null ? getTradeable(item) : null;
            if (tradeable == null)
            {
                orders.RemoveAt(lastIndex);
                return orders.Count > 0;
            }

            float cost = costEvaluator(tradeable);
            TRule matchedRule = null;
            pairings?.TryGetValue(tradeable, out matchedRule);

            bool shouldRemove = CalculateTrimmedOrder(
                getTransferCount(tradeable),
                getOrderCount(item),
                cost,
                currencyGap,
                out int newTransferCount,
                out int inventoryAdjustment);

            aggregator?.AddCount(matchedRule, getDef(tradeable), inventoryAdjustment);
            setTradeCount(tradeable, newTransferCount);

            if (shouldRemove)
            {
                orders.RemoveAt(lastIndex);
            }
            else
            {
                setOrderCount(item, Math.Abs(newTransferCount));
            }

            return true;
        }
    }
}
