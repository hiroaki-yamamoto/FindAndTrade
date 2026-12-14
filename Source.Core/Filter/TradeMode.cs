namespace MGAutoSell.Filter
{
    /// <summary>
    /// Defines the trading direction for a trade rule.
    /// </summary>
    public enum TradeMode
    {
        /// <summary>Sell excess colony items down to the export threshold.</summary>
        Export,

        /// <summary>Buy items from traders up to the import target.</summary>
        Import,

        /// <summary>Maintain colony inventory between import and export thresholds.</summary>
        Maintain
    }
}
