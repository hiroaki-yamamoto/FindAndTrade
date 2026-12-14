using System.Collections.Generic;
using JetBrains.Annotations;
using MGAutoSell.Query;
using TD_Find_Lib;
using Verse;

namespace MGAutoSell
{
    /// <summary>
    /// Extends <see cref="QuerySearch"/> with thread-safe cached <see cref="ITradeQuery"/> evaluation for trade-specific
    /// conditions such as price type, price amount, trader kind, and orbital trader status.
    /// </summary>
    public class TradeQuerySearch : QuerySearch
    {
        /// <summary>
        /// Cached list of all <see cref="ThingDef"/> definitions that can match this query search.
        /// </summary>
        public List<ThingDef> AllItems;

        [CanBeNull]
        private volatile ITradeQuery[] _tradeQueries;

        /// <summary>
        /// Gets the cached array of <see cref="ITradeQuery"/> children configured in this search.
        /// </summary>
        public ITradeQuery[] TradeQueries
        {
            get
            {
                var cached = _tradeQueries;
                if (cached != null)
                {
                    return cached;
                }

                cached = ExtractTradeQueries(children?.queries);
                _tradeQueries = cached;
                return cached;
            }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="TradeQuerySearch"/> class.
        /// </summary>
        public TradeQuerySearch()
        {
        }

        /// <summary>
        /// Refreshes the cached <see cref="AllItems"/> and invalidates <see cref="TradeQueries"/> when the search configuration changes.
        /// </summary>
        public override void Changed()
        {
            base.Changed();
            AllItems = this.GetPossibleItems();
            _tradeQueries = null;
        }

        internal void InvalidateTradeQueriesCache() => _tradeQueries = null;

        /// <summary>
        /// Evaluates whether all or any enabled <see cref="ITradeQuery"/> filters in this search match the given <paramref name="context"/>.
        /// </summary>
        /// <param name="context">The trade deal context to evaluate.</param>
        /// <returns><c>true</c> if the trade context satisfies the configured queries; otherwise, <c>false</c>.</returns>
        public bool AppliesTo(TradeContext context)
        {
            return TradeQueryEvaluator.EvaluateTradeQueries(
                TradeQueries,
                MatchAllQueries,
                Children?.anyMin ?? 1,
                static x => (x as ThingQuery)?.Enabled is not false,
                x => x.AppliesDirectlyTo(context));
        }

        private static ITradeQuery[] ExtractTradeQueries(IReadOnlyList<ThingQuery> queries)
        {
            if (queries == null || queries.Count == 0)
            {
                return [];
            }

            List<ITradeQuery> matched = null;
            for (int i = 0; i < queries.Count; i++)
            {
                if (queries[i] is ITradeQuery tradeQuery)
                {
                    matched ??= [];
                    matched.Add(tradeQuery);
                }
            }

            return matched is { Count: > 0 } ? [.. matched] : [];
        }
    }
}
