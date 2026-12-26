using System;
using System.Collections.Generic;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace Aethercrown.Unity.Audio
{
    /// <summary>
    /// Presentation-only audio director driven by Aethercrown.Core <see cref="GameEvent"/> notifications
    /// and UI presentation hooks, per Docs/AUDIO_SPEC.md.
    /// Provides Master/Music/SFX volume buses, persisted Mute toggle (PlayerPrefs), temporary BGM ducking,
    /// ±4% pitch variance on card SFX, and automatic procedural DSP synthesis fallback via
    /// <see cref="ProceduralAudioSynthesizer"/> so every cue plays cleanly with zero external audio files.
    /// </summary>
    public sealed class AudioManager : MonoBehaviour
    {
        private const float HoverCooldownSeconds = 0.06f;
        private const float HeavyHitDamageThreshold = 4f;
        private const float EvolutionDuckMultiplier = 0.56f; // ~ -5 dB
        private const float LegendaryDuckMultiplier = 0.50f; // ~ -6 dB

        [Header("Audio Sources")]
        [SerializeField] private AudioSource _bgmSource = null;
        [SerializeField] private AudioSource _sfxSource = null;
        [SerializeField] private AudioSource _stingerSource = null;

        [Header("Optional Inspector Clip Overrides (Resources & Procedural Synthesis used if null)")]
        [SerializeField] private AudioClip _bgmMainMenuClip = null;
        [SerializeField] private AudioClip _bgmMatchClip = null;
        [SerializeField] private AudioClip _sfxCardDrawClip = null;
        [SerializeField] private AudioClip _sfxCardHoverClip = null;
        [SerializeField] private AudioClip _sfxPlayUnitClip = null;
        [SerializeField] private AudioClip _sfxPlaySpellClip = null;
        [SerializeField] private AudioClip _sfxPlayRelicClip = null;
        [SerializeField] private AudioClip _sfxCombatHitClip = null;
        [SerializeField] private AudioClip _sfxBarrierShatterClip = null;
        [SerializeField] private AudioClip _sfxBaneTriggerClip = null;
        [SerializeField] private AudioClip _sfxEvolutionTransformClip = null;
        [SerializeField] private AudioClip _sfxCardDestroyedClip = null;
        [SerializeField] private AudioClip _sfxTurnStartClip = null;
        [SerializeField] private AudioClip _sfxButtonClickClip = null;
        [SerializeField] private AudioClip _stgVictoryClip = null;
        [SerializeField] private AudioClip _stgDefeatClip = null;
        [SerializeField] private AudioClip _stgPackOpenClip = null;
        [SerializeField] private AudioClip _stgRevealEpicClip = null;
        [SerializeField] private AudioClip _stgRevealLegendaryClip = null;

        [Header("Settings")]
        [SerializeField] private AudioSettingsData _settings = new AudioSettingsData();
        [SerializeField] private bool _useProceduralSynthesisFallback = true;

        private readonly Dictionary<AudioCueId, AudioClip> _clipCache = new Dictionary<AudioCueId, AudioClip>();
        private readonly List<AudioCueId> _dispatchedCues = new List<AudioCueId>(32);

        private Slider _boundMasterSlider;
        private Slider _boundMusicSlider;
        private Slider _boundSfxSlider;

        private AudioCueId _activeBgmCue = AudioCueId.None;
        private float _duckTimer;
        private float _duckMultiplier = 1f;
        private float _bgmFadeTimer;
        private float _bgmFadeDuration;
        private float _lastHoverTimestamp = -10f;
        private int _pitchCycleIndex;
        private int _synthesizedClipCount;

        /// <summary>Active scene singleton instance, if initialized.</summary>
        public static AudioManager Instance { get; private set; }

        /// <summary>Gets the current Master/Music/SFX volume and mute settings.</summary>
        public AudioSettingsData Settings => _settings;

        /// <summary>Gets whether all audio output is currently muted.</summary>
        public bool IsMuted
        {
            get
            {
                EnsureSettings();
                return _settings.IsMuted;
            }
        }

        /// <summary>Gets the active BGM cue currently playing or requested.</summary>
        public AudioCueId ActiveBgmCue => _activeBgmCue;

        /// <summary>Gets the number of procedural AudioClips synthesized at runtime.</summary>
        public int SynthesizedClipCount => _synthesizedClipCount;

        /// <summary>Gets the ordered history of dispatched cues (used for telemetry &amp; NUnit verification).</summary>
        public IReadOnlyList<AudioCueId> DispatchedCues => _dispatchedCues;

        /// <summary>Raised whenever any audio cue is dispatched.</summary>
        public event Action<AudioCueId> OnCueDispatched;

        /// <summary>Raised whenever the global mute state changes.</summary>
        public event Action<bool> OnMuteStateChanged;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }

            EnsureSettings();
            _settings.LoadFromPrefs();
            EnsureAudioSources();
            ApplyBusVolumes();
        }

        private void OnDestroy()
        {
            UnbindSliders();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            bool dirty = false;

            if (_duckTimer > 0f)
            {
                _duckTimer -= dt;
                if (_duckTimer <= 0f)
                {
                    _duckTimer = 0f;
                    _duckMultiplier = 1f;
                }

                dirty = true;
            }

            if (_bgmFadeDuration > 0f && _bgmFadeTimer > 0f)
            {
                _bgmFadeTimer -= dt;
                if (_bgmFadeTimer <= 0f)
                {
                    _bgmFadeTimer = 0f;
                    if (_bgmSource != null)
                    {
                        _bgmSource.Stop();
                    }
                }

                dirty = true;
            }

            if (dirty)
            {
                ApplyBusVolumes();
            }
        }

        /// <summary>
        /// Maps a Core <see cref="GameEvent"/> to the corresponding Docs/AUDIO_SPEC.md audio cue
        /// using read-only state inspection.
        /// </summary>
        public void HandleGameEvent(GameEvent evt, GameState readOnlyState, int localPlayerSlot = 0)
        {
            if (evt == null)
            {
                return;
            }

            switch (evt)
            {
                case TurnStartedEvent _:
                    PlaySfx(AudioCueId.SfxTurnStart, applyPitchVariance: false, volumeScale: 0.9f);
                    break;

                case CardDrawnEvent _:
                    PlaySfx(AudioCueId.SfxCardDraw, applyPitchVariance: true, volumeScale: 1f);
                    break;

                case CardPlayedEvent played:
                    PlaySfx(ResolveCardPlayCue(played, readOnlyState), applyPitchVariance: false, volumeScale: 1f);
                    break;

                case AttackDeclaredEvent atk:
                {
                    float scale = 1f;
                    CardInstance attacker = readOnlyState != null ? readOnlyState.FindCardByInstanceId(atk.AttackerInstanceId) : null;
                    if (attacker != null && attacker.CurrentAttack >= HeavyHitDamageThreshold)
                    {
                        scale = 1.15f;
                    }

                    PlaySfx(AudioCueId.SfxCombatHit, applyPitchVariance: true, volumeScale: scale);
                    break;
                }

                case UnitDamagedEvent dmg:
                {
                    if (!dmg.BlockedByBarrier && dmg.ActualDamage > 0)
                    {
                        CardInstance source = readOnlyState != null ? readOnlyState.FindCardByInstanceId(dmg.SourceInstanceId) : null;
                        if (source != null && source.HasKeyword(KeywordMask.Bane))
                        {
                            PlaySfx(AudioCueId.SfxBaneTrigger, applyPitchVariance: false, volumeScale: 1f);
                        }
                    }

                    break;
                }

                case BarrierBrokenEvent _:
                    PlaySfx(AudioCueId.SfxBarrierShatter, applyPitchVariance: false, volumeScale: 1f);
                    break;

                case UnitEvolvedEvent _:
                    TriggerBgmDuck(EvolutionDuckMultiplier, 1.2f);
                    PlaySfx(AudioCueId.SfxEvolutionTransform, applyPitchVariance: false, volumeScale: 1f);
                    break;

                case CardDestroyedEvent _:
                    PlaySfx(AudioCueId.SfxCardDestroyed, applyPitchVariance: true, volumeScale: 0.95f);
                    break;

                case MatchEndedEvent ended:
                {
                    FadeOutBgm(0.5f);
                    bool localWon =
                        (ended.Result == MatchResult.Player1Win && localPlayerSlot == 0) ||
                        (ended.Result == MatchResult.Player2Win && localPlayerSlot == 1);
                    PlayStinger(localWon ? AudioCueId.StgVictory : AudioCueId.StgDefeat);
                    break;
                }
            }
        }

        /// <summary>Starts or switches to the Main Menu / Deckbuilder ambient BGM loop.</summary>
        public void PlayMainMenuBgm()
        {
            PlayBgm(AudioCueId.BgmMainMenuLoop);
        }

        /// <summary>Starts or switches to the active Match Tabletop ambient BGM loop.</summary>
        public void PlayMatchBgm()
        {
            PlayBgm(AudioCueId.BgmMatchLoop);
        }

        /// <summary>Plays a crisp tactile UI button click sound.</summary>
        public void PlayButtonClick()
        {
            PlaySfx(AudioCueId.SfxButtonClick, applyPitchVariance: true, volumeScale: 0.85f);
        }

        /// <summary>Plays subtle hover audio with a 0.06s cooldown to prevent sweep spam.</summary>
        public void PlayCardHover()
        {
            float now = Time.unscaledTime;
            if (now - _lastHoverTimestamp < HoverCooldownSeconds)
            {
                return;
            }

            _lastHoverTimestamp = now;
            PlaySfx(AudioCueId.SfxCardHover, applyPitchVariance: true, volumeScale: 0.65f);
        }

        /// <summary>Plays the pack-open foil tear stinger.</summary>
        public void PlayPackOpen()
        {
            PlayStinger(AudioCueId.StgPackOpen);
        }

        /// <summary>Plays the pack reveal audio cue matching the revealed card rarity.</summary>
        public void PlayPackRarityReveal(Rarity rarity)
        {
            switch (rarity)
            {
                case Rarity.Legendary:
                    TriggerBgmDuck(LegendaryDuckMultiplier, 2.8f);
                    PlayStinger(AudioCueId.StgRevealLegendary);
                    break;

                case Rarity.Epic:
                    PlayStinger(AudioCueId.StgRevealEpic);
                    break;

                default:
                    PlaySfx(AudioCueId.SfxCardDraw, applyPitchVariance: true, volumeScale: 0.9f);
                    break;
            }
        }

        /// <summary>Toggles global mute, persists it to PlayerPrefs, and updates active AudioSources.</summary>
        public bool ToggleMute()
        {
            EnsureSettings();
            SetMuted(!_settings.IsMuted);
            return _settings.IsMuted;
        }

        /// <summary>Sets global mute state, persists it to PlayerPrefs, and updates active AudioSources.</summary>
        public void SetMuted(bool muted)
        {
            EnsureSettings();
            _settings.IsMuted = muted;
            _settings.SaveToPrefs();
            ApplyBusVolumes();
            OnMuteStateChanged?.Invoke(_settings.IsMuted);
        }

        /// <summary>Sets Master volume in [0, 1], persists it, and updates active buses.</summary>
        public void SetMasterVolume(float volume)
        {
            EnsureSettings();
            _settings.MasterVolume = volume;
            _settings.SaveToPrefs();
            ApplyBusVolumes();
        }

        /// <summary>Sets Music volume in [0, 1], persists it, and updates the BGM bus.</summary>
        public void SetMusicVolume(float volume)
        {
            EnsureSettings();
            _settings.MusicVolume = volume;
            _settings.SaveToPrefs();
            ApplyBusVolumes();
        }

        /// <summary>Sets SFX/Stinger volume in [0, 1], persists it, and updates SFX buses.</summary>
        public void SetSfxVolume(float volume)
        {
            EnsureSettings();
            _settings.SfxVolume = volume;
            _settings.SaveToPrefs();
            ApplyBusVolumes();
        }

        /// <summary>Binds Unity UI Sliders in the Settings panel to Master/Music/SFX volume controls.</summary>
        public void BindSliders(Slider masterSlider, Slider musicSlider, Slider sfxSlider)
        {
            UnbindSliders();
            EnsureSettings();

            _boundMasterSlider = masterSlider;
            _boundMusicSlider = musicSlider;
            _boundSfxSlider = sfxSlider;

            if (_boundMasterSlider != null)
            {
                _boundMasterSlider.value = _settings.MasterVolume;
                _boundMasterSlider.onValueChanged.AddListener(SetMasterVolume);
            }

            if (_boundMusicSlider != null)
            {
                _boundMusicSlider.value = _settings.MusicVolume;
                _boundMusicSlider.onValueChanged.AddListener(SetMusicVolume);
            }

            if (_boundSfxSlider != null)
            {
                _boundSfxSlider.value = _settings.SfxVolume;
                _boundSfxSlider.onValueChanged.AddListener(SetSfxVolume);
            }
        }

        /// <summary>Clears recorded cue telemetry history.</summary>
        public void ClearTelemetry()
        {
            _dispatchedCues.Clear();
        }

        /// <summary>Maps an <see cref="AudioCueId"/> to its Docs/AUDIO_SPEC.md Resources path.</summary>
        public static string GetResourcePath(AudioCueId cueId)
        {
            switch (cueId)
            {
                case AudioCueId.BgmMainMenuLoop: return "Audio/BGM/BGM_MainMenu_Loop";
                case AudioCueId.BgmMatchLoop: return "Audio/BGM/BGM_Match_Loop";
                case AudioCueId.SfxCardDraw: return "Audio/SFX/SFX_Card_Draw";
                case AudioCueId.SfxCardHover: return "Audio/SFX/SFX_Card_Hover";
                case AudioCueId.SfxPlayUnit: return "Audio/SFX/SFX_Play_Unit";
                case AudioCueId.SfxPlaySpell: return "Audio/SFX/SFX_Play_Spell";
                case AudioCueId.SfxPlayRelic: return "Audio/SFX/SFX_Play_Relic";
                case AudioCueId.SfxCombatHit: return "Audio/SFX/SFX_Combat_Hit";
                case AudioCueId.SfxBarrierShatter: return "Audio/SFX/SFX_Barrier_Shatter";
                case AudioCueId.SfxBaneTrigger: return "Audio/SFX/SFX_Bane_Trigger";
                case AudioCueId.SfxEvolutionTransform: return "Audio/SFX/SFX_Evolution_Transform";
                case AudioCueId.SfxCardDestroyed: return "Audio/SFX/SFX_Card_Destroyed";
                case AudioCueId.SfxTurnStart: return "Audio/SFX/SFX_Turn_Start";
                case AudioCueId.SfxButtonClick: return "Audio/SFX/SFX_Button_Click";
                case AudioCueId.StgVictory: return "Audio/Stingers/STG_Victory";
                case AudioCueId.StgDefeat: return "Audio/Stingers/STG_Defeat";
                case AudioCueId.StgPackOpen: return "Audio/Stingers/STG_Pack_Open";
                case AudioCueId.StgRevealEpic: return "Audio/Stingers/STG_Reveal_Epic";
                case AudioCueId.StgRevealLegendary: return "Audio/Stingers/STG_Reveal_Legendary";
                default: return string.Empty;
            }
        }

        private void PlayBgm(AudioCueId cueId)
        {
            _activeBgmCue = cueId;
            _bgmFadeDuration = 0f;
            _bgmFadeTimer = 0f;
            RecordCue(cueId);

            EnsureAudioSources();
            AudioClip clip = ResolveClip(cueId);
            if (_bgmSource == null || clip == null)
            {
                return;
            }

            if (_bgmSource.clip != clip || !_bgmSource.isPlaying)
            {
                _bgmSource.clip = clip;
                _bgmSource.loop = true;
                ApplyBusVolumes();
                _bgmSource.Play();
            }
        }

        private void PlaySfx(AudioCueId cueId, bool applyPitchVariance, float volumeScale)
        {
            RecordCue(cueId);

            EnsureAudioSources();
            AudioClip clip = ResolveClip(cueId);
            if (_sfxSource == null || clip == null)
            {
                return;
            }

            EnsureSettings();
            if (_settings.IsMuted)
            {
                return;
            }

            _sfxSource.pitch = applyPitchVariance ? NextSubtlePitchVariance() : 1f;
            float effectiveVolume = Mathf.Clamp(_settings.GetEffectiveSfxVolume() * volumeScale, 0f, 1f);
            _sfxSource.PlayOneShot(clip, effectiveVolume);
        }

        private void PlayStinger(AudioCueId cueId)
        {
            RecordCue(cueId);

            EnsureAudioSources();
            AudioClip clip = ResolveClip(cueId);
            AudioSource target = _stingerSource != null ? _stingerSource : _sfxSource;
            if (target == null || clip == null)
            {
                return;
            }

            EnsureSettings();
            if (_settings.IsMuted)
            {
                return;
            }

            target.pitch = 1f;
            target.PlayOneShot(clip, _settings.GetEffectiveSfxVolume());
        }

        private void TriggerBgmDuck(float multiplier, float durationSeconds)
        {
            _duckMultiplier = Mathf.Clamp(multiplier, 0.1f, 1f);
            _duckTimer = Math.Max(_duckTimer, durationSeconds);
            ApplyBusVolumes();
        }

        private void FadeOutBgm(float durationSeconds)
        {
            _bgmFadeDuration = Math.Max(0.05f, durationSeconds);
            _bgmFadeTimer = _bgmFadeDuration;
        }

        private void RecordCue(AudioCueId cueId)
        {
            if (cueId == AudioCueId.None)
            {
                return;
            }

            _dispatchedCues.Add(cueId);
            OnCueDispatched?.Invoke(cueId);
        }

        private AudioClip ResolveClip(AudioCueId cueId)
        {
            if (_clipCache.TryGetValue(cueId, out AudioClip cached))
            {
                return cached;
            }

            AudioClip clip = GetInspectorOverrideClip(cueId);
            if (clip == null)
            {
                string path = GetResourcePath(cueId);
                if (!string.IsNullOrEmpty(path))
                {
                    clip = Resources.Load<AudioClip>(path);
                }
            }

            if (clip == null && _useProceduralSynthesisFallback)
            {
                clip = ProceduralAudioSynthesizer.CreateClip(cueId);
                if (clip != null)
                {
                    _synthesizedClipCount++;
                }
            }

            _clipCache[cueId] = clip;
            return clip;
        }

        private AudioClip GetInspectorOverrideClip(AudioCueId cueId)
        {
            switch (cueId)
            {
                case AudioCueId.BgmMainMenuLoop: return _bgmMainMenuClip;
                case AudioCueId.BgmMatchLoop: return _bgmMatchClip;
                case AudioCueId.SfxCardDraw: return _sfxCardDrawClip;
                case AudioCueId.SfxCardHover: return _sfxCardHoverClip;
                case AudioCueId.SfxPlayUnit: return _sfxPlayUnitClip;
                case AudioCueId.SfxPlaySpell: return _sfxPlaySpellClip;
                case AudioCueId.SfxPlayRelic: return _sfxPlayRelicClip;
                case AudioCueId.SfxCombatHit: return _sfxCombatHitClip;
                case AudioCueId.SfxBarrierShatter: return _sfxBarrierShatterClip;
                case AudioCueId.SfxBaneTrigger: return _sfxBaneTriggerClip;
                case AudioCueId.SfxEvolutionTransform: return _sfxEvolutionTransformClip;
                case AudioCueId.SfxCardDestroyed: return _sfxCardDestroyedClip;
                case AudioCueId.SfxTurnStart: return _sfxTurnStartClip;
                case AudioCueId.SfxButtonClick: return _sfxButtonClickClip;
                case AudioCueId.StgVictory: return _stgVictoryClip;
                case AudioCueId.StgDefeat: return _stgDefeatClip;
                case AudioCueId.StgPackOpen: return _stgPackOpenClip;
                case AudioCueId.StgRevealEpic: return _stgRevealEpicClip;
                case AudioCueId.StgRevealLegendary: return _stgRevealLegendaryClip;
                default: return null;
            }
        }

        private static AudioCueId ResolveCardPlayCue(CardPlayedEvent played, GameState readOnlyState)
        {
            CardData card = null;
            if (readOnlyState != null)
            {
                if (readOnlyState.CardDatabase != null)
                {
                    readOnlyState.CardDatabase.TryGetCard(played.CardId, out card);
                }

                if (card == null)
                {
                    CardInstance instance = readOnlyState.FindCardByInstanceId(played.CardInstanceId);
                    card = instance?.Definition;
                }
            }

            if (card == null)
            {
                return AudioCueId.SfxPlayUnit;
            }

            switch (card.CardType)
            {
                case CardType.Spell: return AudioCueId.SfxPlaySpell;
                case CardType.Relic: return AudioCueId.SfxPlayRelic;
                default: return AudioCueId.SfxPlayUnit;
            }
        }

        private float NextSubtlePitchVariance()
        {
            float[] offsets = { -0.04f, 0.02f, -0.015f, 0.04f, 0.0f, -0.025f, 0.03f };
            float offset = offsets[_pitchCycleIndex % offsets.Length];
            _pitchCycleIndex++;
            return 1.0f + offset;
        }

        private void ApplyBusVolumes()
        {
            EnsureSettings();

            float fadeFactor = 1f;
            if (_bgmFadeDuration > 0f)
            {
                fadeFactor = Mathf.Clamp(_bgmFadeTimer / _bgmFadeDuration, 0f, 1f);
            }

            if (_bgmSource != null)
            {
                _bgmSource.mute = _settings.IsMuted;
                _bgmSource.volume = _settings.GetEffectiveMusicVolume() * _duckMultiplier * fadeFactor;
            }

            if (_sfxSource != null)
            {
                _sfxSource.mute = _settings.IsMuted;
                _sfxSource.volume = _settings.GetEffectiveSfxVolume();
            }

            if (_stingerSource != null)
            {
                _stingerSource.mute = _settings.IsMuted;
                _stingerSource.volume = _settings.GetEffectiveSfxVolume();
            }
        }

        private void EnsureSettings()
        {
            if (_settings == null)
            {
                _settings = new AudioSettingsData();
            }
        }

        private void EnsureAudioSources()
        {
            if (gameObject == null)
            {
                return;
            }

            if (_bgmSource == null)
            {
                _bgmSource = gameObject.AddComponent<AudioSource>();
                _bgmSource.playOnAwake = false;
                _bgmSource.loop = true;
            }

            if (_sfxSource == null)
            {
                _sfxSource = gameObject.AddComponent<AudioSource>();
                _sfxSource.playOnAwake = false;
            }

            if (_stingerSource == null)
            {
                _stingerSource = gameObject.AddComponent<AudioSource>();
                _stingerSource.playOnAwake = false;
            }
        }

        private void UnbindSliders()
        {
            if (_boundMasterSlider != null)
            {
                _boundMasterSlider.onValueChanged.RemoveListener(SetMasterVolume);
                _boundMasterSlider = null;
            }

            if (_boundMusicSlider != null)
            {
                _boundMusicSlider.onValueChanged.RemoveListener(SetMusicVolume);
                _boundMusicSlider = null;
            }

            if (_boundSfxSlider != null)
            {
                _boundSfxSlider.onValueChanged.RemoveListener(SetSfxVolume);
                _boundSfxSlider = null;
            }
        }
    }
}
