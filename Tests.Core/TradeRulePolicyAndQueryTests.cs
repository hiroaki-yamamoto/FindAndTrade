using System;
using System.Collections.Generic;
using MGAutoSell.Filter;
using MGAutoSell.Query;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MGAutoSell.Core.Tests
{
    [TestClass]
    public class TradeRulePolicyAndQueryTests
    {
        [TestMethod]
        public void TradeRulePolicy_EvaluatesModesAndValidationCorrectly()
        {
            Assert.IsTrue(TradeRulePolicy.IsNoConfig(TradeMode.Export, 0, 0));
            Assert.IsTrue(TradeRulePolicy.AllowsSell(TradeMode.Export, 0, 0));
            Assert.IsFalse(TradeRulePolicy.AllowsBuy(TradeMode.Export, 0));
            Assert.IsFalse(TradeRulePolicy.IsInvalid(0, 0));

            Assert.IsFalse(TradeRulePolicy.IsNoConfig(TradeMode.Import, 50, 0));
            Assert.IsFalse(TradeRulePolicy.AllowsSell(TradeMode.Import, 50, 0));
            Assert.IsTrue(TradeRulePolicy.AllowsBuy(TradeMode.Import, 50));

            Assert.IsTrue(TradeRulePolicy.AllowsBuy(TradeMode.Maintain, 20));
            Assert.IsTrue(TradeRulePolicy.AllowsSell(TradeMode.Maintain, 20, 100));
            Assert.IsFalse(TradeRulePolicy.IsInvalid(20, 100));

            Assert.IsTrue(TradeRulePolicy.IsInvalid(100, 50));
            Assert.IsTrue(TradeRulePolicy.IsInvalid(-5, 0));
            Assert.IsTrue(TradeRulePolicy.IsInvalid(0, -1));
        }

        [TestMethod]
        public void TryUpdateIntFieldFromText_ParsesClampsAndHandlesPartialInput()
        {
            int val = 25;
            string buffer = "25";

            Assert.IsFalse(TradeRulePolicy.TryUpdateIntFieldFromText("25", ref val, ref buffer));
            Assert.IsTrue(TradeRulePolicy.TryUpdateIntFieldFromText("450", ref val, ref buffer));
            Assert.AreEqual(450, val);
            Assert.AreEqual("450", buffer);

            Assert.IsTrue(TradeRulePolicy.TryUpdateIntFieldFromText("-50", ref val, ref buffer));
            Assert.AreEqual(0, val);
            Assert.AreEqual("0", buffer);

            Assert.IsTrue(TradeRulePolicy.TryUpdateIntFieldFromText("", ref val, ref buffer));
            Assert.AreEqual("", buffer);
            Assert.IsTrue(TradeRulePolicy.TryUpdateIntFieldFromText("-", ref val, ref buffer));
            Assert.AreEqual("-", buffer);
            Assert.IsFalse(TradeRulePolicy.TryUpdateIntFieldFromText("abc", ref val, ref buffer));
            Assert.AreEqual("-", buffer);
        }

        [TestMethod]
        public void TradePriceRange_NormalizesIncludesAndRoundTrips()
        {
            var normalized = new TradePriceRange(TradePriceTier.Undefined, TradePriceTier.Undefined);
            Assert.AreEqual(TradePriceTier.VeryCheap, normalized.Min);
            Assert.AreEqual(TradePriceTier.Exorbitant, normalized.Max);
            Assert.AreEqual(TradePriceRange.All, normalized);

            var range = new TradePriceRange(TradePriceTier.Cheap, TradePriceTier.Expensive);
            Assert.IsFalse(range.Includes(TradePriceTier.Undefined));
            Assert.IsFalse(range.Includes(TradePriceTier.VeryCheap));
            Assert.IsTrue(range.Includes(TradePriceTier.Cheap));
            Assert.IsTrue(range.Includes(TradePriceTier.Normal));
            Assert.IsTrue(range.Includes(TradePriceTier.Expensive));
            Assert.IsFalse(range.Includes(TradePriceTier.Exorbitant));

            string serialized = range.ToString();
            Assert.AreEqual("Cheap~Expensive", serialized);
            var parsed = TradePriceRange.FromString(serialized);
            Assert.AreEqual(range, parsed);
            Assert.AreEqual(range.GetHashCode(), parsed.GetHashCode());
            Assert.AreEqual(range, TradePriceRange.FromString("  cheap ~ expensive  "));

            Assert.ThrowsException<FormatException>(() => TradePriceRange.FromString(null));
            Assert.ThrowsException<FormatException>(() => TradePriceRange.FromString("Normal"));
            Assert.ThrowsException<FormatException>(() => TradePriceRange.FromString("~Normal"));
            Assert.ThrowsException<FormatException>(() => TradePriceRange.FromString("Normal~"));
            Assert.ThrowsException<FormatException>(() => TradePriceRange.FromString("Invalid~Normal"));
        }

        [TestMethod]
        public void TradeQueryEvaluator_EvaluatesConjunctionDisjunctionPriceAndDistinctLabels()
        {
            Assert.IsTrue(TradeQueryEvaluator.MatchesPriceAmount(10f, 10f, 50f));
            Assert.IsFalse(TradeQueryEvaluator.MatchesPriceAmount(9.9f, 10f, 50f));
            Assert.IsFalse(TradeQueryEvaluator.MatchesPriceAmount(50.1f, 10f, 50f));

            var queries = new List<(bool Enabled, bool Matches)>
            {
                (true, true),
                (false, false)
            };

            Assert.IsTrue(TradeQueryEvaluator.EvaluateTradeQueries(
                queries,
                matchAllQueries: true,
                anyMin: 1,
                static q => q.Enabled,
                static q => q.Matches));

            queries.Add((true, false));
            Assert.IsFalse(TradeQueryEvaluator.EvaluateTradeQueries(
                queries,
                matchAllQueries: true,
                anyMin: 1,
                static q => q.Enabled,
                static q => q.Matches));

            Assert.IsTrue(TradeQueryEvaluator.EvaluateTradeQueries(
                queries,
                matchAllQueries: false,
                anyMin: 1,
                static q => q.Enabled,
                static q => q.Matches));

            Assert.IsFalse(TradeQueryEvaluator.EvaluateTradeQueries(
                queries,
                matchAllQueries: false,
                anyMin: 2,
                static q => q.Enabled,
                static q => q.Matches));

            var defs = new[]
            {
                new TestDef("Bulk1", "bulk goods trader"),
                new TestDef("Bulk2", "bulk goods trader"),
                new TestDef("Exotic", "exotic goods trader"),
                new TestDef("Blank", "   "),
                null
            };

            var distinct = TradeQueryEvaluator.DistinctByLabel(defs, static d => d.Label);
            Assert.AreEqual(2, distinct.Count);
            Assert.AreSame(defs[0], distinct[0]);
            Assert.AreSame(defs[2], distinct[1]);
        }
    }
}
