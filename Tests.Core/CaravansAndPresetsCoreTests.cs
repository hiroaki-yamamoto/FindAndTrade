using System;
using System.Collections.Generic;
using System.IO;
using MGAutoSell.Caravans;
using MGAutoSell.Common;
using MGAutoSell.Filter;
using MGAutoSell.Presets;
using MGAutoSell.Records;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MGAutoSell.Core.Tests
{
    [TestClass]
    public class CaravansAndPresetsCoreTests
    {
        [TestMethod]
        public void TradeRouteCalculatorCore_EvaluatesPriorityAndSelectsBestRoute()
        {
            Assert.AreEqual(500f, TradeRouteCalculatorCore.CalculateExpectedSales(800f, 500f, 1000f));
            Assert.AreEqual(1000f, TradeRouteCalculatorCore.CalculateExpectedSales(300f, 500f, 1000f));

            Assert.AreEqual(SettlementTradePriority.High, TradeRouteCalculatorCore.EvaluatePriority(500f, 100f, 1000f));
            Assert.AreEqual(SettlementTradePriority.Medium, TradeRouteCalculatorCore.EvaluatePriority(500f, 100f, 500f));
            Assert.AreEqual(SettlementTradePriority.Low, TradeRouteCalculatorCore.EvaluatePriority(300f, 100f, 1000f));
            Assert.AreEqual(SettlementTradePriority.Backup, TradeRouteCalculatorCore.EvaluatePriority(150f, 100f, 1000f));
            Assert.AreEqual(SettlementTradePriority.Backup, TradeRouteCalculatorCore.EvaluatePriority(500f, 0f, 1000f));

            var backup = new TradeRouteData<string>("A", 10f, 5000f, 50f, SettlementTradePriority.Backup);
            var mediumLow = new TradeRouteData<string>("B", 20f, 400f, 50f, SettlementTradePriority.Medium);
            var mediumHigh = new TradeRouteData<string>("C", 25f, 950f, 50f, SettlementTradePriority.Medium);
            var low = new TradeRouteData<string>("D", 15f, 1200f, 50f, SettlementTradePriority.Low);

            var best = TradeRouteCalculatorCore.SelectBestRoute([backup, mediumLow, mediumHigh, low]);
            Assert.AreSame(mediumHigh, best);
            Assert.IsNull(TradeRouteCalculatorCore.SelectBestRoute<TradeRouteData<string>>(null));
        }

        [TestMethod]
        public void SettlementDistanceCache_And_GetBestShuttleForMap_WorkCorrectly()
        {
            var cache = new SettlementDistanceCache<string, string>();
            int calcCalls = 0;
            float Calc(string map, string s)
            {
                calcCalls++;
                return s == "Near" ? 15f : 80f;
            }

            var d1 = cache.GetDistances(
                "Map1",
                ["Near", "Far", "Excluded", null],
                Calc,
                settlementPredicate: s => s == "Excluded",
                maxDistanceForSettlement: _ => 50f);

            Assert.AreEqual(1, d1.Count);
            Assert.AreEqual(15f, d1["Near"]);
            Assert.AreEqual(2, calcCalls);

            var d2 = cache.GetDistances(
                "Map1",
                ["Near", "Far", "Excluded"],
                Calc,
                settlementPredicate: s => s == "Excluded",
                maxDistanceForSettlement: _ => 100f);

            Assert.AreEqual(2, d2.Count);
            Assert.AreEqual(2, calcCalls);

            var shuttles = new[]
            {
                (Map: "Map1", FullHealth: false, Fuel: 500f, Id: 1),
                (Map: "Map1", FullHealth: true, Fuel: 100f, Id: 2),
                (Map: "Map1", FullHealth: true, Fuel: 250f, Id: 3),
                (Map: "Map2", FullHealth: true, Fuel: 999f, Id: 4),
            };
            var shuttleBoxes = new List<object> { shuttles[0], shuttles[1], shuttles[2], shuttles[3] };
            var best = SettlementRoutingCore.GetBestShuttleForMap(
                shuttleBoxes,
                "Map1",
                s => ((ValueTuple<string, bool, float, int>)s).Item1,
                s => ((ValueTuple<string, bool, float, int>)s).Item3,
                s => ((ValueTuple<string, bool, float, int>)s).Item2);

            Assert.AreEqual(3, ((ValueTuple<string, bool, float, int>)best).Item4);

            var silver = new TestDef("Silver");
            var steel = new TestDef("Steel");
            var stock = new List<TestThing> { null, new(steel, 200), new(silver, 1450) };
            Assert.AreEqual(1450, SettlementRoutingCore.GetSilverCountFromStock(stock, silver, static t => t.Def, static t => t.StackCount));
        }

        [TestMethod]
        public void PresetStorageCore_ManagesFilesTimestampsSanitizationAndCollections()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "FindAndTradeCoreTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                Assert.AreEqual(string.Empty, PresetStorageCore.SanitizePresetFileName("   "));
                Assert.AreEqual("MyPreset", PresetStorageCore.SanitizePresetFileName("  MyPreset  "));

                var now = new DateTime(2026, 12, 14, 2, 30, 0, DateTimeKind.Utc);
                string formatted = PresetStorageCore.FormatCreatedAt(now);
                Assert.AreEqual(now, PresetStorageCore.ParseCreatedAt(formatted));

                string fileA = Path.Combine(tempDir, "Alpha.xml");
                string fileB = Path.Combine(tempDir, "Beta.xml");
                File.WriteAllText(fileA, "<TradeRulePreset />");
                File.SetLastWriteTimeUtc(fileA, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
                File.WriteAllText(fileB, "<TradeRulePreset />");
                File.SetLastWriteTimeUtc(fileB, new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));

                Assert.IsTrue(PresetStorageCore.PresetExists(tempDir, "Alpha"));
                Assert.IsFalse(PresetStorageCore.PresetExists(tempDir, "Missing"));

                var headers = PresetStorageCore.GetPresetHeaders(tempDir);
                Assert.AreEqual(2, headers.Count);
                Assert.AreEqual("Beta", headers[0].Name);
                Assert.AreEqual("Alpha", headers[1].Name);

                Assert.IsTrue(PresetStorageCore.DeletePreset(fileA, out string err));
                Assert.IsNull(err);
                Assert.IsFalse(PresetStorageCore.PresetExists(tempDir, "Alpha"));
                Assert.IsFalse(PresetStorageCore.DeletePreset(fileA, out string missingErr));
                Assert.IsNotNull(missingErr);

                var target = new List<TestRule> { new() { Import = 5 } };
                var source = new List<TestRule> { new() { Export = 20 }, null, new() { Export = 30 } };
                PresetStorageCore.ApplyPresetToCollection(target, source, overwrite: false, r => new TestRule { Export = r.Export });
                Assert.AreEqual(3, target.Count);

                PresetStorageCore.ApplyPresetToCollection(target, source, overwrite: true, r => new TestRule { Export = r.Export });
                Assert.AreEqual(2, target.Count);
                Assert.AreEqual(20, target[0].Export);
                Assert.AreEqual(30, target[1].Export);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        }

        [TestMethod]
        public void RuleUsageFormatter_And_DomainHelpers_WorkCorrectly()
        {
            Assert.AreEqual(string.Empty, RuleUsageFormatter.FormatItemsList([]));
            var entries = new List<ICountEntry>
            {
                new TestRuleRecord(new TestDef("Steel", ""), 45),
                new TestRuleRecord(new TestDef("Plasteel", "Plasteel"), 12),
                new TestRuleRecord(null, 5)
            };
            Assert.AreEqual("- Steel x45\n- Plasteel x12\n-  x5", RuleUsageFormatter.FormatItemsList(entries));

            var list = new List<string> { "A", "B", "C", "D" };
            DomainHelpers.ReorderList(list, 0, 3);
            CollectionAssert.AreEqual(new List<string> { "B", "C", "A", "D" }, list);

            Assert.IsTrue(DomainHelpers.ShouldSkipBarterForPawn(false, true, true, true));
            Assert.IsTrue(DomainHelpers.ShouldSkipBarterForPawn(true, false, true, false));
            Assert.IsFalse(DomainHelpers.ShouldSkipBarterForPawn(true, false, false, true));
            Assert.IsFalse(DomainHelpers.ShouldSkipBarterForPawn(true, true, true, false));

            Assert.IsTrue(DomainHelpers.IsDefDesignatableAsJunk(true, true));
            Assert.IsFalse(DomainHelpers.IsDefDesignatableAsJunk(false, true));
            Assert.IsFalse(DomainHelpers.IsDefDesignatableAsJunk(true, false));

            Assert.IsTrue(DomainHelpers.CompareTraders(true, 0.1f, false, 0.9f) < 0);
            Assert.IsTrue(DomainHelpers.CompareTraders(false, 0.3f, false, 0.1f) < 0);

            Assert.AreEqual("Steel - (Metals)", DomainHelpers.AppendRuleLabel(true, "Steel", " - (Metals)"));
            Assert.AreEqual("Steel", DomainHelpers.AppendRuleLabel(false, "Steel", " - (Metals)"));

            var set = new HashSet<string>();
            Assert.IsTrue(DomainHelpers.ToggleMembership(set, "S1"));
            Assert.IsFalse(DomainHelpers.ToggleMembership(set, "S1"));
        }

        [TestMethod]
        public void SettlementDistanceCache_ConcurrentLookups_AreThreadSafe()
        {
            var cache = new SettlementDistanceCache<string, string>();
            var settlements = new[] { "S1", "S2", "S3", "S4", "S5" };

            System.Threading.Tasks.Parallel.For(0, 200, i =>
            {
                var distances = cache.GetDistances(
                    "Map1",
                    settlements,
                    static (_, s) => s[1] - '0');
                Assert.AreEqual(5, distances.Count);
                Assert.AreEqual(3f, distances["S3"]);
            });
        }
    }
}
