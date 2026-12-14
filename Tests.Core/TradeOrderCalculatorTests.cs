using System.Collections.Generic;
using MGAutoSell.Filter;
using MGAutoSell.Processing;
using MGAutoSell.Records;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MGAutoSell.Core.Tests
{
    [TestClass]
    public class TradeOrderCalculatorTests
    {
        private readonly TradeOrderCalculator _calculator = TradeOrderCalculator.Instance;

        [TestMethod]
        public void CalculateSellQuantity_StockExceedsExport_ReturnsMinOfExcessAndAvailable()
        {
            Assert.AreEqual(50, _calculator.CalculateSellQuantity(150, 100, 80));
            Assert.AreEqual(30, _calculator.CalculateSellQuantity(150, 100, 30));
        }

        [TestMethod]
        public void CalculateSellQuantity_StockAtOrBelowExportOrZeroAvailable_ReturnsZero()
        {
            Assert.AreEqual(0, _calculator.CalculateSellQuantity(100, 100, 50));
            Assert.AreEqual(0, _calculator.CalculateSellQuantity(80, 100, 50));
            Assert.AreEqual(0, _calculator.CalculateSellQuantity(150, 100, 0));
        }

        [TestMethod]
        public void CalculateBuyQuantity_StockBelowImport_ReturnsMinOfDeficitAndTraderStock()
        {
            Assert.AreEqual(30, _calculator.CalculateBuyQuantity(20, 50, 100));
            Assert.AreEqual(12, _calculator.CalculateBuyQuantity(20, 50, 12));
        }

        [TestMethod]
        public void CalculateBuyQuantity_StockAtOrAboveImportOrZeroTraderStock_ReturnsZero()
        {
            Assert.AreEqual(0, _calculator.CalculateBuyQuantity(50, 50, 100));
            Assert.AreEqual(0, _calculator.CalculateBuyQuantity(75, 50, 100));
            Assert.AreEqual(0, _calculator.CalculateBuyQuantity(10, 50, 0));
        }

        [TestMethod]
        public void TryCalculateSellValuation_ItemsAboveThreshold_ComputesRoundedTotalAndUnitPrice()
        {
            bool result = _calculator.TryCalculateSellValuation(
                totalRawPrice: 100f,
                totalItems: 10,
                exportThreshold: 3,
                out int sellableCount,
                out float roundedTotal,
                out float unitPrice);

            Assert.IsTrue(result);
            Assert.AreEqual(7, sellableCount);
            Assert.AreEqual(70f, roundedTotal, 0.001f);
            Assert.AreEqual(10f, unitPrice, 0.001f);
        }

        [TestMethod]
        public void TryCalculateSellValuation_ItemsAtOrBelowThreshold_ReturnsFalse()
        {
            bool result = _calculator.TryCalculateSellValuation(
                totalRawPrice: 100f,
                totalItems: 10,
                exportThreshold: 10,
                out int sellableCount,
                out float roundedTotal,
                out float unitPrice);

            Assert.IsFalse(result);
            Assert.AreEqual(0, sellableCount);
            Assert.AreEqual(0f, roundedTotal);
            Assert.AreEqual(0f, unitPrice);
        }

        [TestMethod]
        public void CalculateRuleRange_ThingDefAndRuleAggregations_ReturnExpectedRanges()
        {
            var records = new List<ICountEntry>
            {
                new TestRuleRecord(new TestDef("Corn"), 45),
                new TestRuleRecord(new TestDef("Rice"), 12),
                new TestRuleRecord(new TestDef("Potatoes"), 88)
            };

            var (minDef, maxDef) = _calculator.CalculateRuleRange(TradeRuleAggregation.ThingDef, records, 145);
            Assert.AreEqual(12, minDef);
            Assert.AreEqual(88, maxDef);

            var (minRule, maxRule) = _calculator.CalculateRuleRange(TradeRuleAggregation.Rule, records, 145);
            Assert.AreEqual(145, minRule);
            Assert.AreEqual(145, maxRule);

            var (emptyMin, emptyMax) = _calculator.CalculateRuleRange(TradeRuleAggregation.ThingDef, [], 0);
            Assert.AreEqual(0, emptyMin);
            Assert.AreEqual(0, emptyMax);
        }
    }
}
