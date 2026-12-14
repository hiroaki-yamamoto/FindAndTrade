using System;
using System.Collections.Generic;
using MGAutoSell.Filter;

namespace MGAutoSell.Processing
{
    /// <summary>
    /// Defines a RimWorld-independent abstraction for tracking and aggregating item quantities across
    /// item definition (<typeparamref name="TDef"/>) and trade rule (<typeparamref name="TRule"/>) scopes
    /// during single or grouped trading sessions.
    /// </summary>
    /// <typeparam name="TRule">The trade rule key type implementing <see cref="ITradeRuleSpec"/>.</typeparam>
    /// <typeparam name="TDef">The item definition key type.</typeparam>
    public interface ITradeInventoryAggregator<in TRule, in TDef>
        where TRule : class, ITradeRuleSpec
        where TDef : class
    {
        /// <summary>
        /// Gets a value indicating whether a grouped multi-trader session is currently active.
        /// </summary>
        bool IsGroupedSessionActive { get; }

        /// <summary>
        /// Starts a grouped trading session and resets all tracked aggregations.
        /// </summary>
        /// <returns><c>true</c> if the session was started; <c>false</c> if a grouped session was already active.</returns>
        bool StartGroupedSession();

        /// <summary>
        /// Ends an active grouped trading session and clears all tracked aggregations.
        /// </summary>
        /// <returns><c>true</c> if the session was ended; <c>false</c> if no grouped session was active.</returns>
        bool EndGroupedSession();

        /// <summary>
        /// Clears all tracked aggregations if a grouped session is not currently active.
        /// </summary>
        void ClearIfNotGrouped();

        /// <summary>
        /// Unconditionally clears all tracked <typeparamref name="TDef"/> and <typeparamref name="TRule"/> aggregations.
        /// </summary>
        void Clear();

        /// <summary>
        /// Registers the initial colony stock count for <paramref name="def"/> if it has not already been recorded
        /// in the current session.
        /// </summary>
        bool TryAddInitialCount(TDef def, int count);

        /// <summary>
        /// Registers the initial colony stock count scoped to <paramref name="rule"/> and <paramref name="def"/>
        /// according to <see cref="ITradeRuleSpec.Aggregation"/> if it has not already been recorded in the current session.
        /// </summary>
        bool TryAddInitialCount(TRule rule, TDef def, int count);

        /// <summary>
        /// Retrieves the currently tracked stock quantity for <paramref name="rule"/> and <paramref name="def"/>
        /// based on the rule's <see cref="ITradeRuleSpec.Aggregation"/> mode.
        /// </summary>
        int GetCount(TRule rule, TDef def);

        /// <summary>
        /// Adds a signed delta <paramref name="amount"/> to the tracked stock quantity for <paramref name="rule"/> and <paramref name="def"/>.
        /// </summary>
        void AddCount(TRule rule, TDef def, int amount);
    }

    /// <summary>
    /// Thread-safe hash-based implementation of <see cref="ITradeInventoryAggregator{TRule, TDef}"/> providing
    /// O(1) stock lookups and updates across <typeparamref name="TDef"/> and <typeparamref name="TRule"/> scopes.
    /// </summary>
    /// <typeparam name="TRule">The trade rule key type implementing <see cref="ITradeRuleSpec"/>.</typeparam>
    /// <typeparam name="TDef">The item definition key type.</typeparam>
    public class TradeInventoryAggregatorCore<TRule, TDef> : ITradeInventoryAggregator<TRule, TDef>
        where TRule : class, ITradeRuleSpec
        where TDef : class
    {
        private readonly object _syncRoot = new();
        private readonly Dictionary<TDef, int> _thingDefAggregations = new();
        private readonly Dictionary<(TRule Rule, TDef Def), int> _ruleThingDefAggregations = new();
        private readonly Dictionary<TRule, int> _tradeRuleAggregations = new();
        private bool _isGroupedSessionActive;

        /// <inheritdoc />
        public bool IsGroupedSessionActive
        {
            get
            {
                lock (_syncRoot)
                {
                    return _isGroupedSessionActive;
                }
            }
        }

        /// <inheritdoc />
        public bool StartGroupedSession()
        {
            lock (_syncRoot)
            {
                if (_isGroupedSessionActive)
                {
                    return false;
                }

                ClearInternal();
                _isGroupedSessionActive = true;
                return true;
            }
        }

        /// <inheritdoc />
        public bool EndGroupedSession()
        {
            lock (_syncRoot)
            {
                if (!_isGroupedSessionActive)
                {
                    return false;
                }

                ClearInternal();
                _isGroupedSessionActive = false;
                return true;
            }
        }

        /// <inheritdoc />
        public void ClearIfNotGrouped()
        {
            lock (_syncRoot)
            {
                if (!_isGroupedSessionActive)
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
        /// <remarks>Time Complexity: O(1) average. Space Complexity: O(1).</remarks>
        public bool TryAddInitialCount(TDef def, int count)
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
        /// <remarks>Time Complexity: O(1) average. Space Complexity: O(1).</remarks>
        public bool TryAddInitialCount(TRule rule, TDef def, int count)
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
        /// <remarks>Time Complexity: O(1) average. Space Complexity: O(1).</remarks>
        public int GetCount(TRule rule, TDef def)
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
        /// <remarks>Time Complexity: O(1) average. Space Complexity: O(1).</remarks>
        public void AddCount(TRule rule, TDef def, int amount)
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
