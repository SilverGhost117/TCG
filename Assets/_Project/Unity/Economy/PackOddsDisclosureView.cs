using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace Aethercrown.Unity.Economy
{
    /// <summary>
    /// Read-only Unity UI compliance panel displaying randomized pack drop rates, pity progress,
    /// Dust rules (fed from Docs/PACK_ECONOMY.md), and optional Steam AI 2D art disclosure metadata.
    /// </summary>
    public sealed class PackOddsDisclosureView : MonoBehaviour
    {
        [Header("Disclosure UI Labels")]
        [SerializeField] private Text _disclosureBodyText = null;
        [SerializeField] private Text _pitySummaryText = null;
        [SerializeField] private GameObject _panelRoot = null;

        private PackOddsDisclosureData _disclosureData;

        /// <summary>Gets the currently loaded read-only odds disclosure model.</summary>
        public PackOddsDisclosureData DisclosureData => _disclosureData;

        private void Awake()
        {
            LoadFromProjectDocsIfUnset();
        }

        /// <summary>
        /// Explicitly injects a pre-loaded <see cref="PackOddsDisclosureData"/> model.
        /// </summary>
        public void SetDisclosureData(PackOddsDisclosureData data)
        {
            _disclosureData = data ?? PackOddsDisclosureData.FromConfig(PackEconomyConfig.Baseline);
        }

        /// <summary>
        /// Refreshes the read-only disclosure UI from current account pity counters and optional platform disclosure copy.
        /// </summary>
        public void Refresh(PlayerCollectionState account, string aiArtDisclosureNote = null)
        {
            LoadFromProjectDocsIfUnset();

            int epicCount = account != null ? account.PacksSinceLastEpic : 0;
            int legCount = account != null ? account.PacksSinceLastLegendary : 0;

            if (_disclosureBodyText != null)
            {
                _disclosureBodyText.text = _disclosureData.FormatPlayerFacingDisclosure(
                    epicCount,
                    legCount,
                    aiArtDisclosureNote);
            }

            if (_pitySummaryText != null)
            {
                _pitySummaryText.text =
                    "Epic Pity: " + epicCount + "/" + _disclosureData.EpicPityThreshold +
                    "  |  Legendary Pity: " + legCount + "/" + _disclosureData.LegendaryPityThreshold;
            }
        }

        /// <summary>Toggles visibility of the odds disclosure panel.</summary>
        public void SetVisible(bool visible)
        {
            if (_panelRoot != null)
            {
                _panelRoot.SetActive(visible);
            }
            else
            {
                gameObject.SetActive(visible);
            }
        }

        private void LoadFromProjectDocsIfUnset()
        {
            if (_disclosureData != null)
            {
                return;
            }

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string docPath = Path.Combine(projectRoot, PackOddsDisclosureData.DefaultRelativeDocPath);
            _disclosureData = PackOddsDisclosureData.LoadFromFileOrFallback(docPath, PackEconomyConfig.Baseline);
        }
    }
}
