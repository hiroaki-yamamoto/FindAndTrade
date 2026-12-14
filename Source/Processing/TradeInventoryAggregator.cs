using MGAutoSell.Filter;
using Verse;

namespace MGAutoSell.Processing
{
    /// <summary>
    /// Default implementation of <see cref="ITradeInventoryAggregator"/> backed by the thread-safe,
    /// RimWorld-independent <see cref="TradeInventoryAggregatorCore{TRule, TDef}"/> engine.
    /// </summary>
    public sealed class TradeInventoryAggregator : TradeInventoryAggregatorCore<TradeRule, ThingDef>, ITradeInventoryAggregator
    {
    }
}
