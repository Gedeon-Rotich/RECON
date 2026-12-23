
using UnityEngine;

namespace RECON
{
    [RequireComponent(typeof(LootItem))]
    public class LootRarityVisual : MonoBehaviour
    {
        [Header("Visual Settings")]
        [SerializeField] private Renderer[] targetRenderers;

        [Header("Rarity Colours")]
        [SerializeField] private Color commonColor = Color.white;
        [SerializeField] private Color uncommonColor = Color.green;
        [SerializeField] private Color rareColor = Color.blue;
        [SerializeField] private Color epicColor = new Color(0.6f, 0.1f, 0.9f);
        [SerializeField] private Color legendaryColor = new Color(1f, 0.75f, 0f);

        private LootItem lootItem;

        private void Awake()
        {
            lootItem = GetComponent<LootItem>();
            ApplyRarityColor();
        }

        public void ApplyRarityColor()
        {
            if (lootItem == null)
                lootItem = GetComponent<LootItem>();

            if (lootItem == null || targetRenderers == null)
                return;

            Color rarityColor = GetRarityColor(lootItem.Rarity);

            foreach (Renderer targetRenderer in targetRenderers)
            {
                if (targetRenderer == null)
                    continue;

                foreach (Material material in targetRenderer.materials)
                {
                    if (material.HasProperty("_BaseColor"))
                        material.SetColor("_BaseColor", rarityColor);
                    else if (material.HasProperty("_Color"))
                        material.SetColor("_Color", rarityColor);
                }
            }
        }

        private Color GetRarityColor(LootRarity rarity)
        {
            switch (rarity)
            {
                case LootRarity.Common:
                    return commonColor;

                case LootRarity.Uncommon:
                    return uncommonColor;

                case LootRarity.Rare:
                    return rareColor;

                case LootRarity.Epic:
                    return epicColor;

                case LootRarity.Legendary:
                    return legendaryColor;

                default:
                    return Color.white;
            }
        }
    }
}
