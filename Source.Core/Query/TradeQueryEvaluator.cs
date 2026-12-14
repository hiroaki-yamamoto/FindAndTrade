using System;
using System.Collections.Generic;

namespace MGAutoSell.Query
{
    /// <summary>
    /// Provides pure, RimWorld-independent evaluation helpers for trade queries.
    /// </summary>
    public static class TradeQueryEvaluator
    {
        /// <summary>
        /// Evaluates whether <paramref name="price"/> falls within the inclusive range [<paramref name="min"/>, <paramref name="max"/>].
        /// </summary>
        public static bool MatchesPriceAmount(float price, float min, float max) =>
            price >= min && price <= max;

        /// <summary>
        /// Evaluates a collection of trade queries using either conjunction (<paramref name="matchAllQueries"/> = <c>true</c>)
        /// or minimum-count disjunction (<paramref name="anyMin"/>).
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(Q) where Q is the number of queries, short-circuiting as soon as the outcome is determined.
        /// Space Complexity: O(1).
        /// </remarks>
        /// <typeparam name="TQuery">The query type.</typeparam>
        /// <param name="queries">The queries to evaluate.</param>
        /// <param name="matchAllQueries">When <c>true</c>, all enabled queries must match; otherwise, at least <paramref name="anyMin"/> must match.</param>
        /// <param name="anyMin">Minimum number of matching enabled queries required when <paramref name="matchAllQueries"/> is <c>false</c>.</param>
        /// <param name="isEnabled">Predicate returning whether a query is enabled.</param>
        /// <param name="matches">Predicate evaluating whether a query matches the current context.</param>
        /// <returns><c>true</c> if the query group is satisfied; otherwise, <c>false</c>.</returns>
        public static bool EvaluateTradeQueries<TQuery>(
            IReadOnlyList<TQuery> queries,
            bool matchAllQueries,
            int anyMin,
            Func<TQuery, bool> isEnabled,
            Func<TQuery, bool> matches)
        {
            if (queries == null || queries.Count == 0)
            {
                return matchAllQueries || anyMin <= 0;
            }

            if (matchAllQueries)
            {
                for (int i = 0; i < queries.Count; i++)
                {
                    var q = queries[i];
                    if (isEnabled(q) && !matches(q))
                    {
                        return false;
                    }
                }

                return true;
            }

            int required = Math.Max(1, anyMin);
            int matchedCount = 0;
            for (int i = 0; i < queries.Count; i++)
            {
                var q = queries[i];
                if (!isEnabled(q))
                {
                    continue;
                }

                if (matches(q))
                {
                    matchedCount++;
                    if (matchedCount >= required)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Filters out null or unlabeled entries and deduplicates items by label in O(N) time.
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(N) single pass using a <see cref="HashSet{T}"/>.
        /// Space Complexity: O(U) where U is the number of distinct labels.
        /// </remarks>
        public static List<T> DistinctByLabel<T>(IEnumerable<T> options, Func<T, string> labelSelector) where T : class
        {
            if (options == null || labelSelector == null)
            {
                return [];
            }

            var seenLabels = new HashSet<string>();
            var result = new List<T>();
            foreach (var option in options)
            {
                if (option == null)
                {
                    continue;
                }

                string label = labelSelector(option);
                if (!string.IsNullOrWhiteSpace(label) && seenLabels.Add(label))
                {
                    result.Add(option);
                }
            }

            return result;
        }
    }
}
