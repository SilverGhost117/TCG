using System;
using UnityEngine;

namespace Aethercrown.Unity.Audio
{
    /// <summary>
    /// Zero-dependency procedural DSP synthesizer generating runtime <see cref="AudioClip"/> assets
    /// for all Aethercrown SFX, stingers, and seamless ambient pad chord loops without external files.
    /// Uses deterministic xorshift32 noise (no System.Random).
    /// </summary>
    public static class ProceduralAudioSynthesizer
    {
        public const int SampleRate = 44100;

        /// <summary>
        /// Synthesizes a mono 44.1 kHz <see cref="AudioClip"/> for the specified <paramref name="cueId"/>.
        /// </summary>
        public static AudioClip CreateClip(AudioCueId cueId)
        {
            float[] samples = GenerateSamples(cueId);
            if (samples == null || samples.Length == 0)
            {
                return null;
            }

            AudioClip clip = AudioClip.Create("Synth_" + cueId, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>
        /// Generates normalized mono PCM samples in [-1, 1] for <paramref name="cueId"/>.
        /// Public for deterministic unit test verification.
        /// </summary>
        public static float[] GenerateSamples(AudioCueId cueId)
        {
            switch (cueId)
            {
                case AudioCueId.BgmMainMenuLoop:
                    return SynthesizeAmbientPadLoop(
                        durationSeconds: 8.0f,
                        chordsHz: new[]
                        {
                            new[] { 146.83f, 220.00f, 261.63f, 329.63f }, // Dm7
                            new[] { 116.54f, 174.61f, 220.00f, 293.66f }, // Bbmaj7
                            new[] { 174.61f, 220.00f, 261.63f, 329.63f }, // Fmaj7
                            new[] { 130.81f, 196.00f, 261.63f, 349.23f }  // Csus4
                        },
                        gain: 0.16f);

                case AudioCueId.BgmMatchLoop:
                    return SynthesizeAmbientPadLoop(
                        durationSeconds: 8.0f,
                        chordsHz: new[]
                        {
                            new[] { 130.81f, 196.00f, 246.94f, 293.66f }, // Cmaj9
                            new[] { 110.00f, 164.81f, 220.00f, 261.63f }, // Am7
                            new[] { 174.61f, 220.00f, 261.63f, 329.63f }, // Fmaj7
                            new[] { 146.83f, 220.00f, 261.63f, 329.63f }  // Dm7
                        },
                        gain: 0.14f);

                case AudioCueId.SfxCardDraw:
                    return SynthesizeWhoosh(0.14f, 1200f, 420f, 0.28f, seed: 101u);

                case AudioCueId.SfxCardHover:
                    return SynthesizeToneBurst(0.045f, 920f, 1180f, 0.12f);

                case AudioCueId.SfxPlayUnit:
                    return SynthesizeCardPlayThunk(0.22f);

                case AudioCueId.SfxPlaySpell:
                    return SynthesizeArpeggio(new[] { 523.25f, 659.25f, 783.99f, 1046.50f }, 0.055f, 0.16f, 0.28f, shimmer: true);

                case AudioCueId.SfxPlayRelic:
                    return SynthesizeBellChord(0.34f, new[] { 440.0f, 659.25f, 880.0f }, 0.30f);

                case AudioCueId.SfxCombatHit:
                    return SynthesizeImpactHit(0.22f);

                case AudioCueId.SfxBarrierShatter:
                    return SynthesizeArpeggio(new[] { 1567.98f, 1318.51f, 1046.50f, 1975.53f }, 0.035f, 0.14f, 0.28f, shimmer: true);

                case AudioCueId.SfxBaneTrigger:
                    return SynthesizeToneBurst(0.30f, 370f, 165f, 0.34f, noiseMix: 0.25f, seed: 202u);

                case AudioCueId.SfxEvolutionTransform:
                    return SynthesizeArpeggio(new[] { 523.25f, 659.25f, 783.99f, 987.77f, 1174.66f, 1046.50f }, 0.085f, 0.28f, 0.36f, shimmer: true);

                case AudioCueId.SfxCardDestroyed:
                    return SynthesizeUnitDeath(0.30f);

                case AudioCueId.SfxTurnStart:
                    return SynthesizeArpeggio(new[] { 880.00f, 1318.51f }, 0.075f, 0.24f, 0.30f, shimmer: false);

                case AudioCueId.SfxButtonClick:
                    return SynthesizeToneBurst(0.055f, 780f, 520f, 0.22f);

                case AudioCueId.StgVictory:
                    return SynthesizeArpeggio(new[] { 523.25f, 659.25f, 783.99f, 1046.50f, 1318.51f }, 0.14f, 0.55f, 0.36f, shimmer: true);

                case AudioCueId.StgDefeat:
                    return SynthesizeArpeggio(new[] { 440.00f, 392.00f, 349.23f, 293.66f }, 0.20f, 0.50f, 0.32f, shimmer: false);

                case AudioCueId.StgPackOpen:
                    return SynthesizeArpeggio(new[] { 392.00f, 523.25f, 659.25f, 783.99f }, 0.08f, 0.28f, 0.30f, shimmer: true);

                case AudioCueId.StgRevealEpic:
                    return SynthesizeArpeggio(new[] { 440.00f, 554.37f, 659.25f, 880.00f }, 0.09f, 0.32f, 0.32f, shimmer: true);

                case AudioCueId.StgRevealLegendary:
                    return SynthesizeArpeggio(new[] { 523.25f, 659.25f, 783.99f, 1046.50f, 1318.51f, 1567.98f }, 0.10f, 0.45f, 0.38f, shimmer: true);

                default:
                    return Array.Empty<float>();
            }
        }

        private static float[] SynthesizeCardPlayThunk(float durationSeconds)
        {
            int count = (int)(SampleRate * durationSeconds);
            var data = new float[count];
            uint rng = 7717u;
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = t / durationSeconds;

                // Soft paper whoosh in first half
                float whooshEnv = Mathf.Sin(Mathf.Clamp(u * 2.2f, 0f, 1f) * Mathf.PI) * 0.22f;
                float noise = NextNoise(ref rng);
                lp += (noise - lp) * 0.14f;

                // Warm woody board thunk peaking at t = 0.055s
                float thunkT = t - 0.045f;
                float thunk = 0f;
                if (thunkT >= 0f)
                {
                    float freq = 155f * Mathf.Exp(-thunkT * 14f) + 65f;
                    float env = Mathf.Exp(-thunkT * 24f);
                    thunk = (Mathf.Sin(2f * Mathf.PI * freq * thunkT) * 0.7f +
                             Mathf.Sin(2f * Mathf.PI * freq * 2.0f * thunkT) * 0.22f) * env * 0.46f;
                }

                data[i] = Mathf.Clamp(lp * whooshEnv + thunk, -0.95f, 0.95f);
            }

            return data;
        }

        private static float[] SynthesizeImpactHit(float durationSeconds)
        {
            int count = (int)(SampleRate * durationSeconds);
            var data = new float[count];
            uint rng = 3307u;
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float punchFreq = 190f * Mathf.Exp(-t * 22f) + 52f;
                float punchEnv = Mathf.Exp(-t * 18f);
                float body = Mathf.Sin(2f * Mathf.PI * punchFreq * t) * punchEnv * 0.58f;

                float noise = NextNoise(ref rng);
                lp += (noise - lp) * 0.26f;
                float crack = lp * Mathf.Exp(-t * 36f) * 0.42f;

                data[i] = Mathf.Clamp(body + crack, -0.95f, 0.95f);
            }

            return data;
        }

        private static float[] SynthesizeUnitDeath(float durationSeconds)
        {
            int count = (int)(SampleRate * durationSeconds);
            var data = new float[count];
            uint rng = 9191u;
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = t / durationSeconds;
                float freq = Mathf.Lerp(210f, 68f, u);
                float env = (1f - u) * Mathf.Exp(-t * 6.5f);
                float tone = (Mathf.Sin(2f * Mathf.PI * freq * t) * 0.65f +
                              Mathf.Sin(2f * Mathf.PI * freq * 1.49f * t) * 0.25f) * env * 0.42f;

                float noise = NextNoise(ref rng);
                lp += (noise - lp) * 0.08f;
                float smoke = lp * (1f - u) * 0.24f;

                data[i] = Mathf.Clamp(tone + smoke, -0.95f, 0.95f);
            }

            return data;
        }

        private static float[] SynthesizeWhoosh(float durationSeconds, float startCutoff, float endCutoff, float gain, uint seed)
        {
            int count = (int)(SampleRate * durationSeconds);
            var data = new float[count];
            uint rng = seed;
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float u = (float)i / count;
                float alpha = Mathf.Clamp(Mathf.Lerp(startCutoff, endCutoff, u) / SampleRate, 0.02f, 0.5f);
                float n = NextNoise(ref rng);
                lp += (n - lp) * alpha;
                float env = Mathf.Sin(u * Mathf.PI);
                data[i] = Mathf.Clamp(lp * env * gain * 2.2f, -0.95f, 0.95f);
            }

            return data;
        }

        private static float[] SynthesizeToneBurst(float durationSeconds, float startHz, float endHz, float gain, float noiseMix = 0f, uint seed = 17u)
        {
            int count = (int)(SampleRate * durationSeconds);
            var data = new float[count];
            uint rng = seed;
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float u = (float)i / count;
                float freq = Mathf.Lerp(startHz, endHz, u);
                phase += 2f * Mathf.PI * freq / SampleRate;
                float attack = Mathf.Clamp(u / 0.08f, 0f, 1f);
                float decay = Mathf.Exp(-u * 5.2f);
                float sample = Mathf.Sin(phase) * (1f - noiseMix) + NextNoise(ref rng) * noiseMix * 0.5f;
                data[i] = Mathf.Clamp(sample * attack * decay * gain, -0.95f, 0.95f);
            }

            return data;
        }

        private static float[] SynthesizeBellChord(float durationSeconds, float[] freqsHz, float gain)
        {
            int count = (int)(SampleRate * durationSeconds);
            var data = new float[count];
            float invCount = freqsHz.Length > 0 ? 1f / freqsHz.Length : 1f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float attack = Mathf.Clamp(t / 0.012f, 0f, 1f);
                float env = attack * Mathf.Exp(-t * 8.5f);
                float sum = 0f;
                for (int n = 0; n < freqsHz.Length; n++)
                {
                    float f = freqsHz[n];
                    sum += Mathf.Sin(2f * Mathf.PI * f * t) * 0.72f +
                           Mathf.Sin(2f * Mathf.PI * f * 2.0f * t) * 0.28f;
                }

                data[i] = Mathf.Clamp(sum * invCount * env * gain, -0.95f, 0.95f);
            }

            return data;
        }

        private static float[] SynthesizeArpeggio(float[] notesHz, float stepSeconds, float tailSeconds, float gain, bool shimmer)
        {
            float totalSeconds = (notesHz.Length - 1) * stepSeconds + tailSeconds;
            int count = (int)(SampleRate * totalSeconds);
            var data = new float[count];

            for (int n = 0; n < notesHz.Length; n++)
            {
                int startIdx = (int)(n * stepSeconds * SampleRate);
                int noteLen = (int)(tailSeconds * SampleRate);
                float f = notesHz[n];

                for (int j = 0; j < noteLen && startIdx + j < count; j++)
                {
                    float t = (float)j / SampleRate;
                    float attack = Mathf.Clamp(t / 0.010f, 0f, 1f);
                    float decay = Mathf.Exp(-t * (4.2f / Math.Max(0.12f, tailSeconds)));
                    float wave = Mathf.Sin(2f * Mathf.PI * f * t) * 0.70f;
                    if (shimmer)
                    {
                        wave += Mathf.Sin(2f * Mathf.PI * f * 2.0f * t) * 0.22f +
                                Mathf.Sin(2f * Mathf.PI * f * 3.0f * t) * 0.08f;
                    }

                    data[startIdx + j] = Mathf.Clamp(data[startIdx + j] + wave * attack * decay * gain, -0.95f, 0.95f);
                }
            }

            return data;
        }

        private static float[] SynthesizeAmbientPadLoop(float durationSeconds, float[][] chordsHz, float gain)
        {
            int count = (int)(SampleRate * durationSeconds);
            var data = new float[count];
            int chordCount = chordsHz.Length;
            float chordDuration = durationSeconds / chordCount;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                int chordIdx = (int)(t / chordDuration) % chordCount;
                float chordLocal = t - chordIdx * chordDuration;
                float chordU = chordLocal / chordDuration;

                // Smooth crossfade envelope per chord + gentle breathing LFO
                float chordEnv = Mathf.Sin(Mathf.Clamp(chordU, 0f, 1f) * Mathf.PI);
                chordEnv = 0.28f + 0.72f * chordEnv;
                float lfo = 0.85f + 0.15f * Mathf.Sin(2f * Mathf.PI * 0.25f * t);

                float[] chord = chordsHz[chordIdx];
                float sum = 0f;
                for (int v = 0; v < chord.Length; v++)
                {
                    float f = chord[v];
                    // Slight warm chorus detune using two gentle sines
                    sum += Mathf.Sin(2f * Mathf.PI * f * t) * 0.55f +
                           Mathf.Sin(2f * Mathf.PI * (f * 1.003f) * t) * 0.30f +
                           Mathf.Sin(2f * Mathf.PI * (f * 0.5f) * t) * 0.15f;
                }

                // Loop boundary seamless edge fade (first/last 60ms)
                float edgeFade = 1f;
                int fadeSamples = (int)(SampleRate * 0.06f);
                if (i < fadeSamples)
                {
                    edgeFade = (float)i / fadeSamples;
                }
                else if (i > count - fadeSamples)
                {
                    edgeFade = (float)(count - i) / fadeSamples;
                }

                data[i] = Mathf.Clamp((sum / chord.Length) * chordEnv * lfo * edgeFade * gain, -0.85f, 0.85f);
            }

            return data;
        }

        private static float NextNoise(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return ((state & 0xFFFFu) / 32767.5f) - 1.0f;
        }
    }
}
