using RimWorld;

namespace MGAutoSell.Query
{
    /// <summary>
    /// Defines a query filter evaluated against an active trade deal context.
    /// </summary>
    public interface ITradeQuery
    {
        /// <summary>
        /// Determines whether this query matches the given trade <paramref name="context"/>.
        /// </summary>
        /// <param name="context">The active trade deal, tradeable row, and trade direction.</param>
        /// <returns><c>true</c> if the context satisfies this query; otherwise, <c>false</c>.</returns>
        bool AppliesDirectlyTo(TradeContext context);
    }

    /// <summary>
    /// Immutable evaluation context for an <see cref="ITradeQuery"/>.
    /// </summary>
    /// <param name="TradeDeal">The active RimWorld <see cref="RimWorld.TradeDeal"/>.</param>
    /// <param name="Tradeable">The candidate <see cref="RimWorld.Tradeable"/> row.</param>
    /// <param name="Action">The trade direction (<see cref="TradeAction.PlayerSells"/> or <see cref="TradeAction.PlayerBuys"/>).</param>
    public record TradeContext(TradeDeal TradeDeal, Tradeable Tradeable, TradeAction Action);
}
