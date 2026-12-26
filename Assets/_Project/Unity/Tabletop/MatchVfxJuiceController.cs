using System;
using System.Collections.Generic;
using System.Globalization;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace Aethercrown.Unity.Tabletop
{
    /// <summary>
    /// Presentation-only GameEvent-driven VFX and game-feel controller:
    /// draw arcs, attack lunges, faction-specific Leader attack streaks (Solara sunbeam, Umbral soul-flame,
    /// Sylvan thorn vines, Pyroclast magma burst, Astral starlight comet, Neutral bronze shard),
    /// faction screen-edge flash, Hero portrait shake, hitstop + light camera shake on heavy/lethal hits (dmg &gt;= 4),
    /// floating damage/heal popups (big on Hero attacks, crisp on Unit hits), Barrier shatter flash, Bane flash,
    /// and golden-white radial Evolution burst. Never mutates Aethercrown.Core state.
    /// </summary>
    public sealed class MatchVfxJuiceController : MonoBehaviour
    {
        /// <summary>Damage threshold that triggers heavy hitstop and light camera shake.</summary>
        public const int HeavyDamageThreshold = 4;

        private sealed class ActiveLunge
        {
            public RectTransform Target;
            public Vector2 Origin;
            public Vector2 Offset;
            public float Elapsed;
            public float Duration;
        }

        private sealed class ActiveArc
        {
            public RectTransform Target;
            public Vector2 StartPos;
            public Vector2 EndPos;
            public float ArcHeight;
            public float Elapsed;
            public float Duration;
        }

        private sealed class ActiveFlash
        {
            public Image Graphic;
            public Color BaseColor;
            public float Elapsed;
            public float Duration;
        }

        private sealed class ActivePopup
        {
            public Text Label;
            public RectTransform Rect;
            public Vector2 StartPos;
            public float RisePixels;
            public float Elapsed;
            public float Duration;
        }

        private sealed class ActiveStreak
        {
            public Image Visual;
            public RectTransform Rect;
            public Vector2 StartPos;
            public Vector2 EndPos;
            public Color BaseColor;
            public float Elapsed;
            public float Duration;
        }

        private sealed class ActivePortraitShake
        {
            public RectTransform Target;
            public Vector2 Origin;
            public float Magnitude;
            public float Elapsed;
            public float Duration;
        }

        [Header("Camera & Overlays")]
        [SerializeField] private Camera _targetCamera = null;
        [SerializeField] private RectTransform _vfxOverlayRoot = null;
        [SerializeField] private Image _screenFlashOverlay = null;
        [SerializeField] private Image _evolutionBurstOverlay = null;

        [Header("Tuning")]
        [SerializeField] private float _heavyShakeDuration = 0.18f;
        [SerializeField] private float _heavyShakeMagnitude = 0.14f;
        [SerializeField] private float _hitstopDuration = 0.045f;
        [SerializeField] private float _popupDuration = 0.80f;

        private readonly List<ActiveLunge> _activeLunges = new List<ActiveLunge>(4);
        private readonly List<ActiveArc> _activeArcs = new List<ActiveArc>(6);
        private readonly List<ActiveFlash> _activeFlashes = new List<ActiveFlash>(4);
        private readonly List<ActivePopup> _activePopups = new List<ActivePopup>(12);
        private readonly List<ActiveStreak> _activeStreaks = new List<ActiveStreak>(4);
        private readonly List<ActivePortraitShake> _activePortraitShakes = new List<ActivePortraitShake>(2);

        private float _shakeRemaining;
        private float _shakeMagnitude;
        private Vector3 _cameraRestPosition;
        private bool _hasCameraRestPosition;
        private float _hitstopRemaining;

        /// <summary>Gets whether a brief combat hitstop freeze is currently active.</summary>
        public bool IsInHitstop => _hitstopRemaining > 0f;

        /// <summary>Telemetry counters for deterministic verification of GameEvent -&gt; juice hooks.</summary>
        public int DrawArcCount { get; private set; }
        public int AttackLungeCount { get; private set; }
        public int HeavyOrLethalShakeCount { get; private set; }
        public int FloatingPopupCount { get; private set; }
        public int BarrierFlashCount { get; private set; }
        public int BaneFlashCount { get; private set; }
        public int EvolutionBurstCount { get; private set; }
        public int LeaderAttackAnimationCount { get; private set; }
        public int PortraitShakeCount { get; private set; }
        public Faction LastLeaderAttackFaction { get; private set; } = Faction.Neutral;

        /// <summary>Raised whenever a floating popup label is spawned (text, color).</summary>
        public event Action<string, Color> OnFloatingPopupSpawned;

        private float EffectiveHeavyShakeDuration => _heavyShakeDuration > 0.01f ? _heavyShakeDuration : 0.18f;
        private float EffectiveHeavyShakeMagnitude => _heavyShakeMagnitude > 0.005f ? _heavyShakeMagnitude : 0.14f;
        private float EffectiveHitstopDuration => _hitstopDuration > 0.005f ? _hitstopDuration : 0.045f;
        private float EffectivePopupDuration => _popupDuration > 0.05f ? _popupDuration : 0.80f;

        private void Awake()
        {
            if (_targetCamera != null)
            {
                _cameraRestPosition = _targetCamera.transform.localPosition;
                _hasCameraRestPosition = true;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            if (_hitstopRemaining > 0f)
            {
                _hitstopRemaining -= dt;
                if (_hitstopRemaining < 0f)
                {
                    _hitstopRemaining = 0f;
                }
            }

            UpdateCameraShake(dt);
            UpdatePortraitShakes(dt);
            UpdateLunges(dt);
            UpdateDrawArcs(dt);
            UpdateStreaks(dt);
            UpdateFlashes(dt);
            UpdatePopups(dt);
        }

        /// <summary>
        /// Dispatches visual juice for a single <see cref="GameEvent"/> using read-only state lookups.
        /// </summary>
        public void HandleGameEvent(
            GameEvent evt,
            GameState readOnlyState,
            RectTransform sourceRect = null,
            RectTransform targetRect = null)
        {
            if (evt == null)
            {
                return;
            }

            switch (evt)
            {
                case CardDrawnEvent _:
                {
                    DrawArcCount++;
                    if (targetRect != null)
                    {
                        Vector2 startPos = sourceRect != null ? sourceRect.anchoredPosition : new Vector2(680f, -260f);
                        PlayDrawArc(targetRect, startPos, targetRect.anchoredPosition);
                    }

                    break;
                }

                case AttackDeclaredEvent atk:
                {
                    AttackLungeCount++;
                    if (sourceRect != null)
                    {
                        Vector2 dir = atk.AttackerPlayerId == 0 ? new Vector2(0f, 65f) : new Vector2(0f, -65f);
                        if (targetRect != null)
                        {
                            Vector2 delta = targetRect.anchoredPosition - sourceRect.anchoredPosition;
                            if (delta.sqrMagnitude > 1f)
                            {
                                dir = delta.normalized * 72f;
                            }
                        }

                        PlayAttackLunge(sourceRect, dir);
                    }

                    break;
                }

                case UnitDamagedEvent dmg:
                {
                    if (dmg.BlockedByBarrier)
                    {
                        break;
                    }

                    if (dmg.ActualDamage > 0)
                    {
                        // Crisp unit-vs-unit floating damage number + small portrait/slot punch.
                        SpawnFloatingPopup(
                            "-" + dmg.ActualDamage.ToString(CultureInfo.InvariantCulture),
                            new Color(1.0f, 0.34f, 0.28f, 1f),
                            targetRect,
                            fontSize: 24,
                            risePixels: 54f);

                        if (targetRect != null)
                        {
                            TriggerPortraitShake(targetRect, 8f, 0.16f);
                        }

                        if (dmg.ActualDamage >= HeavyDamageThreshold || dmg.RemainingHealth <= 0)
                        {
                            TriggerHeavyHitstopAndShake();
                        }

                        CardInstance src = readOnlyState != null ? readOnlyState.FindCardByInstanceId(dmg.SourceInstanceId) : null;
                        if (src != null && src.HasKeyword(KeywordMask.Bane))
                        {
                            TriggerBaneFlash(targetRect);
                        }
                    }

                    break;
                }

                case LeaderDamagedEvent ld:
                {
                    if (ld.Damage > 0)
                    {
                        Faction attackerFaction = ResolveSourceFaction(ld.SourceInstanceId, ld.TargetPlayerId, readOnlyState);
                        TriggerLeaderAttackFeedback(attackerFaction, ld.Damage, sourceRect, targetRect);

                        if (ld.Damage >= HeavyDamageThreshold || ld.NewLeaderHealth <= 0)
                        {
                            TriggerHeavyHitstopAndShake();
                        }
                    }

                    break;
                }

                case LeaderHealedEvent lh:
                {
                    if (lh.ActualHeal > 0)
                    {
                        SpawnFloatingPopup(
                            "+" + lh.ActualHeal.ToString(CultureInfo.InvariantCulture),
                            new Color(0.32f, 0.96f, 0.56f, 1f),
                            targetRect,
                            fontSize: 30,
                            risePixels: 68f);
                    }

                    break;
                }

                case UnitHealedEvent uh:
                {
                    if (uh.ActualHeal > 0)
                    {
                        SpawnFloatingPopup(
                            "+" + uh.ActualHeal.ToString(CultureInfo.InvariantCulture),
                            new Color(0.32f, 0.96f, 0.56f, 1f),
                            targetRect,
                            fontSize: 22,
                            risePixels: 52f);
                    }

                    break;
                }

                case BarrierBrokenEvent _:
                {
                    BarrierFlashCount++;
                    TriggerOverlayFlash(_screenFlashOverlay, new Color(0.40f, 0.92f, 1.0f, 0.42f), 0.24f);
                    SpawnFloatingPopup("BARRIER!", new Color(0.45f, 0.94f, 1.0f, 1f), targetRect, fontSize: 24, risePixels: 60f);
                    break;
                }

                case UnitEvolvedEvent _:
                {
                    EvolutionBurstCount++;
                    _hitstopRemaining = Math.Max(_hitstopRemaining, EffectiveHitstopDuration * 1.4f);
                    TriggerOverlayFlash(_evolutionBurstOverlay != null ? _evolutionBurstOverlay : _screenFlashOverlay, new Color(1.0f, 0.94f, 0.65f, 0.68f), 0.45f);
                    SpawnFloatingPopup("ASCENDED!", new Color(1.0f, 0.90f, 0.42f, 1f), targetRect, fontSize: 28, risePixels: 72f);
                    break;
                }

                case CardDestroyedEvent dead:
                {
                    if (string.Equals(dead.Reason, "Destroyed", StringComparison.Ordinal))
                    {
                        TriggerBaneFlash(targetRect);
                    }

                    break;
                }
            }
        }

        /// <summary>
        /// Triggers the faction-themed Leader Attack VFX package:
        /// streak projectile across screen -&gt; Hero portrait, faction screen-edge flash,
        /// Hero portrait shake, and large floating "-N" damage popup.
        /// </summary>
        public void TriggerLeaderAttackFeedback(Faction attackerFaction, int damage, RectTransform sourceRect, RectTransform targetRect)
        {
            LeaderAttackAnimationCount++;
            LastLeaderAttackFaction = attackerFaction;

            Color factionColor = GetLeaderStrikeColor(attackerFaction);
            Color edgeFlashColor = new Color(factionColor.r, factionColor.g, factionColor.b, 0.36f);
            TriggerOverlayFlash(_screenFlashOverlay, edgeFlashColor, 0.32f);

            SpawnLeaderStreak(attackerFaction, factionColor, sourceRect, targetRect);
            TriggerPortraitShake(targetRect, 18f, 0.28f);

            SpawnFloatingPopup(
                "-" + damage.ToString(CultureInfo.InvariantCulture),
                new Color(1.0f, 0.26f, 0.24f, 1f),
                targetRect,
                fontSize: 38,
                risePixels: 86f);
        }

        /// <summary>Returns the high-impact Leader attack visual color for each faction.</summary>
        public static Color GetLeaderStrikeColor(Faction faction)
        {
            switch (faction)
            {
                case Faction.Solara:
                    return new Color(1.00f, 0.84f, 0.35f, 1f); // Gold sunbeam
                case Faction.Umbral:
                    return new Color(0.66f, 0.33f, 0.97f, 1f); // Violet soul-flame
                case Faction.Sylvan:
                    return new Color(0.20f, 0.83f, 0.60f, 1f); // Emerald thorn vines
                case Faction.Pyroclast:
                    return new Color(0.98f, 0.45f, 0.09f, 1f); // Magma burst
                case Faction.Astral:
                    return new Color(0.38f, 0.65f, 0.98f, 1f); // Starlight comet
                default:
                    return new Color(0.84f, 0.72f, 0.54f, 1f); // Bronze shard
            }
        }

        /// <summary>Animates a card RectTransform along a parabolic draw arc.</summary>
        public void PlayDrawArc(RectTransform cardRect, Vector2 startPos, Vector2 endPos, float duration = 0.24f)
        {
            if (cardRect == null)
            {
                return;
            }

            cardRect.anchoredPosition = startPos;
            _activeArcs.Add(new ActiveArc
            {
                Target = cardRect,
                StartPos = startPos,
                EndPos = endPos,
                ArcHeight = 95f,
                Elapsed = 0f,
                Duration = duration > 0.01f ? duration : 0.24f
            });
        }

        /// <summary>Animates a punchy kinetic attack lunge and return.</summary>
        public void PlayAttackLunge(RectTransform attackerRect, Vector2 lungeOffset, float duration = 0.22f)
        {
            if (attackerRect == null)
            {
                return;
            }

            _activeLunges.Add(new ActiveLunge
            {
                Target = attackerRect,
                Origin = attackerRect.anchoredPosition,
                Offset = lungeOffset,
                Elapsed = 0f,
                Duration = duration > 0.01f ? duration : 0.22f
            });
        }

        /// <summary>Triggers a damped UI shake on a Hero portrait or target unit slot.</summary>
        public void TriggerPortraitShake(RectTransform targetRect, float magnitude = 16f, float duration = 0.26f)
        {
            PortraitShakeCount++;
            if (targetRect == null)
            {
                return;
            }

            for (int i = 0; i < _activePortraitShakes.Count; i++)
            {
                if (_activePortraitShakes[i].Target == targetRect)
                {
                    _activePortraitShakes[i].Elapsed = 0f;
                    _activePortraitShakes[i].Duration = duration;
                    _activePortraitShakes[i].Magnitude = Math.Max(_activePortraitShakes[i].Magnitude, magnitude);
                    return;
                }
            }

            _activePortraitShakes.Add(new ActivePortraitShake
            {
                Target = targetRect,
                Origin = targetRect.anchoredPosition,
                Magnitude = magnitude,
                Elapsed = 0f,
                Duration = duration > 0.02f ? duration : 0.24f
            });
        }

        /// <summary>Triggers heavy/lethal hitstop pause and damped light camera shake.</summary>
        public void TriggerHeavyHitstopAndShake()
        {
            HeavyOrLethalShakeCount++;
            _hitstopRemaining = Math.Max(_hitstopRemaining, EffectiveHitstopDuration);
            _shakeRemaining = EffectiveHeavyShakeDuration;
            _shakeMagnitude = EffectiveHeavyShakeMagnitude;
        }

        private void SpawnLeaderStreak(Faction faction, Color color, RectTransform sourceRect, RectTransform targetRect)
        {
            if (_vfxOverlayRoot == null)
            {
                return;
            }

            Vector2 startPos = sourceRect != null ? sourceRect.anchoredPosition : Vector2.zero;
            Vector2 endPos = targetRect != null ? targetRect.anchoredPosition : new Vector2(0f, 360f);

            var go = new GameObject("LeaderStrike_" + faction);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.SetParent(_vfxOverlayRoot, false);
            rt.anchoredPosition = startPos;
            rt.sizeDelta = new Vector2(180f, 28f);

            Vector2 delta = endPos - startPos;
            float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            rt.localRotation = Quaternion.Euler(0f, 0f, angle);

            Image img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;

            _activeStreaks.Add(new ActiveStreak
            {
                Visual = img,
                Rect = rt,
                StartPos = startPos,
                EndPos = endPos,
                BaseColor = color,
                Elapsed = 0f,
                Duration = 0.30f
            });
        }

        private static Faction ResolveSourceFaction(int sourceInstanceId, int targetPlayerId, GameState readOnlyState)
        {
            if (readOnlyState != null)
            {
                if (sourceInstanceId != PlayerAction.NoTarget)
                {
                    CardInstance src = readOnlyState.FindCardByInstanceId(sourceInstanceId);
                    if (src != null)
                    {
                        return src.Definition.Faction;
                    }
                }

                int attackerSlot = targetPlayerId == 0 ? 1 : 0;
                return readOnlyState.GetPlayer(attackerSlot).MainFaction;
            }

            return Faction.Neutral;
        }

        private void TriggerBaneFlash(RectTransform targetRect)
        {
            BaneFlashCount++;
            TriggerOverlayFlash(_screenFlashOverlay, new Color(0.55f, 0.16f, 0.78f, 0.40f), 0.26f);
            SpawnFloatingPopup("BANE!", new Color(0.42f, 1.0f, 0.62f, 1f), targetRect, fontSize: 26, risePixels: 64f);
        }

        private void TriggerOverlayFlash(Image graphic, Color flashColor, float duration)
        {
            if (graphic == null)
            {
                return;
            }

            graphic.gameObject.SetActive(true);
            graphic.color = flashColor;
            _activeFlashes.Add(new ActiveFlash
            {
                Graphic = graphic,
                BaseColor = flashColor,
                Elapsed = 0f,
                Duration = duration > 0.02f ? duration : 0.24f
            });
        }

        private void SpawnFloatingPopup(string text, Color color, RectTransform anchor, int fontSize = 26, float risePixels = 68f)
        {
            FloatingPopupCount++;
            OnFloatingPopupSpawned?.Invoke(text, color);

            if (_vfxOverlayRoot == null)
            {
                return;
            }

            var go = new GameObject("Popup_" + text);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.SetParent(_vfxOverlayRoot, false);
            rt.sizeDelta = new Vector2(200f, 52f);
            rt.anchoredPosition = anchor != null ? anchor.anchoredPosition : Vector2.zero;

            Text label = go.AddComponent<Text>();
            label.text = text;
            label.color = color;
            label.fontSize = fontSize;
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;

            _activePopups.Add(new ActivePopup
            {
                Label = label,
                Rect = rt,
                StartPos = rt.anchoredPosition,
                RisePixels = risePixels,
                Elapsed = 0f,
                Duration = EffectivePopupDuration
            });
        }

        private void UpdateCameraShake(float dt)
        {
            if (_targetCamera == null || !_hasCameraRestPosition)
            {
                return;
            }

            if (_shakeRemaining <= 0f)
            {
                _targetCamera.transform.localPosition = _cameraRestPosition;
                return;
            }

            _shakeRemaining -= dt;
            float decay = Mathf.Clamp(_shakeRemaining / EffectiveHeavyShakeDuration, 0f, 1f);
            float phase = _shakeRemaining * 75f;
            float ox = (float)Math.Sin(phase) * _shakeMagnitude * decay;
            float oy = (float)Math.Cos(phase * 1.3f) * _shakeMagnitude * decay;
            _targetCamera.transform.localPosition = _cameraRestPosition + new Vector3(ox, oy, 0f);
        }

        private void UpdatePortraitShakes(float dt)
        {
            for (int i = _activePortraitShakes.Count - 1; i >= 0; i--)
            {
                ActivePortraitShake s = _activePortraitShakes[i];
                if (s.Target == null)
                {
                    _activePortraitShakes.RemoveAt(i);
                    continue;
                }

                s.Elapsed += dt;
                float u = Mathf.Clamp(s.Elapsed / s.Duration, 0f, 1f);
                float decay = 1f - u;
                float phase = s.Elapsed * 90f;
                float ox = Mathf.Sin(phase) * s.Magnitude * decay;
                float oy = Mathf.Cos(phase * 1.25f) * s.Magnitude * 0.6f * decay;
                s.Target.anchoredPosition = new Vector2(s.Origin.x + ox, s.Origin.y + oy);

                if (u >= 1f)
                {
                    s.Target.anchoredPosition = s.Origin;
                    _activePortraitShakes.RemoveAt(i);
                }
            }
        }

        private void UpdateLunges(float dt)
        {
            for (int i = _activeLunges.Count - 1; i >= 0; i--)
            {
                ActiveLunge l = _activeLunges[i];
                if (l.Target == null)
                {
                    _activeLunges.RemoveAt(i);
                    continue;
                }

                l.Elapsed += dt;
                float u = Mathf.Clamp(l.Elapsed / l.Duration, 0f, 1f);
                float envelope = (float)Math.Sin(u * Math.PI);
                l.Target.anchoredPosition = l.Origin + l.Offset * envelope;
                if (u >= 1f)
                {
                    l.Target.anchoredPosition = l.Origin;
                    _activeLunges.RemoveAt(i);
                }
            }
        }

        private void UpdateDrawArcs(float dt)
        {
            for (int i = _activeArcs.Count - 1; i >= 0; i--)
            {
                ActiveArc a = _activeArcs[i];
                if (a.Target == null)
                {
                    _activeArcs.RemoveAt(i);
                    continue;
                }

                a.Elapsed += dt;
                float u = Mathf.Clamp(a.Elapsed / a.Duration, 0f, 1f);
                Vector2 linear = new Vector2(
                    a.StartPos.x + (a.EndPos.x - a.StartPos.x) * u,
                    a.StartPos.y + (a.EndPos.y - a.StartPos.y) * u);
                float lift = 4f * u * (1f - u) * a.ArcHeight;
                a.Target.anchoredPosition = new Vector2(linear.x, linear.y + lift);
                if (u >= 1f)
                {
                    a.Target.anchoredPosition = a.EndPos;
                    _activeArcs.RemoveAt(i);
                }
            }
        }

        private void UpdateStreaks(float dt)
        {
            for (int i = _activeStreaks.Count - 1; i >= 0; i--)
            {
                ActiveStreak st = _activeStreaks[i];
                if (st.Visual == null || st.Rect == null)
                {
                    _activeStreaks.RemoveAt(i);
                    continue;
                }

                st.Elapsed += dt;
                float u = Mathf.Clamp(st.Elapsed / st.Duration, 0f, 1f);
                float eased = 1f - (1f - u) * (1f - u);
                st.Rect.anchoredPosition = new Vector2(
                    Mathf.Lerp(st.StartPos.x, st.EndPos.x, eased),
                    Mathf.Lerp(st.StartPos.y, st.EndPos.y, eased));

                float fade = u < 0.7f ? 1f : (1f - (u - 0.7f) / 0.3f);
                st.Visual.color = new Color(st.BaseColor.r, st.BaseColor.g, st.BaseColor.b, st.BaseColor.a * Mathf.Clamp(fade, 0f, 1f));

                if (u >= 1f)
                {
                    Destroy(st.Visual.gameObject);
                    _activeStreaks.RemoveAt(i);
                }
            }
        }

        private void UpdateFlashes(float dt)
        {
            for (int i = _activeFlashes.Count - 1; i >= 0; i--)
            {
                ActiveFlash f = _activeFlashes[i];
                if (f.Graphic == null)
                {
                    _activeFlashes.RemoveAt(i);
                    continue;
                }

                f.Elapsed += dt;
                float u = Mathf.Clamp(f.Elapsed / f.Duration, 0f, 1f);
                Color c = f.BaseColor;
                c.a = f.BaseColor.a * (1f - u);
                f.Graphic.color = c;
                if (u >= 1f)
                {
                    f.Graphic.gameObject.SetActive(false);
                    _activeFlashes.RemoveAt(i);
                }
            }
        }

        private void UpdatePopups(float dt)
        {
            for (int i = _activePopups.Count - 1; i >= 0; i--)
            {
                ActivePopup p = _activePopups[i];
                if (p.Label == null || p.Rect == null)
                {
                    _activePopups.RemoveAt(i);
                    continue;
                }

                p.Elapsed += dt;
                float u = Mathf.Clamp(p.Elapsed / p.Duration, 0f, 1f);
                p.Rect.anchoredPosition = new Vector2(p.StartPos.x, p.StartPos.y + u * p.RisePixels);
                Color c = p.Label.color;
                c.a = 1f - u;
                p.Label.color = c;

                if (u >= 1f)
                {
                    Destroy(p.Label.gameObject);
                    _activePopups.RemoveAt(i);
                }
            }
        }
    }
}
