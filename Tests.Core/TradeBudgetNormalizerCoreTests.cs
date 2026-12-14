using System.Collections.Generic;
using MGAutoSell.Filter;
using MGAutoSell.Processing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MGAutoSell.Core.Tests
{
    [TestClass]
    public class TradeBudgetNormalizerCoreTests
    {
        [TestMethod]
        public void CalculateTrimmedOrder_BuyAndSellPartialReduction_ComputesExpectedDeltas()
        {
            bool buyRemoved = TradeBudgetNormalizerCore.CalculateTrimmedOrder(
                currentTransferCount: 10,
                itemOrderCount: 10,
                totalCurrencyCost: 100f,
                currencyGap: 25,
                out int newBuyCount,
                out int buyInvAdj);

            Assert.IsFalse(buyRemoved);
            Assert.AreEqual(7, newBuyCount);
            Assert.AreEqual(-3, buyInvAdj);

            bool sellRemoved = TradeBudgetNormalizerCore.CalculateTrimmedOrder(
                currentTransferCount: -10,
                itemOrderCount: 10,
                totalCurrencyCost: 100f,
                currencyGap: 25,
                out int newSellCount,
                out int sellInvAdj);

            Assert.IsFalse(sellRemoved);
            Assert.AreEqual(-7, newSellCount);
            Assert.AreEqual(3, sellInvAdj);
        }

        [TestMethod]
        public void CalculateTrimmedOrder_FullRemovalConditions_RemoveEntireOrder()
        {
            Assert.IsTrue(TradeBudgetNormalizerCore.CalculateTrimmedOrder(5, 5, 50f, 80, out int c1, out int a1));
            Assert.AreEqual(0, c1);
            Assert.AreEqual(-1, a1);

            Assert.IsTrue(TradeBudgetNormalizerCore.CalculateTrimmedOrder(1, 1, 50f, 10, out int c2, out int a2));
            Assert.AreEqual(0, c2);
            Assert.AreEqual(-1, a2);

            Assert.IsTrue(TradeBudgetNormalizerCore.CalculateTrimmedOrder(5, 5, 50f, 45, out int c3, out int a3));
            Assert.AreEqual(0, c3);
            Assert.AreEqual(-1, a3);
        }

        [TestMethod]
        public void NormalizeStep_PartialAndCompleteTrimming_UpdatesOrdersAndAggregator()
        {
            var steelDef = new TestDef("Steel");
            var goldDef = new TestDef("Gold");
            var steelTradeable = new TestTradeable { Def = steelDef, CountToTransfer = -10 };
            var goldTradeable = new TestTradeable { Def = goldDef, CountToTransfer = 2 };

            var rule = new TestRule { Aggregation = TradeRuleAggregation.ThingDef };
            var aggregator = new TradeInventoryAggregatorCore<TestRule, TestDef>();
            aggregator.TryAddInitialCount(steelDef, 0);

            var orders = new List<TradeOrderEntry<TestTradeable>>
            {
                new(steelTradeable, 10)
            };
            var pairings = new Dictionary<TestTradeable, TestRule> { [steelTradeable] = rule };

            bool result = TradeBudgetNormalizerCore.NormalizeStep(
                orders,
                static o => o.Tradeable,
                static o => o.Count,
                static (o, c) => o.Count = c,
                static t => t.CountToTransfer,
                static t => t.Def,
                pairings,
                currencyGap: 25,
                aggregator,
                static (t, c) => t.CountToTransfer = c,
                static _ => 100f);

            Assert.IsTrue(result);
            Assert.AreEqual(1, orders.Count);
            Assert.AreEqual(7, orders[0].Count);
            Assert.AreEqual(-7, steelTradeable.CountToTransfer);
            Assert.AreEqual(3, aggregator.GetCount(rule, steelDef));

            var buyOrders = new List<TradeOrderEntry<TestTradeable>>
            {
                new(steelTradeable, 10),
                new(goldTradeable, 2)
            };

            bool removeResult = TradeBudgetNormalizerCore.NormalizeStep(
                buyOrders,
                static o => o.Tradeable,
                static o => o.Count,
                static (o, c) => o.Count = c,
                static t => t.CountToTransfer,
                static t => t.Def,
                new Dictionary<TestTradeable, TestRule>(),
                currencyGap: 500,
                aggregator,
                static (t, c) => t.CountToTransfer = c,
                static _ => 100f);

            Assert.IsTrue(removeResult);
            Assert.AreEqual(1, buyOrders.Count);
            Assert.AreSame(steelTradeable, buyOrders[0].Tradeable);
            Assert.AreEqual(0, goldTradeable.CountToTransfer);
        }
    }
}
