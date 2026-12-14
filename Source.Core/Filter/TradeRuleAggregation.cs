namespace MGAutoSell.Filter
{
    /// <summary>
    /// Specifies how matched item quantities are aggregated when evaluating a trade rule.
    /// </summary>
    public enum TradeRuleAggregation
    {
        /// <summary>Thresholds apply individually per <c>ThingDef</c>.</summary>
        ThingDef,

        /// <summary>Thresholds apply to the combined sum of all items matching the rule.</summary>
        Rule
    }
}
