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

        [TestMethod]
        public void Median_TwoElementsAndLargeUnsortedAndDuplicateInputs_MatchExactSortedMedian()
        {
            Assert.AreEqual(15f, StatisticsUtility.Median([20L, 10L]), 0.0001f);
            Assert.AreEqual(7f, StatisticsUtility.Median([7L, 7L, 7L, 7L, 7L, 7L, 7L, 7L, 7L, 7L, 7L, 7L, 7L, 7L, 7L, 7L, 7L, 7L, 7L, 7L]), 0.0001f);

            var rng = new Random(12345);
            foreach (int size in new[] { 17, 18, 50, 51, 256, 257 })
            {
                var input = new List<long>(size);
                for (int i = 0; i < size; i++)
                {
                    input.Add(rng.Next(-500, 500));
                }

                var sorted = new long[size];
                input.CopyTo(sorted);
                Array.Sort(sorted);
                float expected = (size & 1) == 1
                    ? sorted[size / 2]
                    : (sorted[size / 2 - 1] + sorted[size / 2]) / 2f;

                Assert.AreEqual(expected, StatisticsUtility.Median(input), 0.0001f, $"Mismatch for size={size}");
            }
        }
    }
}
