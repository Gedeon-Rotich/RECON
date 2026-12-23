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

        private static readonly int BaseColorId =
            Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId =
            Shader.PropertyToID("_Color");

        private LootItem lootItem;
        private MaterialPropertyBlock propertyBlock;

        private void Awake()
        {
            lootItem = GetComponent<LootItem>();
            propertyBlock = new MaterialPropertyBlock();

            if (targetRenderers == null || targetRenderers.Length == 0)
                targetRenderers = GetComponentsInChildren<Renderer>(true);

            ApplyRarityColor();
        }

        public void ApplyRarityColor()
        {
            if (lootItem == null)
                lootItem = GetComponent<LootItem>();

            if (lootItem == null || targetRenderers == null)
                return;

            if (propertyBlock == null)
                propertyBlock = new MaterialPropertyBlock();

            Color rarityColor = GetRarityColor(lootItem.Rarity);

            foreach (Renderer targetRenderer in targetRenderers)
            {
                if (targetRenderer == null)
                    continue;

                // Property blocks avoid creating per-renderer material copies.
                targetRenderer.GetPropertyBlock(propertyBlock);
                propertyBlock.SetColor(BaseColorId, rarityColor);
                propertyBlock.SetColor(ColorId, rarityColor);
                targetRenderer.SetPropertyBlock(propertyBlock);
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