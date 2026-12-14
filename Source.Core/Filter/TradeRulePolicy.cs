using System;
using System.Globalization;

namespace MGAutoSell.Filter
{
    /// <summary>
    /// Exposes the pure configuration properties of a trade rule without RimWorld or UI dependencies.
    /// </summary>
    public interface ITradeRuleSpec
    {
        /// <summary>
        /// Gets the target minimum quantity to buy up to.
        /// </summary>
        int Import { get; }

        /// <summary>
        /// Gets the target maximum quantity to retain when selling.
        /// </summary>
        int Export { get; }

        /// <summary>
        /// Gets a value indicating whether this rule is enabled.
        /// </summary>
        bool Enabled { get; }

        /// <summary>
        /// Gets the aggregation scope of this rule.
        /// </summary>
        TradeRuleAggregation Aggregation { get; }

        /// <summary>
        /// Gets the operational trade mode of this rule.
        /// </summary>
        TradeMode Mode { get; }
    }

    /// <summary>
    /// Provides pure, thread-safe policy evaluation for trade rule permissions and threshold validity.
    /// </summary>
    public static class TradeRulePolicy
    {
        /// <summary>
        /// Determines whether the rule has no explicit export threshold configured.
        /// </summary>
        public static bool IsNoConfig(TradeMode mode, int import, int export) =>
            export == 0 && (mode == TradeMode.Export || import == 0);

        /// <summary>
        /// Determines whether the rule is permitted to sell matching items.
        /// </summary>
        public static bool AllowsSell(TradeMode mode, int import, int export) =>
            (export > 0 || IsNoConfig(mode, import, export)) && mode is TradeMode.Export or TradeMode.Maintain;

        /// <summary>
        /// Determines whether the rule is permitted to buy matching items.
        /// </summary>
        public static bool AllowsBuy(TradeMode mode, int import) =>
            import > 0 && mode is TradeMode.Import or TradeMode.Maintain;

        /// <summary>
        /// Determines whether the rule's import and export thresholds are invalid.
        /// </summary>
        public static bool IsInvalid(int import, int export) =>
            (export > 0 && import > 0 && import > export) || import < 0 || export < 0;

        /// <summary>
        /// Parses and clamps a numeric text field input string into <c>[0, maxValue]</c>, updating <paramref name="val"/>
        /// and <paramref name="buffer"/> when the input changes.
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(L) where L is the length of <paramref name="input"/>. Space Complexity: O(1).
        /// </remarks>
        public static bool TryUpdateIntFieldFromText(string input, ref int val, ref string buffer, int maxValue = 1_000_000_000)
        {
            if (input == null || input == buffer)
            {
                return false;
            }

            if (int.TryParse(input, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            {
                val = Math.Clamp(parsed, 0, maxValue);
                buffer = val.ToString(CultureInfo.InvariantCulture);
                return true;
            }

            if (input.Length == 0 || input == "-")
            {
                buffer = input;
                return true;
            }

            return false;
        }
    }
}
