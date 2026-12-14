using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MGAutoSell.Core.Tests
{
    [TestClass]
    public class StatisticsUtilityTests
    {
        [TestMethod]
        public void Median_NullOrEmptyList_ThrowsInvalidOperationException()
        {
            Assert.ThrowsException<InvalidOperationException>(() => StatisticsUtility.Median(null));
            Assert.ThrowsException<InvalidOperationException>(() => StatisticsUtility.Median(new List<long>()));
        }

        [TestMethod]
        public void Median_SingleElement_ReturnsElement()
        {
            Assert.AreEqual(42f, StatisticsUtility.Median([42L]));
        }

        [TestMethod]
        public void Median_OddElementCount_ReturnsMiddleValueAndDoesNotMutateInput()
        {
            var values = new List<long> { 50L, 10L, 40L, 20L, 30L };
            float result = StatisticsUtility.Median(values);

            Assert.AreEqual(30f, result);
            CollectionAssert.AreEqual(new List<long> { 50L, 10L, 40L, 20L, 30L }, values);
        }

        [TestMethod]
        public void Median_EvenElementCount_ReturnsAverageOfTwoMiddleValues()
        {
            var values = new List<long> { 40L, 10L, 25L, 20L };
            Assert.AreEqual(22.5f, StatisticsUtility.Median(values), 0.0001f);
        }
    }
}
