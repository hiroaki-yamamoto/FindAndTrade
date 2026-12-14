using HarmonyLib;
using MGAutoSell.Query;
using UnityEngine;
using Verse;

namespace MGAutoSell
{
    /// <summary>
    /// RimWorld mod entry point responsible for settings registration, custom parser registration, and applying Harmony patches.
    /// </summary>
    public class Mod : Verse.Mod
    {
        /// <summary>
        /// Active mod settings instance.
        /// </summary>
        public static volatile Settings Settings;

        /// <summary>
        /// Active mod singleton instance.
        /// </summary>
        public static volatile Mod Instance;

        /// <summary>
        /// Initializes a new instance of the <see cref="Mod"/> class.
        /// </summary>
        /// <param name="content">The loaded <see cref="ModContentPack"/> metadata.</param>
        public Mod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<Settings>();
            Instance = this;
            ParseHelper.Parsers<PriceTypeRange>.Register(PriceTypeRange.FromString);

            LongEventHandler.ExecuteWhenFinished(() => Settings.Init());
            var harmony = new Harmony(content.PackageId);
            harmony.PatchAll(typeof(Mod).Assembly);
        }

        /// <inheritdoc />
        public override void DoSettingsWindowContents(Rect inRect)
        {
            Settings.DoSettingsWindow(inRect);
        }

        /// <inheritdoc />
        public override string SettingsCategory() => "MGAutoSell.Title".Translate();
    }
}
