using MGAutoSell.Filter;
using Verse;

namespace MGAutoSell.Processing
{
    /// <summary>
    /// Defines an abstraction for tracking and aggregating item quantities across <see cref="ThingDef"/>
    /// and <see cref="TradeRule"/> scopes during single or grouped trading sessions.
    /// </summary>
    /// <remarks>
    /// Inherits the RimWorld-independent <see cref="ITradeInventoryAggregator{TRule, TDef}"/> contract
    /// specialized for <see cref="TradeRule"/> and <see cref="ThingDef"/>.
    /// </remarks>
    public interface ITradeInventoryAggregator : ITradeInventoryAggregator<TradeRule, ThingDef>
    {
    }
}
