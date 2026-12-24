using System;
using System.IO;
using Aethercrown.Core.Import;
using UnityEngine;

namespace Aethercrown.Unity.Import
{
    /// <summary>
    /// Thin Unity runtime adapter around <see cref="CardCsvImporter"/> for loading card catalogs from
    /// Unity <see cref="TextAsset"/> objects, StreamingAssets, or filesystem paths.
    /// All parsing and schema validation execute inside Aethercrown.Core.
    /// </summary>
    public static class RuntimeCardCsvLoader
    {
        /// <summary>
        /// Parses and validates a Unity <see cref="TextAsset"/> containing CSV text.
        /// </summary>
        public static CardCsvImportResult LoadFromTextAsset(TextAsset csvTextAsset, bool logErrors = true)
        {
            var importer = new CardCsvImporter();
            string content = csvTextAsset != null ? csvTextAsset.text : string.Empty;
            CardCsvImportResult result = importer.ImportFromString(content);
            LogIfFailed(result, csvTextAsset != null ? csvTextAsset.name : "<null TextAsset>", logErrors);
            return result;
        }

        /// <summary>
        /// Parses and validates a CSV file from an explicit filesystem path.
        /// </summary>
        public static CardCsvImportResult LoadFromFile(string filePath, bool logErrors = true)
        {
            var importer = new CardCsvImporter();
            CardCsvImportResult result = importer.ImportFromFile(filePath);
            LogIfFailed(result, filePath ?? "<null path>", logErrors);
            return result;
        }

        /// <summary>
        /// Parses and validates a CSV file located inside <see cref="Application.streamingAssetsPath"/>.
        /// </summary>
        public static CardCsvImportResult LoadFromStreamingAssets(string relativePath, bool logErrors = true)
        {
            if (string.IsNullOrWhiteSpace(relativePath))
            {
                throw new ArgumentException("Relative path cannot be null or whitespace.", nameof(relativePath));
            }

            string fullPath = Path.Combine(Application.streamingAssetsPath, relativePath);
            return LoadFromFile(fullPath, logErrors);
        }

        private static void LogIfFailed(CardCsvImportResult result, string sourceLabel, bool logErrors)
        {
            if (!logErrors || result.IsSuccess)
            {
                return;
            }

            Debug.LogError(
                "[Aethercrown] Card CSV import failed for '" + sourceLabel + "' with " +
                result.Errors.Count + " error(s):");
            for (int i = 0; i < result.Errors.Count; i++)
            {
                Debug.LogError("  - " + result.Errors[i]);
            }
        }
    }
}
