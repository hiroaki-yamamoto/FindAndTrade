using Verse;

namespace MGAutoSell.Caravans
{
    /// <summary>
    /// Map component that registers newly generated maps into <see cref="TradeRulesGameComp"/>
    /// and cleans up cached map state when a map is removed.
    /// </summary>
    public class MapCacheTracker(Map map) : MapComponent(map)
    {
        /// <inheritdoc />
        public override void MapRemoved() =>
            Current.Game?.GetComponent<TradeRulesGameComp>()?.RemoveMap(map);

        /// <inheritdoc />
        public override void MapGenerated() =>
            Current.Game?.GetComponent<TradeRulesGameComp>()?.Fetch(map);
    }
}
