using System;
using System.Collections.Generic;
using System.IO;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Import;
using Aethercrown.Unity.Cards;
using UnityEditor;
using UnityEngine;

namespace Aethercrown.Editor
{
    /// <summary>
    /// Unity Editor importer that validates Docs/CARD_DATABASE.csv via <see cref="CardCsvImporter"/>
    /// and synchronizes <see cref="CardDefinitionAsset"/> and <see cref="CardDatabaseAsset"/> ScriptableObjects
    /// under Assets/_Project/ScriptableObjects/Cards/.
    /// </summary>
    public static class CardDatabaseEditorImporter
    {
        /// <summary>Asset folder where generated card ScriptableObjects are stored.</summary>
        public const string OutputCardsFolder = "Assets/_Project/ScriptableObjects/Cards";

        /// <summary>Asset path of the master CardDatabaseAsset ScriptableObject.</summary>
        public const string DatabaseAssetPath = OutputCardsFolder + "/CardDatabase.asset";

        /// <summary>
        /// Resolves the absolute path to Docs/CARD_DATABASE.csv relative to the Unity project root.
        /// </summary>
        public static string GetDefaultCsvAbsolutePath()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return Path.Combine(projectRoot, CardCsvSchema.DefaultRelativeCsvPath);
        }

        /// <summary>
        /// Menu command that validates Docs/CARD_DATABASE.csv without writing ScriptableObject assets.
        /// </summary>
        [MenuItem("Aethercrown/Cards/Validate CARD_DATABASE.csv")]
        public static void ValidateDefaultCsvMenu()
        {
            string csvPath = GetDefaultCsvAbsolutePath();
            var importer = new CardCsvImporter();
            CardCsvImportResult result = importer.ImportFromFile(csvPath);

            if (!result.IsSuccess)
            {
                LogValidationErrors(csvPath, result);
                return;
            }

            Debug.Log(
                "[Aethercrown] Validation succeeded for '" + csvPath +
                "': " + result.Cards.Count + " valid card(s) verified.");
        }

        /// <summary>
        /// Menu command that validates Docs/CARD_DATABASE.csv and generates/updates ScriptableObject assets.
        /// </summary>
        [MenuItem("Aethercrown/Cards/Import CARD_DATABASE.csv to ScriptableObjects")]
        public static void ImportDefaultCsvMenu()
        {
            string csvPath = GetDefaultCsvAbsolutePath();
            ImportFromCsvPath(csvPath);
        }

        /// <summary>
        /// Imports cards from the specified CSV path into ScriptableObjects under <see cref="OutputCardsFolder"/>.
        /// Aborts without modifying assets if any validation error occurs.
        /// </summary>
        public static CardCsvImportResult ImportFromCsvPath(string csvAbsolutePath)
        {
            var importer = new CardCsvImporter();
            CardCsvImportResult result = importer.ImportFromFile(csvAbsolutePath);

            if (!result.IsSuccess)
            {
                LogValidationErrors(csvAbsolutePath, result);
                return result;
            }

            EnsureFolderExists(OutputCardsFolder);

            var importedAssets = new List<CardDefinitionAsset>(result.Cards.Count);
            var activeAssetPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < result.Cards.Count; i++)
            {
                CardData card = result.Cards[i];
                string assetPath = OutputCardsFolder + "/" + card.CardId + ".asset";
                activeAssetPaths.Add(assetPath);

                CardDefinitionAsset asset = AssetDatabase.LoadAssetAtPath<CardDefinitionAsset>(assetPath);
                if (asset == null)
                {
                    asset = ScriptableObject.CreateInstance<CardDefinitionAsset>();
                    asset.name = card.CardId;
                    asset.PopulateFrom(card);
                    AssetDatabase.CreateAsset(asset, assetPath);
                }
                else
                {
                    asset.PopulateFrom(card);
                    EditorUtility.SetDirty(asset);
                }

                importedAssets.Add(asset);
            }

            RemoveStaleCardAssets(activeAssetPaths);

            CardDatabaseAsset databaseAsset = AssetDatabase.LoadAssetAtPath<CardDatabaseAsset>(DatabaseAssetPath);
            if (databaseAsset == null)
            {
                databaseAsset = ScriptableObject.CreateInstance<CardDatabaseAsset>();
                databaseAsset.name = "CardDatabase";
                databaseAsset.SetCards(importedAssets);
                AssetDatabase.CreateAsset(databaseAsset, DatabaseAssetPath);
            }
            else
            {
                databaseAsset.SetCards(importedAssets);
                EditorUtility.SetDirty(databaseAsset);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log(
                "[Aethercrown] Imported " + importedAssets.Count +
                " card(s) from '" + csvAbsolutePath + "' into '" + OutputCardsFolder + "'.");

            return result;
        }

        private static void RemoveStaleCardAssets(HashSet<string> activeAssetPaths)
        {
            string[] existingGuids = AssetDatabase.FindAssets("t:CardDefinitionAsset", new[] { OutputCardsFolder });
            for (int i = 0; i < existingGuids.Length; i++)
            {
                string existingPath = AssetDatabase.GUIDToAssetPath(existingGuids[i]);
                if (!activeAssetPaths.Contains(existingPath))
                {
                    AssetDatabase.DeleteAsset(existingPath);
                }
            }
        }

        private static void EnsureFolderExists(string assetFolderPath)
        {
            string[] segments = assetFolderPath.Split('/');
            string current = segments[0];
            for (int i = 1; i < segments.Length; i++)
            {
                string next = current + "/" + segments[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, segments[i]);
                }

                current = next;
            }
        }

        private static void LogValidationErrors(string csvPath, CardCsvImportResult result)
        {
            Debug.LogError(
                "[Aethercrown] Card CSV import aborted for '" + csvPath + "' with " +
                result.Errors.Count + " validation error(s):");
            for (int i = 0; i < result.Errors.Count; i++)
            {
                Debug.LogError("  - " + result.Errors[i]);
            }
        }
    }
}
