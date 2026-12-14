using System;
using System.Collections.Generic;
using System.IO;
using MGAutoSell.Filter;
using TD_Find_Lib;
using UnityEngine;
using Verse;

namespace MGAutoSell.Presets
{
    /// <summary>
    /// Handles persistent storage, file management, and clipboard operations for trade rule presets.
    /// Presets are stored under the RimWorld user save data directory so they are shared across all saves.
    /// </summary>
    public static class TradeRulePresetStorage
    {
        private static readonly object _scribeSync = new();
        private static volatile string _customPresetDirectory;
        private static volatile Func<string> _clipboardGetter = static () => GUIUtility.systemCopyBuffer;
        private static volatile Action<string> _clipboardSetter = static value => GUIUtility.systemCopyBuffer = value;

        /// <summary>
        /// Default subfolder name under RimWorld's SaveData directory for storing presets.
        /// </summary>
        public const string FolderName = "TradeRulePresets";

        /// <summary>
        /// Gets or sets an optional override directory path for storing presets (used for testing).
        /// When <c>null</c>, defaults to <c>Path.Combine(GenFilePaths.SaveDataFolderPath, FolderName)</c>.
        /// </summary>
        public static string CustomPresetDirectory
        {
            get => _customPresetDirectory;
            set => _customPresetDirectory = value;
        }

        /// <summary>
        /// Gets or sets the delegate used to read text from the system clipboard.
        /// </summary>
        public static Func<string> ClipboardGetter
        {
            get => _clipboardGetter;
            set => _clipboardGetter = value;
        }

        /// <summary>
        /// Gets or sets the delegate used to write text to the system clipboard.
        /// </summary>
        public static Action<string> ClipboardSetter
        {
            get => _clipboardSetter;
            set => _clipboardSetter = value;
        }

        /// <summary>
        /// Absolute path to the trade rule presets directory under user's save data.
        /// </summary>
        public static string PresetDirectory
        {
            get
            {
                string dir = CustomPresetDirectory ?? Path.Combine(GenFilePaths.SaveDataFolderPath, FolderName);
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                return dir;
            }
        }

        /// <summary>
        /// Retrieves all saved preset headers, sorted by last modified date descending.
        /// Time complexity: O(N log N) where N is number of preset files.
        /// </summary>
        /// <returns>A list of <see cref="TradeRulePresetHeader"/> objects sorted newest first.</returns>
        public static List<TradeRulePresetHeader> GetPresetHeaders()
        {
            return PresetStorageCore.GetPresetHeaders(
                PresetDirectory,
                static ex => Log.Error($"[FindAndTrade] Failed to get preset headers: {ex}"));
        }

        /// <summary>
        /// Checks if a preset with the specified name already exists.
        /// </summary>
        /// <param name="name">The preset name to check.</param>
        /// <returns><c>true</c> if the corresponding XML file exists; otherwise, <c>false</c>.</returns>
        public static bool PresetExists(string name)
        {
            return PresetStorageCore.PresetExists(PresetDirectory, name, GenFile.SanitizedFileName);
        }

        /// <summary>
        /// Saves trade rules to a preset file using RimWorld's standard SafeSaver / Scribe format.
        /// </summary>
        /// <param name="name">The name of the preset.</param>
        /// <param name="rules">The trade rules to save.</param>
        /// <param name="error">When this method returns <c>false</c>, contains the error message.</param>
        /// <returns><c>true</c> if the preset was saved successfully; otherwise, <c>false</c>.</returns>
        public static bool SavePreset(string name, IEnumerable<TradeRule> rules, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(name))
            {
                error = "Preset name cannot be empty.";
                return false;
            }

            string sanitized = SanitizePresetFileName(name);
            if (string.IsNullOrEmpty(sanitized))
            {
                error = "Invalid preset name.";
                return false;
            }

            try
            {
                string filePath = Path.Combine(PresetDirectory, sanitized + ".xml");
                var preset = new TradeRulePreset(name, rules);

                lock (_scribeSync)
                {
                    SafeSaver.Save(filePath, "TradeRulePreset", () =>
                    {
                        Scribe_Deep.Look(ref preset, "preset");
                    });
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Log.Error($"[FindAndTrade] Failed to save preset '{name}': {ex}");
                return false;
            }
        }

        /// <summary>
        /// Loads a trade rule preset from the specified XML file path.
        /// </summary>
        /// <param name="filePath">The full path to the preset XML file.</param>
        /// <param name="error">When this method returns <c>null</c>, contains the error message.</param>
        /// <returns>The loaded <see cref="TradeRulePreset"/>, or <c>null</c> if loading failed.</returns>
        public static TradeRulePreset LoadPreset(string filePath, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                error = "File does not exist.";
                return null;
            }

            TradeRulePreset preset = null;
            try
            {
                lock (_scribeSync)
                {
                    Scribe.loader.InitLoading(filePath);
                    try
                    {
                        Scribe_Deep.Look(ref preset, "preset");
                    }
                    finally
                    {
                        Scribe.loader.FinalizeLoading();
                    }
                }

                if (preset == null)
                {
                    error = "Failed to load preset data.";
                    return null;
                }

                InitPresetRules(preset);
                return preset;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Log.Error($"[FindAndTrade] Failed to load preset from '{filePath}': {ex}");
                return null;
            }
        }

        /// <summary>
        /// Deletes the specified preset file.
        /// </summary>
        /// <param name="filePath">The full path to the preset file to delete.</param>
        /// <param name="error">When this method returns <c>false</c>, contains the error message.</param>
        /// <returns><c>true</c> if the file was deleted; otherwise, <c>false</c>.</returns>
        public static bool DeletePreset(string filePath, out string error)
        {
            return PresetStorageCore.DeletePreset(
                filePath,
                out error,
                ex => Log.Error($"[FindAndTrade] Failed to delete preset '{filePath}': {ex}"));
        }

        /// <summary>
        /// Copies trade rules to the system clipboard in Scribe XML format.
        /// </summary>
        /// <param name="name">The name to assign to the clipboard preset.</param>
        /// <param name="rules">The trade rules to serialize.</param>
        /// <returns><c>true</c> if the rules were copied successfully; otherwise, <c>false</c>.</returns>
        public static bool CopyToClipboard(string name, IEnumerable<TradeRule> rules)
        {
            try
            {
                var preset = new TradeRulePreset(name, rules);
                string xml;
                lock (_scribeSync)
                {
                    xml = ScribeXmlFromString.SaveAsString(preset);
                }

                ClipboardSetter(xml);
                return true;
            }
            catch (Exception ex)
            {
                Log.Error($"[FindAndTrade] Failed to copy preset to clipboard: {ex}");
                return false;
            }
        }

        /// <summary>
        /// Checks whether the system clipboard currently contains valid <see cref="TradeRulePreset"/> XML data.
        /// </summary>
        /// <returns><c>true</c> if valid preset XML is on the clipboard; otherwise, <c>false</c>.</returns>
        public static bool CanPasteFromClipboard()
        {
            string text = ClipboardGetter();
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            lock (_scribeSync)
            {
                return ScribeXmlFromString.IsValid<TradeRulePreset>(text);
            }
        }

        /// <summary>
        /// Deserializes a <see cref="TradeRulePreset"/> from XML text in the system clipboard.
        /// </summary>
        /// <param name="error">When this method returns <c>null</c>, contains the error message.</param>
        /// <returns>The deserialized <see cref="TradeRulePreset"/>, or <c>null</c> if clipboard contents are invalid.</returns>
        public static TradeRulePreset PasteFromClipboard(out string error)
        {
            error = null;
            string text = ClipboardGetter();
            if (string.IsNullOrEmpty(text))
            {
                error = "Clipboard does not contain valid trade rule preset data.";
                return null;
            }

            try
            {
                TradeRulePreset preset;
                lock (_scribeSync)
                {
                    if (!ScribeXmlFromString.IsValid<TradeRulePreset>(text))
                    {
                        error = "Clipboard does not contain valid trade rule preset data.";
                        return null;
                    }

                    preset = ScribeXmlFromString.LoadFromString<TradeRulePreset>(text);
                }

                if (preset == null)
                {
                    error = "Failed to deserialize trade rule preset from clipboard.";
                    return null;
                }

                InitPresetRules(preset);
                return preset;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Log.Error($"[FindAndTrade] Failed to paste preset from clipboard: {ex}");
                return null;
            }
        }

        /// <summary>
        /// Applies the given preset to the game's trade rules component.
        /// When <paramref name="overwrite"/> is <c>true</c>, existing rules are replaced. Otherwise, rules are appended.
        /// Does NOT modify or touch assigned traders.
        /// </summary>
        /// <param name="comp">The target <see cref="TradeRulesGameComp"/>.</param>
        /// <param name="preset">The preset whose rules should be applied.</param>
        /// <param name="overwrite">Whether to clear existing rules before applying the preset.</param>
        public static void ApplyPreset(TradeRulesGameComp comp, TradeRulePreset preset, bool overwrite)
        {
            if (comp == null || preset == null)
            {
                return;
            }

            ApplyPresetToCollection(comp.tradeRules, preset, overwrite);

            if (Current.Game != null && Find.CurrentMap != null)
            {
                comp.Fetch(Find.CurrentMap, true);
            }
        }

        /// <summary>
        /// Applies the rules from <paramref name="preset"/> to the target <paramref name="targetRules"/> list,
        /// replacing or appending according to <paramref name="overwrite"/>.
        /// </summary>
        /// <param name="targetRules">The target list of <see cref="TradeRule"/>s to modify.</param>
        /// <param name="preset">The source preset.</param>
        /// <param name="overwrite">If <c>true</c>, removes all existing rules from <paramref name="targetRules"/> first.</param>
        public static void ApplyPresetToCollection(IList<TradeRule> targetRules, TradeRulePreset preset, bool overwrite)
        {
            PresetStorageCore.ApplyPresetToCollection(
                targetRules,
                preset?.rules,
                overwrite,
                static rule =>
                {
                    var cloned = rule.Clone();
                    InitRule(cloned);
                    return cloned;
                });
        }

        /// <summary>
        /// Sanitizes a preset name into a safe file name without extension.
        /// </summary>
        /// <param name="name">The raw user-supplied preset name.</param>
        /// <returns>A sanitized file name, or an empty string if <paramref name="name"/> contains no valid characters.</returns>
        public static string SanitizePresetFileName(string name)
        {
            return PresetStorageCore.SanitizePresetFileName(name, GenFile.SanitizedFileName);
        }

        private static void InitPresetRules(TradeRulePreset preset)
        {
            if (preset?.rules == null)
            {
                return;
            }

            for (int i = 0; i < preset.rules.Count; i++)
            {
                InitRule(preset.rules[i]);
            }
        }

        private static void InitRule(TradeRule rule)
        {
            if (rule == null)
            {
                return;
            }

            rule.search?.Changed();
            rule.ExportBuffer = rule.Export.ToString();
            rule.ImportBuffer = rule.Import.ToString();
        }
    }
}
