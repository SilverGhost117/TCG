namespace Aethercrown.Core.Competitive
{
    /// <summary>
    /// Competitive ladder tiers from Bronze to Aether Master.
    /// Bronze through Diamond each contain Divisions III, II, and I (0..99 LP each);
    /// Aether Master is the apex uncapped Master Points tier (Division 0).
    /// </summary>
    public enum RankTier
    {
        Bronze = 0,
        Silver = 1,
        Gold = 2,
        Platinum = 3,
        Diamond = 4,
        AetherMaster = 5
    }
}
