namespace MGAutoSell
{
    /// <summary>
    /// Priority classification for candidate settlement trade routes based on silver-to-fuel efficiency.
    /// </summary>
    public enum SettlementTradePriority
    {
        /// <summary>
        /// Fallback route with low silver-to-fuel ratio (ratio &lt;= 2).
        /// </summary>
        Backup,

        /// <summary>
        /// Low-priority route with moderate silver-to-fuel ratio (2 &lt; ratio &lt; 4).
        /// </summary>
        Low,

        /// <summary>
        /// Medium-priority route with high silver-to-fuel ratio (ratio &gt;= 4) where the settlement has limited extra silver.
        /// </summary>
        Medium,

        /// <summary>
        /// Highest-priority route with high silver-to-fuel ratio (ratio &gt; 4) and abundant settlement silver reserves.
        /// </summary>
        High
    }
}
