using System;
using System.Threading.Tasks;
using MGAutoSell.Filter;
using MGAutoSell.Processing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MGAutoSell.Core.Tests
{
    [TestClass]
    public class TradeInventoryAggregatorCoreTests
    {
        [TestMethod]
        public void GroupedSession_StartAndEnd_TransitionsStateAndClearsCounts()
        {
            var aggregator = new TradeInventoryAggregatorCore<TestRule, TestDef>();
            var def = new TestDef("Steel");
            var rule = new TestRule { Aggregation = TradeRuleAggregation.ThingDef };

            Assert.IsFalse(aggregator.IsGroupedSessionActive);
            Assert.IsTrue(aggregator.StartGroupedSession());
            Assert.IsTrue(aggregator.IsGroupedSessionActive);
            Assert.IsFalse(aggregator.StartGroupedSession());

            aggregator.AddCount(rule, def, 120);
            Assert.AreEqual(120, aggregator.GetCount(rule, def));

            aggregator.ClearIfNotGrouped();
            Assert.AreEqual(120, aggregator.GetCount(rule, def));

            Assert.IsTrue(aggregator.EndGroupedSession());
            Assert.IsFalse(aggregator.IsGroupedSessionActive);
            Assert.AreEqual(0, aggregator.GetCount(rule, def));
            Assert.IsFalse(aggregator.EndGroupedSession());
        }

        [TestMethod]
        public void ThingDefAndRuleAggregations_TrackCountsIndependently()
        {
            var aggregator = new TradeInventoryAggregatorCore<TestRule, TestDef>();
            var steelDef = new TestDef("Steel");
            var plasteelDef = new TestDef("Plasteel");
            var defRule = new TestRule { Aggregation = TradeRuleAggregation.ThingDef };
            var ruleA = new TestRule { Aggregation = TradeRuleAggregation.Rule };
            var ruleB = new TestRule { Aggregation = TradeRuleAggregation.Rule };

            Assert.IsFalse(aggregator.TryAddInitialCount(null, 50));
            Assert.IsTrue(aggregator.TryAddInitialCount(steelDef, 100));
            Assert.IsFalse(aggregator.TryAddInitialCount(steelDef, 999));
            Assert.IsTrue(aggregator.TryAddInitialCount(plasteelDef, 40));

            Assert.AreEqual(0, aggregator.GetCount(defRule, null));
            Assert.AreEqual(100, aggregator.GetCount(defRule, steelDef));
            aggregator.AddCount(defRule, null, -10);
            aggregator.AddCount(null, steelDef, -35);
            Assert.AreEqual(65, aggregator.GetCount(defRule, steelDef));

            aggregator.AddCount(ruleA, steelDef, 25);
            aggregator.AddCount(ruleA, plasteelDef, 15);
            aggregator.AddCount(ruleB, steelDef, 10);

            Assert.AreEqual(40, aggregator.GetCount(ruleA, steelDef));
            Assert.AreEqual(40, aggregator.GetCount(ruleA, plasteelDef));
            Assert.AreEqual(10, aggregator.GetCount(ruleB, steelDef));
        }

        [TestMethod]
        public void InvalidInputs_ThrowExpectedExceptions()
        {
            var aggregator = new TradeInventoryAggregatorCore<TestRule, TestDef>();
            var def = new TestDef("Silver");

            Assert.ThrowsException<ArgumentNullException>(() => aggregator.GetCount(null, def));

            var invalidRule = new TestRule { Aggregation = (TradeRuleAggregation)999 };
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => aggregator.GetCount(invalidRule, def));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => aggregator.AddCount(invalidRule, def, 10));
        }

        [TestMethod]
        public void ConcurrentAddCount_IsThreadSafe()
        {
            var aggregator = new TradeInventoryAggregatorCore<TestRule, TestDef>();
            var rule = new TestRule { Aggregation = TradeRuleAggregation.Rule };
            var def = new TestDef("Steel");

            Parallel.For(0, 1000, _ => aggregator.AddCount(rule, def, 1));

            Assert.AreEqual(1000, aggregator.GetCount(rule, def));
        }
    }
}
