using System;

namespace MGAutoSell.Query
{
    /// <summary>
    /// RimWorld-independent representation of RimWorld's <c>PriceType</c> enumeration.
    /// Values match <c>RimWorld.PriceType</c> numerically for lossless conversion.
    /// </summary>
    public enum TradePriceTier
    {
        /// <summary>Undefined price tier.</summary>
        Undefined = 0,

        /// <summary>Very cheap price tier.</summary>
        VeryCheap = 1,

        /// <summary>Cheap price tier.</summary>
        Cheap = 2,

        /// <summary>Normal price tier.</summary>
        Normal = 3,

        /// <summary>Expensive price tier.</summary>
        Expensive = 4,

        /// <summary>Exorbitant price tier.</summary>
        Exorbitant = 5
    }

    /// <summary>
    /// Represents an inclusive range of <see cref="TradePriceTier"/> values from <see cref="Min"/> to <see cref="Max"/>.
    /// </summary>
    /// <example>
    /// <code>
    /// var range = TradePriceRange.FromString("Cheap~Expensive");
    /// bool includesNormal = range.Includes(TradePriceTier.Normal); // true
    /// bool includesVeryCheap = range.Includes(TradePriceTier.VeryCheap); // false
    /// </code>
    /// </example>
    public readonly struct TradePriceRange : IEquatable<TradePriceRange>
    {
        /// <summary>
        /// Gets the inclusive lower bound of the range.
        /// </summary>
        public TradePriceTier Min { get; }

        /// <summary>
        /// Gets the inclusive upper bound of the range.
        /// </summary>
        public TradePriceTier Max { get; }

        /// <summary>
        /// Initializes a new instance of the <see cref="TradePriceRange"/> struct.
        /// Normalizes <see cref="TradePriceTier.Undefined"/> bounds to <see cref="TradePriceTier.VeryCheap"/> and <see cref="TradePriceTier.Exorbitant"/>.
        /// </summary>
        /// <param name="min">The minimum price tier.</param>
        /// <param name="max">The maximum price tier.</param>
        public TradePriceRange(TradePriceTier min, TradePriceTier max)
        {
            Min = min == TradePriceTier.Undefined ? TradePriceTier.VeryCheap : min;
            Max = max == TradePriceTier.Undefined ? TradePriceTier.Exorbitant : max;
        }

        /// <summary>
        /// Gets a range spanning all valid tiers (<see cref="TradePriceTier.VeryCheap"/> through <see cref="TradePriceTier.Exorbitant"/>).
        /// </summary>
        public static TradePriceRange All => new(TradePriceTier.VeryCheap, TradePriceTier.Exorbitant);

        /// <summary>
        /// Determines whether <paramref name="tier"/> falls within [<see cref="Min"/>, <see cref="Max"/>] (inclusive).
        /// </summary>
        public bool Includes(TradePriceTier tier) =>
            tier != TradePriceTier.Undefined && tier >= Min && tier <= Max;

        /// <summary>
        /// Formats the range as <c>"{Min}~{Max}"</c>.
        /// </summary>
        public override string ToString() => $"{Min}~{Max}";

        /// <inheritdoc />
        public bool Equals(TradePriceRange other) => other.Min == Min && other.Max == Max;

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is TradePriceRange other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode() => HashCode.Combine(Min, Max);

        /// <summary>
        /// Equality operator for two <see cref="TradePriceRange"/> values.
        /// </summary>
        public static bool operator ==(TradePriceRange a, TradePriceRange b) => a.Equals(b);

        /// <summary>
        /// Inequality operator for two <see cref="TradePriceRange"/> values.
        /// </summary>
        public static bool operator !=(TradePriceRange a, TradePriceRange b) => !a.Equals(b);

        /// <summary>
        /// Parses a <see cref="TradePriceRange"/> from a tilde-separated string (<c>"Min~Max"</c>).
        /// </summary>
        /// <param name="s">The string to parse.</param>
        /// <param name="fallbackParser">Optional fallback parser when standard enum parsing fails.</param>
        /// <returns>The parsed <see cref="TradePriceRange"/>.</returns>
        /// <exception cref="FormatException">Thrown when <paramref name="s"/> is null, empty, or malformed.</exception>
        public static TradePriceRange FromString(string s, Func<string, TradePriceTier> fallbackParser = null)
        {
            if (string.IsNullOrWhiteSpace(s))
            {
                throw new FormatException("PriceTypeRange string cannot be null or whitespace.");
            }

            int separatorIndex = s.IndexOf('~');
            if (separatorIndex <= 0 || separatorIndex >= s.Length - 1)
            {
                throw new FormatException($"Invalid PriceTypeRange format '{s}'. Expected 'Min~Max'.");
            }

            var minSpan = s.AsSpan(0, separatorIndex).Trim();
            var maxSpan = s.AsSpan(separatorIndex + 1).Trim();

            var minVal = ParseTier(minSpan, s, fallbackParser);
            var maxVal = ParseTier(maxSpan, s, fallbackParser);
            return new TradePriceRange(minVal, maxVal);
        }

        private static TradePriceTier ParseTier(ReadOnlySpan<char> token, string original, Func<string, TradePriceTier> fallbackParser)
        {
            if (Enum.TryParse<TradePriceTier>(token, ignoreCase: true, out var parsed) &&
                Enum.IsDefined(typeof(TradePriceTier), parsed))
            {
                return parsed;
            }

            if (fallbackParser != null)
            {
                return fallbackParser(token.ToString());
            }

            throw new FormatException($"Invalid PriceType token '{token.ToString()}' in '{original}'.");
        }
    }
}
