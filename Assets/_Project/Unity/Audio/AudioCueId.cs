namespace Aethercrown.Unity.Audio
{
    /// <summary>
    /// Audio cue identifiers matching Docs/AUDIO_SPEC.md for BGM, SFX, and Stingers.
    /// </summary>
    public enum AudioCueId
    {
        None = 0,

        // Music Loops (Assets/_Project/Audio/BGM/)
        BgmMainMenuLoop = 1,
        BgmMatchLoop = 2,

        // Card, UI & Combat SFX (Assets/_Project/Audio/SFX/)
        SfxCardDraw = 10,
        SfxCardHover = 11,
        SfxPlayUnit = 12,
        SfxPlaySpell = 13,
        SfxPlayRelic = 14,
        SfxCombatHit = 15,
        SfxBarrierShatter = 16,
        SfxBaneTrigger = 17,
        SfxEvolutionTransform = 18,
        SfxCardDestroyed = 19,
        SfxTurnStart = 20,
        SfxButtonClick = 21,

        // Match Stingers & Pack Reveal Fanfares (Assets/_Project/Audio/Stingers/)
        StgVictory = 30,
        StgDefeat = 31,
        StgPackOpen = 32,
        StgRevealEpic = 33,
        StgRevealLegendary = 34
    }
}
