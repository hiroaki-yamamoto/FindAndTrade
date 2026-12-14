using System.Collections.Generic;
using MGAutoSell.Filter;
using MGAutoSell.Records;

namespace MGAutoSell.Core.Tests
{
    internal sealed class TestDef(string defName, string label = null)
    {
        public string DefName { get; } = defName;
        public string Label { get; } = label ?? defName;
    }

    internal sealed class TestThing(TestDef def, int stackCount = 1, string tag = null)
    {
        public TestDef Def { get; } = def;
        public int StackCount { get; set; } = stackCount;
        public string Tag { get; } = tag;
    }

    internal sealed class TestRule : ITradeRuleSpec
    {
        public string Name { get; set; } = "Rule";
        public int Import { get; set; }
        public int Export { get; set; }
        public bool Enabled { get; set; } = true;
        public TradeRuleAggregation Aggregation { get; set; } = TradeRuleAggregation.ThingDef;
        public TradeMode Mode { get; set; } = TradeMode.Export;
        public List<TestDef> AllItems { get; set; }
        public bool HasQueries { get; set; } = true;
    }

    internal sealed class TestTradeable
    {
        public TestDef Def { get; init; }
        public bool IsCurrency { get; init; }
        public List<TestThing> ColonyStacks { get; set; } = [];
        public List<TestThing> TraderStacks { get; set; } = [];
        public int CountToTransfer { get; set; }

        public bool HasAnyThing => ColonyStacks.Count > 0 || TraderStacks.Count > 0;
        public TestThing AnyThing => ColonyStacks.Count > 0 ? ColonyStacks[0] : (TraderStacks.Count > 0 ? TraderStacks[0] : null);
        public TestThing FirstThingTrader => TraderStacks.Count > 0 ? TraderStacks[0] : null;

        public int ColonyCount
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < ColonyStacks.Count; i++) sum += ColonyStacks[i].StackCount;
                return sum;
            }
        }

        public int TraderCount
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < TraderStacks.Count; i++) sum += TraderStacks[i].StackCount;
                return sum;
            }
        }
    }

    internal sealed record TestRuleRecord(TestDef Item, int Count) : ICountEntry
    {
        public string DisplayLabel => !string.IsNullOrEmpty(Item?.Label) ? Item.Label : null;
        public string FallbackName => Item?.DefName;
    }

    internal sealed record TestRuleUsage(
        List<TestRuleRecord> Items,
        (ItemAndLabel<int> min, ItemAndLabel<int> max) Range);

    internal sealed record TestSellRecord(
        TestDef Item,
        int Count,
        ItemAndLabel<float> Total,
        ItemAndLabel<float> Price);

    internal sealed record TestPotentialItem(TestDef Item, string Rule);

    internal sealed record TestTraderRecord(
        string PawnName,
        int? PawnId,
        float Improvement,
        bool IsLeader);
}
