using System;
using System.Collections.Generic;
using MGAutoSell.Filter;
using MGAutoSell.Processing;
using MGAutoSell.Records;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MGAutoSell.Core.Tests
{
    [TestClass]
    public class MapCacheCoreTests
    {
        [TestMethod]
        public void ExtractJunkItemsInPlace_And_ExtractJunkInto_CompactListAndPopulateDictionary()
        {
            var steelDef = new TestDef("Steel");
            var goldDef = new TestDef("Gold");

            var junkSteel = new TestThing(steelDef, 40, "junk");
            var keepGold = new TestThing(goldDef, 15);
            var items = new List<TestThing> { junkSteel, keepGold };
            var dict = new Dictionary<TestDef, List<TestThing>>();

            MapCacheCore.ExtractJunkInto(items, dict, static t => t.Def, static t => t.Tag == "junk");

            Assert.AreEqual(1, items.Count);
            Assert.AreSame(keepGold, items[0]);
            Assert.AreEqual(1, dict[steelDef].Count);
            Assert.AreSame(junkSteel, dict[steelDef][0]);

            var list2 = new List<TestThing> { junkSteel, keepGold };
            var junk = MapCacheCore.ExtractJunkItemsInPlace(list2, static t => t.Tag == "junk");
            Assert.AreEqual(1, junk.Count);
            Assert.AreEqual(1, list2.Count);
            Assert.AreSame(keepGold, list2[0]);
        }

        [TestMethod]
        public void DoRules_GetEntries_And_GetRuleCounts_ExecutePipelineCorrectly()
        {
            var steelDef = new TestDef("Steel");
            var goldDef = new TestDef("Gold");
            var questDef = new TestDef("QuestRelic");

            var steelStack = new TestThing(steelDef, 75);
            var goldStack = new TestThing(goldDef, 30);
            var questStack = new TestThing(questDef, 1);
            var allItems = new List<TestThing> { steelStack, goldStack, questStack };

            var disabledRule = new TestRule { Enabled = false, Mode = TradeMode.Export, Export = 0 };
            var importGoldRule = new TestRule { Enabled = true, Mode = TradeMode.Import, Import = 100 };
            var exportAllRule = new TestRule { Enabled = true, Mode = TradeMode.Export, Export = 10 };
            var secondaryRule = new TestRule { Enabled = true, Mode = TradeMode.Export, Export = 99 };

            var thingDict = new Dictionary<TestDef, List<TestThing>>();
            var ruleDict = new Dictionary<TestRule, List<TestThing>>();

            var sellDict = MapCacheCore.DoRules(
                allItems,
                [disabledRule, importGoldRule, exportAllRule, secondaryRule],
                ref thingDict,
                ref ruleDict,
                static t => t.Def,
                static r => r.HasQueries,
                (r, t) => r != importGoldRule || t.Def == goldDef,
                def => def != questDef);

            Assert.IsTrue(ruleDict.ContainsKey(importGoldRule));
            Assert.IsFalse(ruleDict.ContainsKey(secondaryRule));
            Assert.AreEqual(1, allItems.Count);
            Assert.AreSame(questStack, allItems[0]);
            Assert.AreEqual(10, sellDict[steelDef]);
            Assert.AreEqual(10, sellDict[goldDef]);

            var entries = MapCacheCore.GetEntries(
                sellDict,
                thingDict,
                TradeOrderCalculator.Instance,
                item => item.Def == goldDef ? 10f : 2f,
                static item => item.StackCount,
                static val => $"${val:0}",
                static (def, count, total, price) => new TestSellRecord(def, count, total, price),
                static entry => entry.Total.Value);

            Assert.AreEqual(2, entries.Count);
            Assert.AreSame(goldDef, entries[0].Item); // Gold: 20 * 10 = $200
            Assert.AreEqual(200f, entries[0].Total.Value);
            Assert.AreSame(steelDef, entries[1].Item); // Steel: 65 * 2 = $130
            Assert.AreEqual(130f, entries[1].Total.Value);
            Assert.AreEqual(330f, MapCacheCore.CalculateTotalSilver(entries, static e => e.Total.Value));

            var ruleCounts = MapCacheCore.GetRuleCounts(
                ruleDict,
                TradeOrderCalculator.Instance,
                static item => item.Def,
                static item => item.StackCount,
                static (def, count) => new TestRuleRecord(def, count),
                static (grouped, range) => new TestRuleUsage(grouped, range));

            Assert.AreEqual(2, ruleCounts.Count);
            Assert.AreEqual(30, ruleCounts[exportAllRule].Range.min.Value);
            Assert.AreEqual(75, ruleCounts[exportAllRule].Range.max.Value);
        }

        [TestMethod]
        public void GetPossibleItems_And_GetPossibleItemsList_FilterAndDeduplicate()
        {
            var steelDef = new TestDef("Steel");
            var faultyDef = new TestDef("Faulty");
            var goldDef = new TestDef("Gold");

            var cache = new List<TestThing>
            {
                new(steelDef),
                new(faultyDef),
                new(goldDef)
            };

            var matched = MapCacheCore.GetPossibleItems(
                cache,
                t => t.Def == faultyDef ? throw new InvalidOperationException("Boom") : t.Def == goldDef,
                static t => t.Def);

            Assert.AreEqual(1, matched.Count);
            Assert.AreSame(goldDef, matched[0]);
            Assert.AreEqual(2, cache.Count);

            var rule = new TestRule
            {
                Name = "Metals",
                Enabled = true,
                Mode = TradeMode.Import,
                Import = 50,
                AllItems = [steelDef, goldDef, goldDef]
            };

            var potentials = MapCacheCore.GetPossibleItemsList(
                [rule],
                [steelDef],
                static r => r.AllItems,
                static r => r.Name,
                static (def, label) => new TestPotentialItem(def, label));

            Assert.AreEqual(1, potentials.Count);
            Assert.AreSame(goldDef, potentials[0].Item);
            Assert.AreEqual("<i>(Metals)</i>", potentials[0].Rule);
        }

        [TestMethod]
        public void FilterAllowedTraders_And_SelectBestNegotiator_WorkCorrectly()
        {
            var t1 = new TestTraderRecord("Alice", 101, 0.10f, false);
            var t2 = new TestTraderRecord("Bob", 202, 0.25f, false);
            var t3 = new TestTraderRecord("Charlie", 303, 0.18f, true);
            var all = new List<TestTraderRecord> { t1, t2, t3 };

            var unfiltered = MapCacheCore.FilterAllowedTraders(all, autoTrade: false, [101], static t => t.PawnId);
            Assert.AreEqual(3, unfiltered.Count);

            var filtered = MapCacheCore.FilterAllowedTraders(all, autoTrade: true, [101, 303], static t => t.PawnId);
            Assert.AreEqual(2, filtered.Count);
            Assert.AreEqual("Charlie", MapCacheCore.SelectBestNegotiator(filtered, static t => t.Improvement, static t => t.PawnName));

            var fallback = MapCacheCore.FilterAllowedTraders(all, autoTrade: true, [999], static t => t.PawnId);
            Assert.AreEqual(3, fallback.Count);
            Assert.AreEqual("Bob", MapCacheCore.SelectBestNegotiator(fallback, static t => t.Improvement, static t => t.PawnName));
        }
    }
}
