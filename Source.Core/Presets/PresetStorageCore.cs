using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace MGAutoSell.Presets
{
    /// <summary>
    /// Provides RimWorld-independent file management, timestamp serialization, file-name sanitization,
    /// and rule-collection application helpers for trade rule presets.
    /// </summary>
    public static class PresetStorageCore
    {
        /// <summary>
        /// Formats a UTC timestamp using ISO 8601 round-trip format under <see cref="CultureInfo.InvariantCulture"/>.
        /// </summary>
        public static string FormatCreatedAt(DateTime createdAt) =>
            createdAt.ToString("o", CultureInfo.InvariantCulture);

        /// <summary>
        /// Parses a serialized preset timestamp using ISO 8601 round-trip, invariant culture, and current culture fallbacks.
        /// </summary>
        public static DateTime ParseCreatedAt(string createdAtStr, Func<DateTime> fallbackNow = null)
        {
            if (!string.IsNullOrEmpty(createdAtStr))
            {
                if (DateTime.TryParse(createdAtStr, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsedDate) ||
                    DateTime.TryParse(createdAtStr, CultureInfo.CurrentCulture, DateTimeStyles.None, out parsedDate) ||
                    DateTime.TryParse(createdAtStr, out parsedDate))
                {
                    return parsedDate;
                }
            }

            return fallbackNow?.Invoke() ?? DateTime.UtcNow;
        }

        /// <summary>
        /// Sanitizes a preset name into a safe file name without extension.
        /// </summary>
        public static string SanitizePresetFileName(string name, Func<string, string> externalSanitizer = null)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return string.Empty;
            }

            string trimmed = name.Trim();
            if (externalSanitizer != null)
            {
                try
                {
                    return externalSanitizer(trimmed);
                }
                catch
                {
                    // Fall back to portable invalid-character stripping when RimWorld runtime is absent.
                }
            }

            var invalidChars = Path.GetInvalidFileNameChars();
            var chars = trimmed.ToCharArray();
            int writeIdx = 0;
            for (int i = 0; i < chars.Length; i++)
            {
                if (Array.IndexOf(invalidChars, chars[i]) < 0)
                {
                    chars[writeIdx++] = chars[i];
                }
            }

            return new string(chars, 0, writeIdx);
        }

        /// <summary>
        /// Retrieves all XML preset headers from <paramref name="directory"/> sorted by last modified time descending.
        /// </summary>
        /// <remarks>
        /// Time Complexity: O(N log N) where N is the number of XML preset files.
        /// </remarks>
        public static List<TradeRulePresetHeader> GetPresetHeaders(string directory, Action<Exception> onError = null)
        {
            var list = new List<TradeRulePresetHeader>();
            try
            {
                if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
                {
                    return list;
                }

                var files = Directory.GetFiles(directory, "*.xml");
                for (int i = 0; i < files.Length; i++)
                {
                    list.Add(new TradeRulePresetHeader(files[i]));
                }

                list.Sort(static (a, b) => b.LastWriteTime.CompareTo(a.LastWriteTime));
            }
            catch (Exception ex)
            {
                onError?.Invoke(ex);
            }

            return list;
        }

        /// <summary>
        /// Checks whether a preset XML file with the specified <paramref name="name"/> exists inside <paramref name="directory"/>.
        /// </summary>
        public static bool PresetExists(string directory, string name, Func<string, string> externalSanitizer = null)
        {
            if (string.IsNullOrEmpty(directory))
            {
                return false;
            }

            string sanitized = SanitizePresetFileName(name, externalSanitizer);
            if (string.IsNullOrEmpty(sanitized))
            {
                return false;
            }

            string path = Path.Combine(directory, sanitized + ".xml");
            return File.Exists(path);
        }

        /// <summary>
        /// Deletes the preset file at <paramref name="filePath"/> if it exists.
        /// </summary>
        public static bool DeletePreset(string filePath, out string error, Action<Exception> onError = null)
        {
            error = null;
            try
            {
                if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                {
                    File.Delete(filePath);
                    return true;
                }

                error = "File does not exist.";
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                onError?.Invoke(ex);
                return false;
            }
        }

        /// <summary>
        /// Applies rules from <paramref name="sourceRules"/> to <paramref name="targetRules"/>, replacing or appending
        /// according to <paramref name="overwrite"/>.
        /// </summary>
        public static void ApplyPresetToCollection<TRule>(
            IList<TRule> targetRules,
            IReadOnlyList<TRule> sourceRules,
            bool overwrite,
            Func<TRule, TRule> cloneAndInit)
            where TRule : class
        {
            if (targetRules == null || sourceRules == null || cloneAndInit == null)
            {
                return;
            }

            if (overwrite)
            {
                while (targetRules.Count > 0)
                {
                    targetRules.RemoveAt(targetRules.Count - 1);
                }
            }

            for (int i = 0; i < sourceRules.Count; i++)
            {
                var rule = sourceRules[i];
                if (rule != null)
                {
                    targetRules.Add(cloneAndInit(rule));
                }
            }
        }
    }
}
