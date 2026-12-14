using System;
using System.Collections.Generic;

namespace MGAutoSell
{
    /// <summary>
    /// Provides statistical helper functions for performance benchmarking and UI render time analysis.
    /// </summary>
    /// <remarks>
    /// All methods in this class are designed to minimize heap allocations and avoid LINQ iterator overhead.
    /// </remarks>
    public static class StatisticsUtility
    {
        /// <summary>
        /// Computes the statistical median of a non-empty list of 64-bit integer values.
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(N) expected time (O(N log N) worst-case via Introselect fallback) where N is the number of
        /// elements in <paramref name="values"/>, avoiding a full sort in the common case.
        /// Space Complexity: O(N) for a single contiguous <see cref="long"/> array copy so the input list is not mutated.
        /// </remarks>
        /// <param name="values">The list of sample values to evaluate. Must not be null or empty.</param>
        /// <returns>
        /// The middle value if <paramref name="values"/> has an odd count, or the arithmetic mean of the two middle values
        /// if <paramref name="values"/> has an even count.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// Thrown when <paramref name="values"/> is <c>null</c> or contains no elements.
        /// </exception>
        /// <example>
        /// <code>
        /// var oddSamples = new List&lt;long&gt; { 30L, 10L, 20L };
        /// float oddMedian = StatisticsUtility.Median(oddSamples); // Returns 20f
        ///
        /// var evenSamples = new List&lt;long&gt; { 40L, 10L, 20L, 30L };
        /// float evenMedian = StatisticsUtility.Median(evenSamples); // Returns 25f
        /// </code>
        /// </example>
        public static float Median(IReadOnlyList<long> values)
        {
            if (values == null || values.Count == 0)
            {
                throw new InvalidOperationException("Cannot compute median for empty list.");
            }

            int count = values.Count;
            if (count == 1)
            {
                return values[0];
            }

            if (count == 2)
            {
                return (values[0] + values[1]) / 2f;
            }

            var buffer = new long[count];
            for (int i = 0; i < count; i++)
            {
                buffer[i] = values[i];
            }

            int mid = count >> 1;
            int depthLimit = 2 * BitLength(count);
            long upperMid = IntroSelect(buffer, 0, count - 1, mid, depthLimit);

            if ((count & 1) == 1)
            {
                return upperMid;
            }

            // All elements in buffer[0..mid-1] are <= buffer[mid] after selection, so the lower middle is the max of that prefix.
            long lowerMid = buffer[0];
            for (int i = 1; i < mid; i++)
            {
                if (buffer[i] > lowerMid)
                {
                    lowerMid = buffer[i];
                }
            }

            return (lowerMid + upperMid) / 2f;
        }

        private static int BitLength(int value)
        {
            int bits = 0;
            while (value > 0)
            {
                value >>= 1;
                bits++;
            }

            return bits;
        }

        private static long IntroSelect(long[] buffer, int left, int right, int targetIndex, int depthLimit)
        {
            while (left < right)
            {
                if (right - left <= 16)
                {
                    InsertionSort(buffer, left, right);
                    return buffer[targetIndex];
                }

                if (depthLimit == 0)
                {
                    Array.Sort(buffer, left, right - left + 1);
                    return buffer[targetIndex];
                }

                depthLimit--;
                int pivotIndex = PartitionMedianOfThree(buffer, left, right);
                if (pivotIndex == targetIndex)
                {
                    return buffer[targetIndex];
                }

                if (targetIndex < pivotIndex)
                {
                    right = pivotIndex - 1;
                }
                else
                {
                    left = pivotIndex + 1;
                }
            }

            return buffer[left];
        }

        private static int PartitionMedianOfThree(long[] buffer, int left, int right)
        {
            int mid = left + ((right - left) >> 1);
            if (buffer[mid] < buffer[left])
            {
                (buffer[left], buffer[mid]) = (buffer[mid], buffer[left]);
            }

            if (buffer[right] < buffer[left])
            {
                (buffer[left], buffer[right]) = (buffer[right], buffer[left]);
            }

            if (buffer[right] < buffer[mid])
            {
                (buffer[mid], buffer[right]) = (buffer[right], buffer[mid]);
            }

            long pivot = buffer[mid];
            (buffer[mid], buffer[right]) = (buffer[right], buffer[mid]);

            int storeIndex = left;
            for (int i = left; i < right; i++)
            {
                if (buffer[i] < pivot)
                {
                    (buffer[storeIndex], buffer[i]) = (buffer[i], buffer[storeIndex]);
                    storeIndex++;
                }
            }

            (buffer[storeIndex], buffer[right]) = (buffer[right], buffer[storeIndex]);
            return storeIndex;
        }

        private static void InsertionSort(long[] buffer, int left, int right)
        {
            for (int i = left + 1; i <= right; i++)
            {
                long key = buffer[i];
                int j = i - 1;
                while (j >= left && buffer[j] > key)
                {
                    buffer[j + 1] = buffer[j];
                    j--;
                }

                buffer[j + 1] = key;
            }
        }
    }
}
