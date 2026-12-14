using System;
using System.Collections.Generic;

namespace MGAutoSell.Common
{
    /// <summary>
    /// Provides pure collection manipulation, eligibility checks, sorting comparisons, and UI label helpers.
    /// </summary>
    public static class DomainHelpers
    {
        /// <summary>
        /// Reorders an element in <paramref name="list"/> from <paramref name="from"/> to the target insertion index <paramref name="to"/>.
        /// </summary>
        public static void ReorderList<T>(IList<T> list, int from, int to)
        {
            if (list == null || from < 0 || from >= list.Count || from == to)
            {
                return;
            }

            var obj = list[from];
            list.RemoveAt(from);
            int targetIndex = from < to ? to - 1 : to;
            targetIndex = Math.Clamp(targetIndex, 0, list.Count);
            list.Insert(targetIndex, obj);
        }

        /// <summary>
        /// Evaluates whether autonomous bartering should be skipped for a colonist.
        /// </summary>
        public static bool ShouldSkipBarterForPawn(bool hasRules, bool autoTrade, bool isAllowedTrader, bool forced)
        {
            if (!hasRules)
            {
                return true;
            }

            return !forced && (!autoTrade || !isAllowedTrader);
        }

        /// <summary>
        /// Evaluates whether an item definition is eligible to be designated as junk.
        /// </summary>
        public static bool IsDefDesignatableAsJunk(bool isSellableOrAll, bool everHaulable) =>
            isSellableOrAll && everHaulable;

        /// <summary>
        /// Compares two negotiator entries, ordering ideology leaders first and higher improvement values second.
        /// </summary>
        public static int CompareTraders(bool aIsLeader, float aImprovement, bool bIsLeader, float bImprovement)
        {
            int leaderCompare = bIsLeader.CompareTo(aIsLeader);
            return leaderCompare != 0 ? leaderCompare : bImprovement.CompareTo(aImprovement);
        }

        /// <summary>
        /// Appends <paramref name="extraLabel"/> to <paramref name="baseLabel"/> when stack scanning is enabled.
        /// </summary>
        public static string AppendRuleLabel(bool scanEveryStack, string baseLabel, string extraLabel)
        {
            if (!scanEveryStack || string.IsNullOrEmpty(extraLabel))
            {
                return baseLabel;
            }

            return baseLabel + extraLabel;
        }

        /// <summary>
        /// Toggles membership of <paramref name="item"/> in <paramref name="set"/>.
        /// </summary>
        /// <returns><c>true</c> if <paramref name="item"/> was added; <c>false</c> if it was removed or invalid.</returns>
        public static bool ToggleMembership<T>(ISet<T> set, T item) where T : class
        {
            if (set == null || item == null)
            {
                return false;
            }

            if (set.Add(item))
            {
                return true;
            }

            set.Remove(item);
            return false;
        }
    }
}
