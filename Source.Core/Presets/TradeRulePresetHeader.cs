using System;
using System.IO;

namespace MGAutoSell.Presets
{
    /// <summary>
    /// Metadata header for a saved trade rule preset file.
    /// </summary>
    public class TradeRulePresetHeader
    {
        /// <summary>
        /// Gets the display name of the preset (file name without extension).
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Gets the full file system path to the preset XML file.
        /// </summary>
        public string FilePath { get; }

        /// <summary>
        /// Gets the last modified timestamp of the preset file, or <see cref="DateTime.MinValue"/> if unavailable.
        /// </summary>
        public DateTime LastWriteTime { get; }

        /// <summary>
        /// Initializes a new instance of the <see cref="TradeRulePresetHeader"/> class from a file path.
        /// </summary>
        /// <param name="filePath">The path to the preset XML file.</param>
        public TradeRulePresetHeader(string filePath)
        {
            FilePath = filePath;
            Name = Path.GetFileNameWithoutExtension(filePath);
            try
            {
                LastWriteTime = File.GetLastWriteTime(filePath);
            }
            catch
            {
                LastWriteTime = DateTime.MinValue;
            }
        }
    }
}
