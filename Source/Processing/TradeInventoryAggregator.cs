using System;
using System.Collections.Generic;
using MGAutoSell.Filter;
using Verse;

namespace MGAutoSell.Processing
{
    /// <summary>
    /// Default implementation of <see cref="ITradeInventoryAggregator"/> using hash-based dictionaries for O(1)
    /// stock lookups and updates across <see cref="ThingDef"/> and <see cref="TradeRule"/> aggregation scopes.
    /// </summary>
    /// <example>
    /// <code>
    /// var aggregator = new TradeInventoryAggregator();
    /// var rule = new TradeRule("BulkRule") { Aggregation = TradeRuleAggregation.Rule };
    /// aggregator.AddCount(rule, null, 50);
    /// int current = aggregator.GetCount(rule, null); // Returns 50
    /// </code>
    /// </example>
    public sealed class TradeInventoryAggregator : ITradeInventoryAggregator
    {
        private readonly object _syncRoot = new();
        private readonly Dictionary<ThingDef, int> _thingDefAggregations = new();
        private readonly Dictionary<(TradeRule Rule, ThingDef Def), int> _ruleThingDefAggregations = new();
        private readonly Dictionary<TradeRule, int> _tradeRuleAggregations = new();

        /// <inheritdoc />
        public bool IsGroupedSessionActive { get; private set; }

        /// <inheritdoc />
        public bool StartGroupedSession()
        {
            lock (_syncRoot)
            {
                if (IsGroupedSessionActive)
                {
                    return false;
                }

                ClearInternal();
                IsGroupedSessionActive = true;
                return true;
            }
        }

        /// <inheritdoc />
        public bool EndGroupedSession()
        {
            lock (_syncRoot)
            {
                if (!IsGroupedSessionActive)
                {
                    return false;
                }

                ClearInternal();
                IsGroupedSessionActive = false;
                return true;
            }
        }

        /// <inheritdoc />
        public void ClearIfNotGrouped()
        {
            lock (_syncRoot)
            {
                if (!IsGroupedSessionActive)
                {
                    ClearInternal();
                }
            }
        }

        /// <inheritdoc />
        public void Clear()
        {
            lock (_syncRoot)
            {
                ClearInternal();
            }
        }

        private void ClearInternal()
        {
            _thingDefAggregations.Clear();
            _ruleThingDefAggregations.Clear();
            _tradeRuleAggregations.Clear();
        }

        /// <inheritdoc />
        /// <remarks>
        /// Time Complexity: O(1) average. Space Complexity: O(1).
        /// </remarks>
        public bool TryAddInitialCount(ThingDef def, int count)
        {
            if (def == null)
            {
                return false;
            }

            lock (_syncRoot)
            {
                return _thingDefAggregations.TryAdd(def, count);
            }
        }

        /// <inheritdoc />
        /// <remarks>
        /// Time Complexity: O(1) average. Space Complexity: O(1).
        /// </remarks>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when <see cref="TradeRule.Aggregation"/> has an unknown value.</exception>
        public bool TryAddInitialCount(TradeRule rule, ThingDef def, int count)
        {
            if (rule == null)
            {
                return TryAddInitialCount(def, count);
            }

            lock (_syncRoot)
            {
                return rule.Aggregation switch
                {
                    TradeRuleAggregation.ThingDef => def != null && _ruleThingDefAggregations.TryAdd((rule, def), count),
                    TradeRuleAggregation.Rule => _tradeRuleAggregations.TryAdd(rule, count),
                    _ => throw new ArgumentOutOfRangeException(nameof(rule), rule.Aggregation, "Unsupported trade rule aggregation mode.")
                };
            }
        }

        /// <inheritdoc />
        /// <remarks>
        /// Time Complexity: O(1) average. Space Complexity: O(1).
        /// </remarks>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="rule"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when <see cref="TradeRule.Aggregation"/> has an unknown value.</exception>
        public int GetCount(TradeRule rule, ThingDef def)
        {
            if (rule == null)
            {
                throw new ArgumentNullException(nameof(rule));
            }

            lock (_syncRoot)
            {
                return rule.Aggregation switch
                {
                    TradeRuleAggregation.ThingDef => def == null
                        ? 0
                        : (_ruleThingDefAggregations.TryGetValue((rule, def), out int ruleDefCount)
                            ? ruleDefCount
                            : _thingDefAggregations.GetValueOrDefault(def, 0)),
                    TradeRuleAggregation.Rule => _tradeRuleAggregations.GetValueOrDefault(rule, 0),
                    _ => throw new ArgumentOutOfRangeException(nameof(rule), rule.Aggregation, "Unsupported trade rule aggregation mode.")
                };
            }
        }

        /// <inheritdoc />
        /// <remarks>
        /// Time Complexity: O(1) average. Space Complexity: O(1).
        /// </remarks>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when <see cref="TradeRule.Aggregation"/> has an unknown value.</exception>
        public void AddCount(TradeRule rule, ThingDef def, int amount)
        {
            var aggregation = rule?.Aggregation ?? TradeRuleAggregation.ThingDef;
            lock (_syncRoot)
            {
                switch (aggregation)
                {
                    case TradeRuleAggregation.ThingDef:
                        if (def == null)
                        {
                            return;
                        }

                        if (rule != null)
                        {
                            var key = (rule, def);
                            if (_ruleThingDefAggregations.TryGetValue(key, out int existingRuleCount))
                            {
                                _ruleThingDefAggregations[key] = existingRuleCount + amount;
                                return;
                            }

                            if (_thingDefAggregations.TryGetValue(def, out int existingDefCount))
                            {
                                _thingDefAggregations[def] = existingDefCount + amount;
                                return;
                            }

                            _ruleThingDefAggregations[key] = amount;
                        }
                        else if (!_thingDefAggregations.TryAdd(def, amount))
                        {
                            _thingDefAggregations[def] += amount;
                        }

                        break;

                    case TradeRuleAggregation.Rule:
                        if (rule == null)
                        {
                            return;
                        }

                        if (!_tradeRuleAggregations.TryAdd(rule, amount))
                        {
                            _tradeRuleAggregations[rule] += amount;
                        }

                        break;

                    default:
                        throw new ArgumentOutOfRangeException(nameof(rule), aggregation, "Unsupported trade rule aggregation mode.");
                }
            }
        }
    }
}
