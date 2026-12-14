using System;
using System.Collections.Generic;
using MGAutoSell.Filter;
using MGAutoSell.Processing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MGAutoSell.Core.Tests
{
    [TestClass]
    public class TradeDealCoreTests
    {
        [TestMethod]
        public void PartitionStacks_AllocatesLazilyAndPartitionsCorrectly()
        {
            var steelDef = new TestDef("Steel");
            var stack10 = new TestThing(steelDef, 10);
            var stack50 = new TestThing(steelDef, 50);
            var stack75 = new TestThing(steelDef, 75);

            TradeDealCore.PartitionStacks<TestThing>(null, static _ => true, out var m0, out var u0);
            Assert.IsNull(m0);
            Assert.IsNull(u0);

            TradeDealCore.PartitionStacks([stack10, stack50], static _ => true, out var mAll, out var uNone);
            Assert.AreEqual(2, mAll.Count);
            Assert.IsNull(uNone);

            TradeDealCore.PartitionStacks([stack10, stack50, stack75], static s => s.StackCount >= 50, out var m, out var u);
            CollectionAssert.AreEqual(new List<TestThing> { stack50, stack75 }, m);
            CollectionAssert.AreEqual(new List<TestThing> { stack10 }, u);
        }

        [TestMethod]
        public void SortJunkFirst_MovesJunkToFrontPreservingRelativeOrderInSinglePass()
        {
            var steel = new TestDef("Steel");
            var normal1 = new TestThing(steel, 20);
            var junk1 = new TestThing(steel, 15, "junk");
            var normal2 = new TestThing(steel, 30);
            var junk2 = new TestThing(steel, 5, "junk");

            var list = new List<TestThing> { normal1, junk1, normal2, junk2 };
            int evaluations = 0;
            TradeDealCore.SortJunkFirst(list, t =>
            {
                evaluations++;
                return t.Tag == "junk";
            });

            Assert.AreEqual(4, evaluations);
            CollectionAssert.AreEqual(new List<TestThing> { junk1, junk2, normal1, normal2 }, list);
        }

        [TestMethod]
        public void AnyThingNotJunk_EvaluatesFallbackBranches()
        {
            var steel = new TestDef("Steel");
            var junkColony = new TestThing(steel, 10, "junk");
            var cleanColony = new TestThing(steel, 20);
            var cleanTrader = new TestThing(steel, 15);
            static bool IsJunk(TestThing t) => t.Tag == "junk";

            Assert.IsFalse(TradeDealCore.AnyThingNotJunk<TestThing>(false, null, null, null, IsJunk, out var r0));
            Assert.IsNull(r0);

            Assert.IsTrue(TradeDealCore.AnyThingNotJunk(true, cleanColony, null, [cleanColony], IsJunk, out var r1));
            Assert.AreSame(cleanColony, r1);

            Assert.IsTrue(TradeDealCore.AnyThingNotJunk(true, junkColony, cleanTrader, [junkColony], IsJunk, out var r2));
            Assert.AreSame(cleanTrader, r2);

            Assert.IsTrue(TradeDealCore.AnyThingNotJunk(true, junkColony, null, [junkColony, cleanColony], IsJunk, out var r3));
            Assert.AreSame(cleanColony, r3);

            Assert.IsFalse(TradeDealCore.AnyThingNotJunk(true, junkColony, null, [junkColony], IsJunk, out var r4));
            Assert.IsNull(r4);
        }

        [TestMethod]
        public void ExtractExecutedTransfers_PartitionsPositiveToBuyAndNegativeToSell()
        {
            var steel = new TestTradeable { Def = new TestDef("Steel", "steel"), CountToTransfer = 25 };
            var gold = new TestTradeable { Def = new TestDef("Gold", "gold"), CountToTransfer = -15 };
            var wood = new TestTradeable { Def = new TestDef("Wood", "wood"), CountToTransfer = 0 };
            var silver = new TestTradeable { Def = new TestDef("Silver", "silver"), IsCurrency = true, CountToTransfer = -100 };

            TradeDealCore.ExtractExecutedTransfers(
                [steel, gold, wood, silver, null],
                static t => t.IsCurrency,
                static t => t.CountToTransfer,
                static t => t.Def.Label,
                out var buy,
                out var sell);

            Assert.AreEqual(1, buy.Count);
            Assert.AreEqual(("steel", 25), buy[0]);
            Assert.AreEqual(1, sell.Count);
            Assert.AreEqual(("gold", -15), sell[0]);
        }

        [TestMethod]
        public void CollectEntriesByScanningStacks_SplitsMixedTradeableAndTracksLabels()
        {
            var mealDef = new TestDef("MealSimple");
            var riceMeal = new TestThing(mealDef, 25, "rice");
            var humanMealColony = new TestThing(mealDef, 2, "human");
            var humanMealTrader = new TestThing(mealDef, 8, "human");

            var tradeable = new TestTradeable
            {
                Def = mealDef,
                ColonyStacks = [riceMeal, humanMealColony],
                TraderStacks = [humanMealTrader]
            };

            var allTradeables = new List<TestTradeable> { tradeable };
            var itemCache = new List<TestTradeable> { tradeable };
            var labels = new Dictionary<TestTradeable, string>();

            int matcherCalls = 0;
            bool Matcher(TestThing t)
            {
                matcherCalls++;
                return t.Tag == "human";
            }

            var entries = TradeDealCore.CollectEntriesByScanningStacks(
                itemCache,
                static t => t.IsCurrency,
                t => labels.ContainsKey(t),
                static t => t.ColonyStacks,
                static t => t.TraderStacks,
                static t => t.Def,
                static t => t.ColonyCount,
                static t => t.TraderCount,
                Matcher,
                (orig, matchedColony, unmatchedColony, matchedTrader, unmatchedTrader) =>
                {
                    orig.ColonyStacks = unmatchedColony;
                    orig.TraderStacks = unmatchedTrader;

                    var split = new TestTradeable
                    {
                        Def = orig.Def,
                        ColonyStacks = matchedColony,
                        TraderStacks = matchedTrader
                    };
                    allTradeables.Add(split);
                    return split;
                },
                claimed => labels[claimed] = "HumanMeals");

            Assert.AreEqual(3, matcherCalls); // Each of the 3 stacks evaluated exactly once

            Assert.AreEqual(1, entries.Count);
            Assert.AreEqual(2, allTradeables.Count);
            Assert.AreEqual(2, entries[0].ColonyCount);
            Assert.AreEqual(8, entries[0].TraderCount);
            Assert.IsTrue(labels.ContainsKey(entries[0].Tradeable));
            Assert.IsFalse(labels.ContainsKey(tradeable));

            var rule = new TestRule
            {
                Enabled = true,
                Mode = TradeMode.Maintain,
                Import = 5,
                Export = 10,
                Aggregation = TradeRuleAggregation.ThingDef
            };

            var aggregator = new TradeInventoryAggregatorCore<TestRule, TestDef>();
            var sellDict = new Dictionary<TestTradeable, int>();
            var buyDict = new Dictionary<TestTradeable, int>();
            var pairings = new Dictionary<TestTradeable, TestRule>();

            TradeDealCore.ProcessRuleEntries<TestTradeable, TestThing, TestDef, TestRule>(
                rule,
                entries,
                itemCache,
                itemsOnMap: null,
                doBuy: true,
                aggregator,
                TradeOrderCalculator.Instance,
                sellDict,
                buyDict,
                pairings,
                mapItemMatcher: null,
                getThingDef: static t => t.Def,
                getThingStackCount: static t => t.StackCount,
                tradeContextMatcher: null,
                onUnusedLabelRemoved: t => labels.Remove(t),
                initializeRuleStockFromMatches: true);

            Assert.AreEqual(0, sellDict.Count);
            Assert.AreEqual(3, buyDict[entries[0].Tradeable]);
            Assert.AreEqual(5, aggregator.GetCount(rule, mealDef));
        }

        [TestMethod]
        public void ProcessRuleEntries_GroupedSession_DoesNotDoubleCountInitialOrMapStock()
        {
            var mealDef = new TestDef("MealSimple");
            var mapMeal = new TestThing(mealDef, 1, "human");
            var ship1 = new TestTradeable { Def = mealDef };
            var ship2 = new TestTradeable { Def = mealDef };

            var rule = new TestRule
            {
                Enabled = true,
                Mode = TradeMode.Import,
                Import = 10,
                Aggregation = TradeRuleAggregation.ThingDef
            };

            var aggregator = new TradeInventoryAggregatorCore<TestRule, TestDef>();
            aggregator.StartGroupedSession();
            var sellDict = new Dictionary<TestTradeable, int>();
            var buyDict = new Dictionary<TestTradeable, int>();
            var pairings = new Dictionary<TestTradeable, TestRule>();

            TradeDealCore.ProcessRuleEntries<TestTradeable, TestThing, TestDef, TestRule>(
                rule,
                [new TradeEntryCore<TestTradeable, TestDef>(ship1, mealDef, 2, 4)],
                [ship1],
                itemsOnMap: [mapMeal],
                doBuy: true,
                aggregator,
                TradeOrderCalculator.Instance,
                sellDict,
                buyDict,
                pairings,
                mapItemMatcher: (_, m) => m == mapMeal,
                getThingDef: static t => t.Def,
                getThingStackCount: static t => t.StackCount,
                tradeContextMatcher: null,
                initializeRuleStockFromMatches: true);

            Assert.AreEqual(4, buyDict[ship1]);
            Assert.AreEqual(7, aggregator.GetCount(rule, mealDef));

            TradeDealCore.ProcessRuleEntries<TestTradeable, TestThing, TestDef, TestRule>(
                rule,
                [new TradeEntryCore<TestTradeable, TestDef>(ship2, mealDef, 2, 5)],
                [ship2],
                itemsOnMap: [mapMeal],
                doBuy: true,
                aggregator,
                TradeOrderCalculator.Instance,
                sellDict,
                buyDict,
                pairings,
                mapItemMatcher: (_, m) => m == mapMeal,
                getThingDef: static t => t.Def,
                getThingStackCount: static t => t.StackCount,
                tradeContextMatcher: null,
                initializeRuleStockFromMatches: true);

            Assert.AreEqual(3, buyDict[ship2]);
            Assert.AreEqual(10, aggregator.GetCount(rule, mealDef));
            aggregator.EndGroupedSession();
        }
    }
}
