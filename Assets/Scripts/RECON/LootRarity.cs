namespace RECON
{
    /// <summary>
    /// Ordered loot rarity levels. Explicit numeric values keep saved or
    /// networked rarity data stable if new tiers are added in the future.
    /// </summary>
    public enum LootRarity
    {
        Common = 0,
        Uncommon = 1,
        Rare = 2,
        Epic = 3,
        Legendary = 4
    }
}