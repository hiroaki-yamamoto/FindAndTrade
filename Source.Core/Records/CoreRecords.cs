using System;
using System.Collections.Generic;
using System.Text;

namespace MGAutoSell.Records
{
    /// <summary>
    /// Associates a strongly typed value with its pre-formatted display string to avoid repeated string allocations during rendering.
    /// </summary>
    /// <typeparam name="T">The type of the underlying value.</typeparam>
    /// <param name="Value">The raw value.</param>
    /// <param name="Label">The pre-formatted display string.</param>
    public record ItemAndLabel<T>(T Value, string Label);

    /// <summary>
    /// Represents a rule aggregation record exposing a display label, fallback definition name, and stack count.
    /// </summary>
    public interface ICountEntry
    {
        /// <summary>
        /// Gets the item count associated with this entry.
        /// </summary>
        int Count { get; }

        /// <summary>
        /// Gets the preferred display label for the entry, or <c>null</c>/empty if unavailable.
        /// </summary>
        string DisplayLabel { get; }

        /// <summary>
        /// Gets the fallback definition identifier when <see cref="DisplayLabel"/> is empty.
        /// </summary>
        string FallbackName { get; }
    }

    /// <summary>
    /// Formats bulleted tooltip summaries for rule usage item collections without RimWorld runtime dependencies.
    /// </summary>
    public static class RuleUsageFormatter
    {
        /// <summary>
        /// Formats <paramref name="items"/> into a newline-delimited bulleted list (<c>- Label xCount</c>).
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(N) where N is the number of entries in <paramref name="items"/>.
        /// Space Complexity: O(N) for the resulting string.
        /// </remarks>
        /// <param name="items">The countable entries to format.</param>
        /// <returns>The formatted bulleted list string, or <see cref="string.Empty"/> when <paramref name="items"/> is null or empty.</returns>
        public static string FormatItemsList(IReadOnlyList<ICountEntry> items)
        {
            if (items == null || items.Count == 0)
            {
                return string.Empty;
            }

            var sb = new StringBuilder();
            for (int i = 0; i < items.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append('\n');
                }

                var entry = items[i];
                if (entry == null)
                {
                    sb.Append("-  x0");
                    continue;
                }

                string itemLabel = !string.IsNullOrEmpty(entry.DisplayLabel)
                    ? entry.DisplayLabel
                    : entry.FallbackName ?? string.Empty;
                sb.Append("- ").Append(itemLabel).Append(" x").Append(entry.Count);
            }

            return sb.ToString();
        }
    }
}
